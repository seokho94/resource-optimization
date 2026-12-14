using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Scheduling;
using Nimbus.Core.Serialization;
using ITaskRegistrar = Nimbus.Engine.Abstractions.ITaskRegistrar;
using Nimbus.Engine.Model;
using Nimbus.Engine.Registry;
using Nimbus.Engine.Safety;

namespace Nimbus.Elevated;

/// <summary>ApplyBatch 실행기. 모듈 레지스트리에서 찾은 모듈을 SessionRunner로 실행한다.</summary>
public interface IBatchExecutor
{
    /// <param name="payload">모든 항목의 모듈이 레지스트리에 있음을 확인한 뒤 호출한다.</param>
    Task<IpcResponse> ApplyAsync(ApplyBatchPayload payload, ModuleRegistry registry, Func<IpcProgress, Task> reportProgress, CancellationToken ct);
}

/// <summary>
/// 명령 → 모듈 레지스트리 → SessionRunner 경로(architecture.md 3.2.5). IPC 서버가 이미 화이트리스트·seq·토큰을 확인했고,
/// 여기서는 페이로드 형식과 모듈 허용 여부를 다시 확인한다. 경로를 받는 명령은 없다.
/// </summary>
public sealed class CommandDispatcher(
    ModuleRegistry registry, IBatchExecutor batchExecutor, IProcessInspector inspector, IRollbackExecutor? rollbackExecutor = null,
    RestorePointPolicy? restorePoints = null, IRecoveryService? recovery = null, ITaskRegistrar? taskRegistrar = null,
    Nimbus.Core.Safety.ISafetyGate? safety = null)
{
    private readonly Nimbus.Core.Safety.ISafetyGate _safety = safety ?? Nimbus.Core.Safety.NullSafetyGate.Instance;

    // 이 작업자가 만들어 아직 End하지 않은 복원 지점 순번. 클라이언트가 임의 순번으로 End를 부르지 못하게 한다.
    private readonly HashSet<long> _openRestorePoints = [];
    private readonly Lock _restoreLock = new();

    public async Task<IpcResponse> DispatchAsync(IpcRequest request, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        switch (request.Command)
        {
            case IpcCommand.QueryElevatedInfo:
                return QueryInfo(request);
            case IpcCommand.ApplyBatch:
                return await ApplyBatchAsync(request, reportProgress, ct).ConfigureAwait(false);
            case IpcCommand.RestoreRiskySetting:
                return await RestoreRiskySettingAsync(request, reportProgress, ct).ConfigureAwait(false);
            case IpcCommand.RollbackItems:
                return await RollbackItemsAsync(request, ct).ConfigureAwait(false);
            case IpcCommand.RunDefragOptimize:
                return await RunDefragOptimizeAsync(request, reportProgress, ct).ConfigureAwait(false);
            case IpcCommand.SetScheduledDefragEnabled:
                return await SetScheduledDefragEnabledAsync(request, reportProgress, ct).ConfigureAwait(false);
            case IpcCommand.CreateRestorePoint:
                return CreateRestorePoint(request);
            case IpcCommand.EndRestorePoint:
                return EndRestorePoint(request);
            case IpcCommand.RegisterScheduledCleanup:
                return RegisterScheduledCleanup(request);
            case IpcCommand.ProcessRecoveryFlags:
                return recovery is null
                    ? Fail(request, IpcErrorCode.OperationFailed, "ProcessRecoveryFlags는 이 작업자에서 지원하지 않습니다.")
                    : Stamp(await recovery.ProcessAsync(registry, ct).ConfigureAwait(false), request);
            default:
                // 구현 전 명령은 실행하지 않고 거부한다.
                return Fail(request, IpcErrorCode.OperationFailed, $"명령 {request.Command}은(는) 아직 지원하지 않습니다.");
        }
    }

    private IpcResponse QueryInfo(IpcRequest request)
    {
        ProcessInfo self = inspector.QueryCurrent();
        return new IpcResponse
        {
            Seq = request.Seq,
            Ok = self.IsElevated == true,
            ErrorCode = self.IsElevated == true ? null : IpcErrorCode.PermissionDenied,
            ErrorMessage = self.IsElevated == true ? null : "상승되지 않은 프로세스입니다.",
        };
    }

    private async Task<IpcResponse> ApplyBatchAsync(IpcRequest request, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        ApplyBatchPayload? payload;
        try
        {
            payload = request.Payload?.Deserialize(NimbusJsonContext.Default.ApplyBatchPayload);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null || payload.Items.Count == 0 || string.IsNullOrWhiteSpace(payload.SessionId))
            return Fail(request, IpcErrorCode.InvalidRequest, "ApplyBatch 페이로드가 올바르지 않습니다.");

        // 레지스트리에 없는 모듈(이 호스트에서 허용되지 않은 모듈 포함)이 하나라도 있으면 아무것도 실행하지 않는다.
        foreach (BatchItem item in payload.Items)
        {
            if (registry.Find(item.ModuleId) is null)
                return Fail(request, IpcErrorCode.PolicyViolation, $"이 호스트에서 허용되지 않은 모듈: {item.ModuleId}");
        }

        // 로컬 안전 스위치(safety.json): 꺼진 모듈이나 철회된 규칙의 항목이 있으면 아무것도 실행하지 않는다(6.2·6.3절). 정리 항목 ID는 '규칙ID[:프로필]'이다.
        _safety.Refresh();
        foreach (BatchItem item in payload.Items)
        {
            if (_safety.IsModuleDisabled(item.ModuleId) || _safety.IsRuleRevoked(item.TargetId.Split(':')[0]))
                return Fail(request, IpcErrorCode.PolicyViolation, $"안전 스위치로 중지된 항목: {item.ModuleId}");
        }

        return await batchExecutor.ApplyAsync(payload, registry, reportProgress, ct).ConfigureAwait(false);
    }

    // F-23. 두 명령 모두 모듈 F-23의 고정 작업으로 바꿔 ApplyBatch와 같은 경로(재스캔 → 정책 → SessionRunner)로 실행한다.
    private async Task<IpcResponse> RunDefragOptimizeAsync(IpcRequest request, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        RunDefragOptimizePayload? payload;
        try
        {
            payload = request.Payload?.Deserialize(NimbusJsonContext.Default.RunDefragOptimizePayload);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.SessionId) || !Nimbus.Engine.Abstractions.DefragCommand.IsValidVolume(payload.Volume))
            return Fail(request, IpcErrorCode.InvalidRequest, "RunDefragOptimize 페이로드가 올바르지 않습니다.");

        return await ApplyDiskBatchAsync(request, payload.SessionId, "RunDefragOptimize", "volume:" + payload.Volume, reportProgress, ct).ConfigureAwait(false);
    }

    private async Task<IpcResponse> SetScheduledDefragEnabledAsync(IpcRequest request, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        SetScheduledDefragPayload? payload;
        try
        {
            payload = request.Payload?.Deserialize(NimbusJsonContext.Default.SetScheduledDefragPayload);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null || string.IsNullOrWhiteSpace(payload.SessionId))
            return Fail(request, IpcErrorCode.InvalidRequest, "SetScheduledDefragEnabled 페이로드가 올바르지 않습니다.");

        // L1: 켜기만 예외 허용. 끄기 요청은 어떤 것도 실행하지 않고 거부한다.
        if (Nimbus.Core.Policy.PolicyEvaluator.EvaluateScheduledTaskChange(Nimbus.Core.Policy.L1Rules.ScheduledDefragTaskPath, payload.Enabled).IsDenied)
            return Fail(request, IpcErrorCode.PolicyViolation, "예약 조각 모음 작업은 켜기만 허용됩니다.");

        return await ApplyDiskBatchAsync(request, payload.SessionId, "SetScheduledDefragEnabled", "defrag.schedule", reportProgress, ct).ConfigureAwait(false);
    }

    private async Task<IpcResponse> ApplyDiskBatchAsync(
        IpcRequest request, string sessionId, string operation, string targetId, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        const string DiskModuleId = "F-23";
        if (registry.Find(DiskModuleId) is null)
            return Fail(request, IpcErrorCode.PolicyViolation, $"이 호스트에서 허용되지 않은 모듈: {DiskModuleId}");

        var batch = new ApplyBatchPayload
        {
            SessionId = sessionId,
            Items = [new BatchItem { ModuleId = DiskModuleId, Operation = operation, TargetId = targetId }],
        };
        return Stamp(await batchExecutor.ApplyAsync(batch, registry, reportProgress, ct).ConfigureAwait(false), request);
    }

    /// <summary>
    /// F-17 위험 설정 원상 복구(modules.md 3.7.4·3.7.6절). 항목은 F-17 모듈의 RestoreRiskySetting 작업과 알려진 대상 ID만 허용하고,
    /// 바꿀 값(<c>desired</c> 인수)이 있으면 켜는 방향(서비스 "Manual", 정책 값 "Deleted")이 아닌 요청을 L1에서 거부한다.
    /// 복원 지점을 시도한 뒤(만들 수 없으면 사용자가 <c>restorePoint=skip</c>을 고른 경우만 계속) 모듈 배치 경로로 실행한다.
    /// </summary>
    private async Task<IpcResponse> RestoreRiskySettingAsync(IpcRequest request, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        ApplyBatchPayload? payload;
        try
        {
            payload = request.Payload?.Deserialize(NimbusJsonContext.Default.ApplyBatchPayload);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null || payload.Items.Count == 0 || string.IsNullOrWhiteSpace(payload.SessionId))
            return Fail(request, IpcErrorCode.InvalidRequest, "RestoreRiskySetting 페이로드가 올바르지 않습니다.");

        foreach (BatchItem item in payload.Items)
        {
            if (item.ModuleId != "F-17" || item.Operation != Nimbus.Modules.Health.Win10ReadinessModule.RestoreOperation
                || !Nimbus.Modules.Health.Win10ReadinessModule.TryGetRestoreTarget(item.TargetId, out var target))
                return Fail(request, IpcErrorCode.PolicyViolation, "F-17 위험 설정 복구 대상이 아닙니다.");

            string? desired = null;
            item.Params?.TryGetValue("desired", out desired);
            if (Nimbus.Core.Policy.RiskyRestoreRules.EvaluateRequested(target, desired).IsDenied)
                return Fail(request, IpcErrorCode.PolicyViolation, "켜는 방향의 복구만 허용됩니다(L1).");
        }

        if (registry.Find("F-17") is null)
            return Fail(request, IpcErrorCode.PolicyViolation, "이 호스트에서 허용되지 않은 모듈: F-17");

        // A-6.1: 시스템 범위 설정 변경이므로 복원 지점을 시도한다.
        long openSequence = 0;
        if (restorePoints is not null)
        {
            RestorePointOutcome outcome = restorePoints.Attempt(RestorePointRequirement.Attempt, "Nimbus 변경 전");
            if (outcome.Kind == RestorePointOutcomeKind.Created)
            {
                openSequence = outcome.SequenceNumber;
            }
            else if (!outcome.CanProceedWithoutPrompt
                && !payload.Items.All(i => i.Params is not null && i.Params.TryGetValue("restorePoint", out string? v) && v == "skip"))
            {
                return Fail(request, IpcErrorCode.OperationFailed, "복원 지점을 만들지 못했습니다. 계속할지 선택해야 합니다.");
            }
        }

        try
        {
            return Stamp(await batchExecutor.ApplyAsync(payload, registry, reportProgress, ct).ConfigureAwait(false), request);
        }
        finally
        {
            if (openSequence > 0)
                restorePoints!.End(new RestorePointOutcome(RestorePointOutcomeKind.Created, RestorePointSkipReason.None, [], openSequence));
        }
    }

    /// <summary>
    /// F-19 '가장 높은 권한' 예약 정리 작업 등록. 작업 경로와 실행 파일은 작업자가 고정 값(ScheduledCleanupTask)으로 정하며
    /// 페이로드에는 일정·사용 여부만 있다(알 수 없는 필드는 역직렬화에서 거부).
    /// </summary>
    private IpcResponse RegisterScheduledCleanup(IpcRequest request)
    {
        if (taskRegistrar is null)
            return Fail(request, IpcErrorCode.OperationFailed, "RegisterScheduledCleanup는 이 작업자에서 지원하지 않습니다.");

        RegisterScheduledCleanupPayload? payload;
        try
        {
            payload = request.Payload?.Deserialize(NimbusJsonContext.Default.RegisterScheduledCleanupPayload);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null || !payload.Schedule.IsValid())
            return Fail(request, IpcErrorCode.InvalidRequest, "RegisterScheduledCleanup 페이로드가 올바르지 않습니다.");

        string xml = ScheduledTaskSnapshot.BuildXml(payload.Schedule, ScheduledCleanupTask.ExecutablePath(), payload.Enabled, highest: true);
        try
        {
            taskRegistrar.Register(ScheduledCleanupTask.TaskPath, xml);
        }
        catch (UnauthorizedAccessException)
        {
            return Fail(request, IpcErrorCode.PermissionDenied, "예약 작업을 등록할 권한이 없습니다.");
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or IOException or InvalidOperationException)
        {
            return Fail(request, IpcErrorCode.OperationFailed, "예약 작업을 등록하지 못했습니다.");
        }

        return new IpcResponse { Seq = request.Seq, Ok = true };
    }

    private async Task<IpcResponse> RollbackItemsAsync(IpcRequest request, CancellationToken ct)
    {
        if (rollbackExecutor is null)
            return Fail(request, IpcErrorCode.OperationFailed, "RollbackItems는 이 작업자에서 지원하지 않습니다.");

        RollbackItemsPayload? payload;
        try
        {
            payload = request.Payload?.Deserialize(NimbusJsonContext.Default.RollbackItemsPayload);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null || payload.ItemIds.Count == 0 || string.IsNullOrWhiteSpace(payload.SessionId))
            return Fail(request, IpcErrorCode.InvalidRequest, "RollbackItems 페이로드가 올바르지 않습니다.");

        return await rollbackExecutor.RollbackAsync(payload, registry, ct).ConfigureAwait(false);
    }

    private IpcResponse CreateRestorePoint(IpcRequest request)
    {
        if (restorePoints is null)
            return Fail(request, IpcErrorCode.OperationFailed, "CreateRestorePoint는 이 작업자에서 지원하지 않습니다.");

        CreateRestorePointPayload? payload = null;
        if (request.Payload is { } element)
        {
            try
            {
                payload = element.Deserialize(NimbusJsonContext.Default.CreateRestorePointPayload);
            }
            catch (JsonException)
            {
            }

            if (payload is null)
                return Fail(request, IpcErrorCode.InvalidRequest, "CreateRestorePoint 페이로드가 올바르지 않습니다.");
        }

        // 설명 문자열은 작업자가 만든다(F-21).
        RestorePointRequirement requirement = payload?.Mandatory == true ? RestorePointRequirement.Mandatory : RestorePointRequirement.Attempt;
        RestorePointOutcome outcome = restorePoints.Attempt(requirement, "Nimbus 변경 전");
        if (outcome.Kind == RestorePointOutcomeKind.Created)
        {
            lock (_restoreLock)
                _openRestorePoints.Add(outcome.SequenceNumber);
        }

        var result = new RestorePointResultPayload
        {
            Kind = outcome.Kind.ToString(),
            SkipReason = outcome.SkipReason.ToString(),
            Choices = [.. outcome.Choices.Select(c => c.ToString())],
            SequenceNumber = outcome.SequenceNumber,
        };
        IpcErrorCode? error = outcome.Kind switch
        {
            RestorePointOutcomeKind.NeedsUserConfirmation => IpcErrorCode.OperationFailed,
            RestorePointOutcomeKind.Blocked => IpcErrorCode.PolicyViolation,
            _ => null,
        };
        return new IpcResponse
        {
            Seq = request.Seq,
            Ok = error is null,
            ErrorCode = error,
            ErrorMessage = error is null ? null : "복원 지점을 만들지 못했습니다. 선택이 필요합니다.",
            Payload = JsonSerializer.SerializeToElement(result, NimbusJsonContext.Default.RestorePointResultPayload),
        };
    }

    private IpcResponse EndRestorePoint(IpcRequest request)
    {
        if (restorePoints is null)
            return Fail(request, IpcErrorCode.OperationFailed, "EndRestorePoint는 이 작업자에서 지원하지 않습니다.");

        EndRestorePointPayload? payload;
        try
        {
            payload = request.Payload?.Deserialize(NimbusJsonContext.Default.EndRestorePointPayload);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null || payload.SequenceNumber <= 0)
            return Fail(request, IpcErrorCode.InvalidRequest, "EndRestorePoint 페이로드가 올바르지 않습니다.");

        bool known;
        lock (_restoreLock)
            known = _openRestorePoints.Remove(payload.SequenceNumber);
        if (!known)
            return Fail(request, IpcErrorCode.TargetNotFound, "이 작업자가 만든 열린 복원 지점이 아닙니다.");

        restorePoints.End(new RestorePointOutcome(RestorePointOutcomeKind.Created, RestorePointSkipReason.None, [], payload.SequenceNumber));
        return new IpcResponse { Seq = request.Seq, Ok = true };
    }

    private static IpcResponse Stamp(IpcResponse response, IpcRequest request) => response with { Seq = request.Seq };

    private static IpcResponse Fail(IpcRequest request, IpcErrorCode code, string message) =>
        new() { Seq = request.Seq, Ok = false, ErrorCode = code, ErrorMessage = message };
}
