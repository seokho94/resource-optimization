// 설계 근거: ui-ux.md S-11, architecture.md 6.3절. 이력 세션 목록·롤백·'모든 설정 되돌리기'(--revert-all)의 통로.
using System.IO;
using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Recovery;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Ui.Services.Orchestration;

using TargetState = Nimbus.Core.History.StateSnapshot;

namespace Nimbus.Ui.Services;

/// <summary>S-11 항목 한 줄. <see cref="ExternallyChanged"/>는 기록된 변경 후 값과 현재 값이 달라진 항목(N12)이다.</summary>
public sealed record HistoryItem(
    string ItemId,
    string ModuleId,
    string Name,
    ItemState State,
    bool CanRollback,
    bool NeedsAdmin,
    bool ExternallyChanged);

/// <summary>S-11 세션 한 줄(날짜·모듈·항목 수).</summary>
public sealed record HistorySession(
    string SessionId,
    DateTimeOffset StartedAt,
    SessionKind Kind,
    SessionTrigger Trigger,
    bool IsMachine,
    IReadOnlyList<HistoryItem> Items)
{
    public IReadOnlyList<string> ModuleIds { get; } = [.. Items.Select(i => i.ModuleId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>되돌릴 수 있는 항목이 하나라도 있다(외부 변경 항목은 제외).</summary>
    public bool CanRollback => Kind == SessionKind.Apply && Items.Any(i => i.CanRollback && !i.ExternallyChanged);
}

/// <param name="RolledBack">되돌린 항목 수.</param>
/// <param name="Failed">되돌리지 못한 항목 수.</param>
/// <param name="ExternallyChanged">외부에서 바뀌어 대상에서 뺀 항목 수. 실패로 세지 않는다.</param>
public sealed record HistoryRollbackResult(int RolledBack, int Failed, int ExternallyChanged, string? ErrorCode = null)
{
    public bool Succeeded => Failed == 0 && ErrorCode is null;

    public static HistoryRollbackResult Combine(IEnumerable<HistoryRollbackResult> parts)
    {
        int rolledBack = 0, failed = 0, external = 0;
        string? code = null;
        foreach (var p in parts)
        {
            rolledBack += p.RolledBack;
            failed += p.Failed;
            external += p.ExternallyChanged;
            code ??= p.ErrorCode;
        }
        return new HistoryRollbackResult(rolledBack, failed, external, code);
    }
}

/// <summary>이력 조회·롤백 통로. 테스트에서는 가짜로 바꾼다.</summary>
public interface IHistoryService
{
    Task<IReadOnlyList<HistorySession>> LoadAsync(CancellationToken ct);

    /// <summary>세션(<paramref name="itemIds"/>가 null이면 되돌릴 수 있는 모든 항목) 또는 선택한 항목만 되돌린다.</summary>
    Task<HistoryRollbackResult> RollbackAsync(HistorySession session, IReadOnlyList<string>? itemIds, CancellationToken ct);

    /// <summary>되돌릴 수 있는 모든 세션을 최신부터 되돌린다(제거 시 '설정 되돌린 뒤 제거').</summary>
    Task<HistoryRollbackResult> RevertAllAsync(CancellationToken ct);
}

public sealed class EmptyHistoryService : IHistoryService
{
    public Task<IReadOnlyList<HistorySession>> LoadAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<HistorySession>>([]);

    public Task<HistoryRollbackResult> RollbackAsync(HistorySession session, IReadOnlyList<string>? itemIds, CancellationToken ct) =>
        Task.FromResult(new HistoryRollbackResult(0, 0, 0, "E_UNSUPPORTED"));

    public Task<HistoryRollbackResult> RevertAllAsync(CancellationToken ct) => Task.FromResult(new HistoryRollbackResult(0, 0, 0));
}

/// <summary>상승 작업자에게 RollbackItems를 보내는 통로(시스템 범위 항목). 테스트에서는 가짜로 바꾼다.</summary>
public interface IElevatedRollbackChannel
{
    Task<ElevatedBatchResult> RollbackItemsAsync(RollbackItemsPayload payload, CancellationToken ct);
}

/// <summary>
/// 사용자 범위 이력은 이 프로세스에서, 시스템 범위 이력은 RollbackItems로 되돌린다(관리자 범위 항목은 Elevated가 실행).
/// </summary>
/// <param name="userStore">사용자 범위 이력.</param>
/// <param name="machineStore">시스템 범위 이력(읽기). 읽을 수 없는 구성이면 null.</param>
/// <param name="userSessions">사용자 범위 롤백 실행기.</param>
/// <param name="modules">모듈 ID → 모듈(이 호스트에서 허용된 모듈만).</param>
/// <param name="scanContextFactory">현재 상태 읽기용 스캔 컨텍스트.</param>
public sealed class StoreHistoryService(
    HistoryStore userStore,
    HistoryStore? machineStore,
    ModuleSessionService userSessions,
    Func<string, IOptimizationModule?> modules,
    Func<ScanContext> scanContextFactory,
    IElevatedRollbackChannel elevated,
    TimeProvider? time = null) : IHistoryService
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public async Task<IReadOnlyList<HistorySession>> LoadAsync(CancellationToken ct)
    {
        var records = ReadAll();
        var external = await FindExternalAsync(records, ct).ConfigureAwait(false);
        return [.. records
            .OrderByDescending(r => r.StartedAt)
            .Select(r => ToSession(r, external))];
    }

    public async Task<HistoryRollbackResult> RollbackAsync(HistorySession session, IReadOnlyList<string>? itemIds, CancellationToken ct)
    {
        var records = ReadAll();
        var record = records.FirstOrDefault(r => r.SessionId == session.SessionId);
        if (record is null)
            return new HistoryRollbackResult(0, 0, 0, "E_SESSION_NOT_FOUND");
        var external = await FindExternalAsync(records, ct).ConfigureAwait(false);
        return await RollbackRecordAsync(record, itemIds, external, ct).ConfigureAwait(false);
    }

    public async Task<HistoryRollbackResult> RevertAllAsync(CancellationToken ct)
    {
        var records = ReadAll();
        var external = await FindExternalAsync(records, ct).ConfigureAwait(false);
        var parts = new List<HistoryRollbackResult>();
        foreach (var record in records.Where(r => r.Kind == SessionKind.Apply).OrderByDescending(r => r.StartedAt))
        {
            if (!record.Items.Any(IsRollbackable))
                continue;
            parts.Add(await RollbackRecordAsync(record, null, external, ct).ConfigureAwait(false));
        }
        return HistoryRollbackResult.Combine(parts);
    }

    private async Task<HistoryRollbackResult> RollbackRecordAsync(
        SessionRecord record, IReadOnlyList<string>? itemIds, HashSet<(string, string)> external, CancellationToken ct)
    {
        if (record.Kind != SessionKind.Apply)
            return new HistoryRollbackResult(0, 0, 0, "E_NOT_ROLLBACKABLE");

        var candidates = record.Items
            .Where(i => IsRollbackable(i) && (itemIds is null || itemIds.Contains(i.ItemId)))
            .ToList();
        var skipped = candidates.Where(i => external.Contains((record.SessionId, i.ItemId))).ToList();
        var targets = candidates.Except(skipped).ToList();
        if (targets.Count == 0)
            return new HistoryRollbackResult(0, 0, skipped.Count);

        var part = record.Scope == SessionScope.Machine
            ? await RollbackMachineAsync(record, targets, ct).ConfigureAwait(false)
            : await RollbackUserAsync(record, targets, ct).ConfigureAwait(false);
        return part with { ExternallyChanged = part.ExternallyChanged + skipped.Count };
    }

    private async Task<HistoryRollbackResult> RollbackUserAsync(SessionRecord record, List<ItemRecord> targets, CancellationToken ct)
    {
        var parts = new List<HistoryRollbackResult>();
        foreach (var group in targets.GroupBy(i => i.ModuleId, StringComparer.Ordinal))
        {
            var module = modules(group.Key);
            if (module is null)
            {
                parts.Add(new HistoryRollbackResult(0, group.Count(), 0, "E_MODULE_UNAVAILABLE"));
                continue;
            }

            var result = await userSessions.RollbackAsync(module, record.SessionId, [.. group.Select(i => i.ItemId)], ct).ConfigureAwait(false);
            int ok = result.Items.Count(r => r.Status is RollbackStatus.RolledBack or RollbackStatus.AlreadyAtBefore or RollbackStatus.TargetGone);
            parts.Add(new HistoryRollbackResult(ok, group.Count() - ok, 0, result.Items.FirstOrDefault(r => r.ErrorCode is not null)?.ErrorCode));
        }
        return HistoryRollbackResult.Combine(parts);
    }

    private async Task<HistoryRollbackResult> RollbackMachineAsync(SessionRecord record, List<ItemRecord> targets, CancellationToken ct)
    {
        var payload = new RollbackItemsPayload { SessionId = record.SessionId, ItemIds = [.. targets.Select(i => i.ItemId)] };
        var result = await elevated.RollbackItemsAsync(payload, ct).ConfigureAwait(false);
        switch (result.Status)
        {
            case ElevatedBatchStatus.ElevationDeclined:
                return new HistoryRollbackResult(0, targets.Count, 0, "E_ELEVATION_DECLINED");
            case ElevatedBatchStatus.Unavailable:
                return new HistoryRollbackResult(0, targets.Count, 0, "E_ELEVATED_UNAVAILABLE");
        }

        var response = result.Response!;
        int external = 0;
        if (response.Payload is { } element)
        {
            var parsed = element.Deserialize(NimbusJsonContext.Default.RollbackResultPayload);
            external = parsed?.ExternallyChangedItemIds.Count ?? 0;
        }

        if (response.Ok)
            return new HistoryRollbackResult(targets.Count, 0, 0);

        // 작업자는 항목별 성패를 돌려주지 않는다. 외부 변경을 뺀 나머지는 실패로 보고, 화면을 다시 읽어 실제 상태를 보여 준다.
        return new HistoryRollbackResult(0, Math.Max(1, targets.Count - external), external, response.ErrorCode?.ToString());
    }

    private static bool IsRollbackable(ItemRecord item) =>
        item.State == ItemState.Verified && item.RollbackKind != RollbackKind.None && item.Before is not null;

    private List<SessionRecord> ReadAll()
    {
        var all = new List<SessionRecord>();
        foreach (var store in new[] { userStore, machineStore }.OfType<HistoryStore>())
        {
            IReadOnlyList<string> files;
            try { files = store.ListSessionFiles(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            foreach (var file in files)
            {
                try { all.Add(store.ReadSession(file)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException) { }
            }
        }
        return all;
    }

    /// <summary>
    /// 최근 verified 항목의 현재 값을 읽어 외부 변경을 찾는다. 같은 대상을 더 나중 세션이 바꿨다면 앞선 항목은 '덮어써진 것'이지
    /// 외부 변경이 아니므로 검사에서 뺀다. 읽지 못한 대상은 외부 변경으로 세지 않는다.
    /// </summary>
    private async Task<HashSet<(string SessionId, string ItemId)>> FindExternalAsync(IReadOnlyList<SessionRecord> records, CancellationToken ct)
    {
        var applies = records.Where(r => r.Kind == SessionKind.Apply).ToList();
        var latestByTarget = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var r in applies)
        {
            foreach (var i in r.Items.Where(i => i.State == ItemState.Verified))
            {
                var key = TargetKeys.Of(i.Target);
                if (!latestByTarget.TryGetValue(key, out var seen) || r.StartedAt > seen)
                    latestByTarget[key] = r.StartedAt;
            }
        }

        var infoByTarget = new Dictionary<string, (string ModuleId, TargetState Expected)>(StringComparer.Ordinal);
        var filtered = new List<SessionRecord>();
        foreach (var r in applies)
        {
            var items = r.Items.Where(i => i.State == ItemState.Verified && latestByTarget[TargetKeys.Of(i.Target)] == r.StartedAt).ToList();
            foreach (var i in items.Where(i => i.After is not null))
                infoByTarget[TargetKeys.Of(i.Target)] = (i.ModuleId, i.After!);
            filtered.Add(r with { Items = items });
        }

        var ctx = scanContextFactory();
        async Task<TargetState?> Read(TargetRef target, CancellationToken token)
        {
            if (!infoByTarget.TryGetValue(TargetKeys.Of(target), out var info))
                return null;
            try
            {
                var module = modules(info.ModuleId);
                var current = module is null ? null : await module.ReadStateAsync(target, ctx, token).ConfigureAwait(false);
                return current ?? info.Expected;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return info.Expected;
            }
        }

        var changes = await ExternalChangeDetector.DetectAsync(filtered, Read, _time.GetUtcNow(), ExternalChangeDetector.DefaultWindow, ct).ConfigureAwait(false);
        return [.. changes.Select(c => (c.SessionId, c.ItemId))];
    }

    private static HistorySession ToSession(SessionRecord r, HashSet<(string SessionId, string ItemId)> external) => new(
        r.SessionId, r.StartedAt, r.Kind, r.Trigger, r.Scope == SessionScope.Machine,
        [.. r.Items.Select(i => new HistoryItem(
            i.ItemId, i.ModuleId, i.DisplayName ?? i.ItemId, i.State,
            r.Kind == SessionKind.Apply && IsRollbackable(i),
            i.RequiredPrivilege == RequiredPrivilege.Admin || r.Scope == SessionScope.Machine,
            external.Contains((r.SessionId, i.ItemId))))]);
}
