using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Recovery;
using Nimbus.Engine.Registry;
using Nimbus.Storage.Sessions;

namespace Nimbus.Elevated;

/// <summary>배치 항목을 작업자가 다시 해석해 <see cref="PlannedChange"/>로 만든다(대상 재검증·허용 루트·보호 목록). 해석하지 못한 항목은 결과에서 빠진다.</summary>
public interface IChangeResolver
{
    Task<IReadOnlyList<PlannedChange>> ResolveAsync(IOptimizationModule module, IReadOnlyList<BatchItem> items, MutationContext ctx, CancellationToken ct);
}

/// <summary>저장된 세션 항목을 되돌린다(RollbackItems). 변경 전 값은 작업자 자기 저장소에서 읽는다.</summary>
public interface IRollbackExecutor
{
    Task<IpcResponse> RollbackAsync(RollbackItemsPayload payload, ModuleRegistry registry, CancellationToken ct);
}

/// <summary>
/// 모듈별로 묶어 <see cref="ModuleSessionService"/>로 실행한다. 항목 오류는 SessionRunner가 격리한다(C11).
/// 세션 JSON과 저널은 시스템 범위 이력 저장소에 남는다.
/// </summary>
public sealed class SessionRunnerBatchExecutor(IChangeResolver resolver, ModuleSessionService sessions, Func<string, MutationContext> contextFactory)
    : IBatchExecutor, IRollbackExecutor
{
    public async Task<IpcResponse> ApplyAsync(ApplyBatchPayload payload, ModuleRegistry registry, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        // 클라이언트가 정한 세션 ID로 기존 이력을 덮어쓰지 못하게 한다.
        if (!IsValidSessionId(payload.SessionId) || sessions.FindSession(payload.SessionId) is not null)
            return Fail(IpcErrorCode.InvalidRequest, "세션 ID가 올바르지 않거나 이미 사용 중입니다.");

        // 레지스트리의 실행 순서(ExecutionOrder)를 따른다.
        var order = registry.Modules.Select((r, i) => (r.Descriptor.Id, i)).ToDictionary(p => p.Id, p => p.i);
        var groups = payload.Items
            .GroupBy(i => i.ModuleId, StringComparer.Ordinal)
            .OrderBy(g => order[g.Key])
            .ToList();

        int failed = 0;
        int cancelled = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            ModuleRegistration registration = registry.Find(groups[i].Key)!;
            IOptimizationModule module = registration.Create();
            var items = groups[i].ToList();

            string sessionId = i == 0 ? payload.SessionId : $"{payload.SessionId}-{i}";
            IReadOnlyList<PlannedChange> changes = await resolver.ResolveAsync(module, items, contextFactory(sessionId), ct).ConfigureAwait(false);
            failed += items.Count - changes.Count; // 해석하지 못한 항목(대상 없음·정책 거부·작업 불일치)

            var (_, result) = await sessions.ApplyAsync(module, changes, planHash: null, sessionId, SessionTrigger.Manual, ct).ConfigureAwait(false);
            failed += result.Items.Count(r => r.State is ItemState.Failed or ItemState.RolledBack or ItemState.NeedsAttention);
            if (result.Cancelled)
                cancelled++;

            await reportProgress(new IpcProgress
            {
                Seq = 0, // 서버가 요청 seq로 덮어쓴다.
                Percent = (i + 1) * 100 / groups.Count,
                Message = registration.Descriptor.Id,
            }).ConfigureAwait(false);
        }

        return new IpcResponse
        {
            Seq = 0,
            Ok = failed == 0 && cancelled == 0,
            ErrorCode = cancelled > 0 ? IpcErrorCode.Cancelled : failed > 0 ? IpcErrorCode.OperationFailed : null,
            ErrorMessage = failed > 0 ? $"{failed}개 항목이 실패했습니다." : null,
        };
    }

    public async Task<IpcResponse> RollbackAsync(RollbackItemsPayload payload, ModuleRegistry registry, CancellationToken ct)
    {
        if (!IsValidSessionId(payload.SessionId) || payload.ItemIds.Count == 0)
            return Fail(IpcErrorCode.InvalidRequest, "RollbackItems 페이로드가 올바르지 않습니다.");

        SessionRecord? session = sessions.FindSession(payload.SessionId);
        if (session is null)
            return Fail(IpcErrorCode.TargetNotFound, "세션을 찾지 못했습니다.");

        var requested = session.Items.Where(i => payload.ItemIds.Contains(i.ItemId)).ToList();
        if (requested.Count != payload.ItemIds.Distinct().Count())
            return Fail(IpcErrorCode.TargetNotFound, "세션에 없는 항목이 포함되어 있습니다.");

        // 허용되지 않은 모듈이 하나라도 있으면 아무것도 되돌리지 않는다.
        foreach (string moduleId in requested.Select(i => i.ModuleId).Distinct(StringComparer.Ordinal))
        {
            if (registry.Find(moduleId) is null)
                return Fail(IpcErrorCode.PolicyViolation, $"이 호스트에서 허용되지 않은 모듈: {moduleId}");
        }

        // 롤백 전에 현재 상태를 비교한다. 기록된 변경 후 값과 다른(외부에서 바뀐) 항목은 대상에서 빼고 결과에 표시한다(N12).
        HashSet<string> external = await FindExternallyChangedAsync(session, requested, registry, ct).ConfigureAwait(false);
        requested = [.. requested.Where(i => !external.Contains(i.ItemId))];

        int failed = external.Count;
        string? rollbackSessionId = null;
        foreach (var group in requested.GroupBy(i => i.ModuleId, StringComparer.Ordinal))
        {
            ModuleRegistration registration = registry.Find(group.Key)!;

            SessionRollbackResult result = await sessions.RollbackAsync(registration.Create(), payload.SessionId,
                [.. group.Select(i => i.ItemId)], ct).ConfigureAwait(false);
            rollbackSessionId ??= result.RollbackSessionId;
            failed += result.Items.Count(r => r.Status is not (RollbackStatus.RolledBack or RollbackStatus.AlreadyAtBefore or RollbackStatus.TargetGone));
            failed += group.Count() - result.Items.Count; // 롤백 대상 상태가 아니라서 건너뛴 항목
        }

        return new IpcResponse
        {
            Seq = 0,
            Ok = failed == 0,
            ErrorCode = failed > 0 ? IpcErrorCode.RollbackFailed : null,
            ErrorMessage = failed > 0
                ? $"{failed}개 항목을 되돌리지 못했습니다." + (external.Count > 0 ? $" (외부에서 바뀐 항목 {external.Count}개는 대상에서 제외)" : "")
                : null,
            Payload = JsonSerializer.SerializeToElement(new RollbackResultPayload
            {
                RollbackSessionId = rollbackSessionId,
                ExternallyChangedItemIds = [.. external.Order(StringComparer.Ordinal)],
            }, NimbusJsonContext.Default.RollbackResultPayload),
        };
    }

    private async Task<HashSet<string>> FindExternallyChangedAsync(SessionRecord session, List<ItemRecord> requested, ModuleRegistry registry, CancellationToken ct)
    {
        ScanContext ctx = contextFactory(session.SessionId);
        var moduleByTarget = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (ItemRecord item in requested)
            moduleByTarget[TargetKeys.Of(item.Target)] = item.ModuleId;

        async Task<StateSnapshot?> Read(TargetRef target, CancellationToken token)
        {
            if (!moduleByTarget.TryGetValue(TargetKeys.Of(target), out string? moduleId))
                return null;
            return await registry.Find(moduleId)!.Create().ReadStateAsync(target, ctx, token).ConfigureAwait(false);
        }

        // 롤백 대상 항목만 담은 사본을 비교한다. 읽지 못한 값(null)도 외부 변경으로 본다.
        IReadOnlyList<ExternalChange> changes = await ExternalChangeDetector.DetectAsync(
            [session with { Items = requested }], Read, DateTimeOffset.UtcNow, TimeSpan.MaxValue, ct).ConfigureAwait(false);
        return [.. changes.Select(c => c.ItemId)];
    }

    private static bool IsValidSessionId(string id) =>
        id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static IpcResponse Fail(IpcErrorCode code, string message) =>
        new() { Seq = 0, Ok = false, ErrorCode = code, ErrorMessage = message };
}

/// <summary>
/// 클라이언트가 보낸 대상 ID를 작업자가 직접 다시 스캔해 찾고(경로·키를 받지 않는다), 모듈의 Plan으로 정책을 적용한다.
/// 스캔에 없는 ID나 정책에 걸린 항목은 결과에서 빠진다.
/// </summary>
public sealed class ScanBasedChangeResolver(PreviewContext preview) : IChangeResolver
{
    public async Task<IReadOnlyList<PlannedChange>> ResolveAsync(IOptimizationModule module, IReadOnlyList<BatchItem> items, MutationContext ctx, CancellationToken ct)
    {
        ScanResult scan = await module.ScanAsync(ctx, ct).ConfigureAwait(false);
        var selection = new Selection([.. items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
        ChangeSet plan = await module.PreviewAsync(scan, selection, preview, ct).ConfigureAwait(false);

        // 변경은 Plan 순서(= 스캔 순서)를 따르고, 요청한 작업 이름과 같은 항목만 남긴다.
        var operationByTarget = items.GroupBy(i => i.TargetId).ToDictionary(g => g.Key, g => g.First().Operation);
        return [.. plan.Changes.Where(c => scan.Items.Any(s => s.Target == c.Target && operationByTarget.TryGetValue(s.TargetId, out var op) && op == c.Operation))];
    }
}
