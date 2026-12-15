// 설계 근거: architecture.md 프로세스 경계·IPC 절. 스캔 → 미리보기(Plan) → 적용 → 이력 흐름을 UI 프로세스에서 조율한다.
// 사용자 범위 항목은 이 프로세스에서 SessionRunner로 적용하고, 시스템 범위 항목은 상승 작업자에 ApplyBatch로 보낸다.
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Safety;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Storage.Sessions;
using Nimbus.Ui.Services;

namespace Nimbus.Ui.Services.Orchestration;

/// <param name="registry">UI 호스트용 모듈 레지스트리.</param>
/// <param name="scanContextFactory">스캔 컨텍스트 조립(읽기 전용 객체만).</param>
/// <param name="preview">Plan 단계 컨텍스트.</param>
/// <param name="userSessions">사용자 범위 이력 저장소를 쓰는 세션 서비스. 적용 결과·저널을 HistoryStore에 남긴다.</param>
/// <param name="elevated">시스템 범위 항목을 보낼 통로.</param>
/// <param name="safety">로컬 안전 스위치. 꺼진 모듈은 스캔·적용하지 않고, 철회된 규칙의 항목은 스캔 결과·적용에서 뺀다.</param>
public sealed class ModuleOrchestrator(
    ModuleRegistry registry,
    Func<ScanContext> scanContextFactory,
    PreviewContext preview,
    ModuleSessionService userSessions,
    IElevatedBatchChannel elevated,
    IClock clock,
    ISafetyGate? safety = null,
    SafeModeState? safeMode = null) : IModuleOrchestrator
{
    private readonly ISafetyGate _safety = safety ?? NullSafetyGate.Instance;

    /// <summary>
    /// 레지스트리의 모든 모듈을 실행 순서대로 스캔한다. 모듈 하나의 실패·시간 초과는 다른 모듈에 영향을 주지 않는다.
    /// 취소하면 예외 없이 그때까지 끝난 모듈의 결과만 돌려준다(S-03: 완료된 스캐너 결과만 S-04로).
    /// </summary>
    public async Task<IReadOnlyList<ModuleScanOutcome>> ScanAsync(IProgress<OrchestrationProgress>? progress, CancellationToken ct)
    {
        _safety.Refresh();
        var outcomes = new List<ModuleScanOutcome>();
        int total = registry.Modules.Count;
        foreach (ModuleRegistration registration in registry.Modules)
        {
            if (ct.IsCancellationRequested)
                break;
            if (_safety.IsModuleDisabled(registration.Descriptor.Id))
            {
                outcomes.Add(new ModuleScanOutcome(registration.Descriptor, null, null, Paused: true));
                progress?.Report(new OrchestrationProgress(OrchestrationStage.Scan, registration.Descriptor.Id, outcomes.Count, total));
                continue;
            }

            try
            {
                outcomes.Add(await ScanOneAsync(registration, ct).ConfigureAwait(false));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            progress?.Report(new OrchestrationProgress(OrchestrationStage.Scan, registration.Descriptor.Id, outcomes.Count, total));
        }
        return outcomes;
    }

    private async Task<ModuleScanOutcome> ScanOneAsync(ModuleRegistration registration, CancellationToken ct)
    {
        ModuleDescriptor descriptor = registration.Descriptor;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(descriptor.ScanTimeout);
        try
        {
            ScanResult scan = await registration.Create().ScanAsync(scanContextFactory(), timeout.Token).ConfigureAwait(false);
            return new ModuleScanOutcome(descriptor, _safety.WithoutRevoked(scan), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ModuleScanOutcome(descriptor, null, ErrorCodes.Timeout);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new ModuleScanOutcome(descriptor, null, ErrorCodes.Precondition);
        }
    }

    /// <summary>스캔에서 기본 선택된 항목만 고른 선택.</summary>
    public static Selection DefaultSelection(ScanResult scan, SelectionSource source = SelectionSource.Manual) =>
        new([.. scan.Items.Where(i => i.DefaultSelected).Select(i => i.TargetId)], new Dictionary<string, string>(), source);

    /// <summary>
    /// 선택한 항목으로 변경 계획을 만든다(읽기 전용). <paramref name="selections"/>에 없는 모듈과 변경이 0건인 모듈은 계획에서 뺀다.
    /// </summary>
    public async Task<ApplyPlan> PreviewAsync(
        IReadOnlyList<ModuleScanOutcome> scans, IReadOnlyDictionary<string, Selection> selections,
        IProgress<OrchestrationProgress>? progress, CancellationToken ct)
    {
        var plans = new List<ModulePlan>();
        var targets = scans.Where(s => s.Scan is not null && selections.ContainsKey(s.Descriptor.Id)).ToList();
        int visited = 0;
        foreach (ModuleScanOutcome outcome in targets)
        {
            ct.ThrowIfCancellationRequested();
            ModuleRegistration registration = registry.Find(outcome.Descriptor.Id)
                ?? throw new InvalidOperationException($"레지스트리에 없는 모듈: {outcome.Descriptor.Id}");
            ChangeSet set = await registration.Create()
                .PreviewAsync(outcome.Scan!, selections[outcome.Descriptor.Id], preview, ct).ConfigureAwait(false);
            if (set.Changes.Count > 0)
                plans.Add(new ModulePlan(outcome.Descriptor, outcome.Scan!, set));
            progress?.Report(new OrchestrationProgress(OrchestrationStage.Plan, outcome.Descriptor.Id, ++visited, targets.Count));
        }
        return new ApplyPlan(plans);
    }

    /// <summary>
    /// 계획을 적용한다. 사용자 범위는 모듈 순서대로 이 프로세스에서 실행하고, 시스템 범위는 마지막에 한 번의 ApplyBatch로 보낸다(UAC 한 번).
    /// 취소하면 진행 중인 항목만 마치고 남은 항목·모듈은 실행하지 않는다.
    /// </summary>
    public async Task<ApplyReport> ApplyAsync(
        ApplyPlan plan, SessionTrigger trigger, IProgress<OrchestrationProgress>? progress, CancellationToken ct)
    {
        var sessions = new List<SessionRecord>();
        // 안전 모드(크래시 루프)에서는 어떤 화면에서 왔든 적용하지 않는다.
        if (safeMode is { IsActive: true })
            return new ApplyReport(sessions, new MachineApplyReport(MachineApplyStatus.NotNeeded, null, 0, true, null), false);
        int done = 0;
        int total = plan.Modules.Count(m => m.UserChanges.Count > 0);

        foreach (ModulePlan module in plan.Modules.Where(m => m.UserChanges.Count > 0))
        {
            if (ct.IsCancellationRequested)
                break;

            // 적용 직전 확인: 진행 중이던 세션도 꺼진 모듈·철회된 규칙의 남은 항목은 건너뛴다(6.3절).
            _safety.Refresh();
            if (_safety.IsModuleDisabled(module.Descriptor.Id))
                continue;
            PlannedChange[] userChanges = [.. module.UserChanges.Where(c => !_safety.IsChangeRevoked(c))];
            if (userChanges.Length == 0)
                continue;

            ModuleRegistration registration = registry.Find(module.Descriptor.Id)!;
            var (session, _) = await userSessions.ApplyAsync(
                registration.Create(), userChanges, module.ChangeSet.PlanHash, null, trigger, ct).ConfigureAwait(false);
            sessions.Add(session);
            progress?.Report(new OrchestrationProgress(OrchestrationStage.Apply, module.Descriptor.Id, ++done, total));
        }

        MachineApplyReport machine = await ApplyMachineAsync(plan, progress, ct).ConfigureAwait(false);
        return new ApplyReport(sessions, machine, ct.IsCancellationRequested);
    }

    private async Task<MachineApplyReport> ApplyMachineAsync(ApplyPlan plan, IProgress<OrchestrationProgress>? progress, CancellationToken ct)
    {
        var items = new List<BatchItem>();
        _safety.Refresh();
        foreach (ModulePlan module in plan.Modules.Where(m => !_safety.IsModuleDisabled(m.Descriptor.Id)))
        {
            foreach (PlannedChange change in module.MachineChanges.Where(c => !_safety.IsChangeRevoked(c)))
            {
                // 작업자는 대상 ID로 다시 스캔해 대상을 찾는다. 경로·키는 보내지 않는다.
                ScanItem? scanItem = module.Scan.Items.FirstOrDefault(i => i.Target == change.Target);
                if (scanItem is null)
                    continue;
                items.Add(new BatchItem { ModuleId = change.ModuleId, Operation = change.Operation, TargetId = scanItem.TargetId, Params = change.Parameters });
            }
        }

        if (items.Count == 0)
            return new MachineApplyReport(MachineApplyStatus.NotNeeded, null, 0, true, null);
        if (ct.IsCancellationRequested)
            return new MachineApplyReport(MachineApplyStatus.Cancelled, null, items.Count, false, null);

        string sessionId = SessionIds.New(clock.UtcNow, machine: true);
        var payload = new ApplyBatchPayload { SessionId = sessionId, Items = items };
        ElevatedBatchResult result = await elevated.ApplyBatchAsync(
            payload,
            p => progress?.Report(new OrchestrationProgress(OrchestrationStage.Apply, p.Message, p.Percent, 100)),
            ct).ConfigureAwait(false);

        return result.Status switch
        {
            ElevatedBatchStatus.ElevationDeclined => new MachineApplyReport(MachineApplyStatus.ElevationDeclined, sessionId, items.Count, false, null),
            ElevatedBatchStatus.Unavailable => new MachineApplyReport(MachineApplyStatus.Unavailable, sessionId, items.Count, false, result.Detail),
            _ => new MachineApplyReport(MachineApplyStatus.Completed, sessionId, items.Count, result.Response!.Ok, result.Response.ErrorCode?.ToString()),
        };
    }
}
