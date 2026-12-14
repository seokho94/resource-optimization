using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Serialization;
using Nimbus.Ipc;

namespace Nimbus.Ui.Services.Orchestration;

public enum ElevatedBatchStatus
{
    /// <summary>작업자가 ApplyBatch를 처리하고 응답했다. 항목별 성패는 <see cref="ElevatedBatchResult.Response"/>를 본다.</summary>
    Completed,

    /// <summary>사용자가 UAC를 취소했다. 시스템 범위 항목은 권한 없음으로 건너뛴다(C6).</summary>
    ElevationDeclined,

    /// <summary>작업자 시작·신뢰 검증·연결 실패. 시스템 범위 항목은 실행되지 않았다.</summary>
    Unavailable,
}

public sealed record ElevatedBatchResult(ElevatedBatchStatus Status, IpcResponse? Response, string? Detail = null);

/// <summary>상승 작업자로 ApplyBatch를 보내는 통로. 테스트에서는 가짜로 바꾼다.</summary>
public interface IElevatedBatchChannel
{
    Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct);
}

/// <summary>
/// <see cref="ElevationLauncher"/>로 작업자를 시작하고 <see cref="IpcClient"/>로 연결한다(architecture.md 3절).
/// 연결은 처음 필요할 때 한 번 만들어 재사용한다.
/// </summary>
public sealed class IpcElevatedBatchChannel(ElevationLauncher launcher) : IElevatedBatchChannel, IElevatedRollbackChannel, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IpcClient? _client;

    public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct) =>
        SendAsync(IpcCommand.ApplyBatch, JsonSerializer.SerializeToElement(payload, NimbusJsonContext.Default.ApplyBatchPayload), onProgress, ct);

    public Task<ElevatedBatchResult> RollbackItemsAsync(RollbackItemsPayload payload, CancellationToken ct) =>
        SendAsync(IpcCommand.RollbackItems, JsonSerializer.SerializeToElement(payload, NimbusJsonContext.Default.RollbackItemsPayload), null, ct);

    public Task<ElevatedBatchResult> RegisterScheduledCleanupAsync(RegisterScheduledCleanupPayload payload, CancellationToken ct) =>
        SendAsync(IpcCommand.RegisterScheduledCleanup,
            JsonSerializer.SerializeToElement(payload, NimbusJsonContext.Default.RegisterScheduledCleanupPayload), null, ct);

    private async Task<ElevatedBatchResult> SendAsync(IpcCommand command, JsonElement element, Action<IpcProgress>? onProgress, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_client is null)
            {
                ElevationLaunchResult launch = launcher.Launch();
                switch (launch.Outcome)
                {
                    case ElevationOutcome.UserCancelled:
                        return new ElevatedBatchResult(ElevatedBatchStatus.ElevationDeclined, null);
                    case ElevationOutcome.TrustFailed:
                        return new ElevatedBatchResult(ElevatedBatchStatus.Unavailable, null, $"trust:{launch.TrustFailure}");
                    case ElevationOutcome.StartFailed:
                        return new ElevatedBatchResult(ElevatedBatchStatus.Unavailable, null, $"start:{launch.Win32Error}");
                }

                try
                {
                    _client = await IpcClient.ConnectAsync(launcher.CreateClientOptions(launch.Session!), ct).ConfigureAwait(false);
                }
                catch (IpcException ex)
                {
                    return new ElevatedBatchResult(ElevatedBatchStatus.Unavailable, null, $"ipc:{ex.Failure}");
                }
            }

            try
            {
                IpcResponse response = await _client.SendAsync(command, element, onProgress, ct).ConfigureAwait(false);
                return new ElevatedBatchResult(ElevatedBatchStatus.Completed, response);
            }
            catch (IpcException ex)
            {
                // 연결이 깨졌으면 다음 요청에서 새로 시작한다.
                _client.Dispose();
                _client = null;
                return new ElevatedBatchResult(ElevatedBatchStatus.Unavailable, null, $"ipc:{ex.Failure}");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _client?.Dispose();
        _gate.Dispose();
    }
}
