using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Registry;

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
public sealed class CommandDispatcher(ModuleRegistry registry, IBatchExecutor batchExecutor, IProcessInspector inspector, IRollbackExecutor? rollbackExecutor = null)
{
    public async Task<IpcResponse> DispatchAsync(IpcRequest request, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
    {
        switch (request.Command)
        {
            case IpcCommand.QueryElevatedInfo:
                return QueryInfo(request);
            case IpcCommand.ApplyBatch:
                return await ApplyBatchAsync(request, reportProgress, ct).ConfigureAwait(false);
            case IpcCommand.RollbackItems:
                return await RollbackItemsAsync(request, ct).ConfigureAwait(false);
            default:
                // M1에서 명령별 처리기를 추가한다. 구현 전 명령은 실행하지 않고 거부한다.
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

        return await batchExecutor.ApplyAsync(payload, registry, reportProgress, ct).ConfigureAwait(false);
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

    private static IpcResponse Fail(IpcRequest request, IpcErrorCode code, string message) =>
        new() { Seq = request.Seq, Ok = false, ErrorCode = code, ErrorMessage = message };
}
