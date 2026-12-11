using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Engine.Transactions;

namespace Nimbus.Elevated;

/// <summary>배치 항목을 작업자가 다시 해석해 <see cref="PlannedChange"/>로 만든다(대상 재검증·허용 루트·보호 목록). M1에서 모듈별로 구현한다.</summary>
public interface IChangeResolver
{
    Task<IReadOnlyList<PlannedChange>> ResolveAsync(IOptimizationModule module, IReadOnlyList<BatchItem> items, MutationContext ctx, CancellationToken ct);
}

/// <summary>모듈별로 묶어 <see cref="SessionRunner"/>를 실행한다. 항목 오류는 SessionRunner가 격리한다(C11).</summary>
public sealed class SessionRunnerBatchExecutor(
    IChangeResolver resolver,
    IJournal journal,
    Func<string, MutationContext> contextFactory) : IBatchExecutor
{
    public async Task<IpcResponse> ApplyAsync(ApplyBatchPayload payload, ModuleRegistry registry, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        // 레지스트리의 실행 순서(ExecutionOrder)를 따른다.
        var groups = payload.Items
            .GroupBy(i => i.ModuleId, StringComparer.Ordinal)
            .OrderBy(g => registry.Modules.ToList().FindIndex(r => r.Descriptor.Id == g.Key))
            .ToList();

        MutationContext ctx = contextFactory(payload.SessionId);
        int failed = 0;
        int cancelled = 0;
        for (int i = 0; i < groups.Count; i++)
        {
            ModuleRegistration registration = registry.Find(groups[i].Key)!;
            IOptimizationModule module = registration.Create();
            IReadOnlyList<PlannedChange> changes = await resolver.ResolveAsync(module, [.. groups[i]], ctx, ct).ConfigureAwait(false);

            var runner = new SessionRunner(module, journal);
            SessionRunResult result = await runner.RunAsync(changes, planHash: null, ctx, ct).ConfigureAwait(false);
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
}
