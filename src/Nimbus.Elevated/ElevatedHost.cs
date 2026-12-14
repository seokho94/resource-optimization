using Nimbus.Engine.Safety;
using System.Diagnostics;
using System.Security.Principal;
using Nimbus.Core;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using IProcessInspector = Nimbus.Core.Platform.IProcessInspector;
using Nimbus.Core.Trust;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Nimbus.Ipc;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Trust;

namespace Nimbus.Elevated;

/// <summary>종료 코드. 0은 정상 종료(UI가 연결을 닫음).</summary>
public static class ExitCodes
{
    public const int Ok = 0;
    public const int BadArguments = 2;
    public const int ParentMismatch = 3;
    public const int ParentExited = 4;
    public const int IpcFailed = 5;
}

/// <summary>
/// 상승 작업자 본체. 파이프를 만들고 UI 한 개의 연결을 처리한 뒤 끝난다.
/// UI 프로세스가 끝나거나 연결 후 요청이 유휴 시간 동안 없으면 스스로 종료한다(architecture.md 3.1).
/// </summary>
public sealed class ElevatedHost(IBinaryTrustVerifier verifier, IProcessInspector inspector, ModuleRegistry registry, IBatchExecutor batchExecutor, IRollbackExecutor? rollbackExecutor = null,
    RestorePointPolicy? restorePoints = null, IRecoveryService? recovery = null, ITaskRegistrar? taskRegistrar = null)
{
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(60);
    public Action<string>? Log { get; init; }

    public async Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        if (!ElevatedLaunchArguments.TryParse(args, out ElevatedLaunchArguments? launch) || launch is null)
        {
            Log?.Invoke("인수가 올바르지 않습니다.");
            return ExitCodes.BadArguments;
        }

        // 부모 확인: PID와 생성 시각이 모두 맞아야 한다(PID 재사용 방지).
        ProcessInfo? ui = inspector.Query(launch.UiProcessId);
        if (ui?.CreationTimeUtc is not { } created || (created - launch.UiStartUtc).Duration() > TimeSpan.FromSeconds(2))
        {
            Log?.Invoke("UI 프로세스를 확인하지 못했습니다(PID·생성 시각 불일치).");
            return ExitCodes.ParentMismatch;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using Process parent = Process.GetProcessById(launch.UiProcessId);
        Task parentExit = WatchParentAsync(parent, cts);

        var dispatcher = new CommandDispatcher(registry, batchExecutor, inspector, rollbackExecutor, restorePoints, recovery, taskRegistrar,
            Nimbus.Definitions.SafetySwitchStore.CreateDefault(new Nimbus.Platform.Windows.Trust.WindowsAclChecker()));
        using var server = new IpcServer(new IpcServerOptions
        {
            PipeName = launch.PipeName,
            TokenHash = launch.TokenHash,
            PipeUser = new SecurityIdentifier(launch.UiSid),
            ExpectedClient = new PeerExpectation
            {
                ProcessId = launch.UiProcessId,
                CreationTimeUtc = launch.UiStartUtc,
                SessionId = inspector.QueryCurrent().SessionId,
                IsElevated = false,
                Purpose = TrustPurpose.UiClient,
            },
            Handler = dispatcher.DispatchAsync,
            Verifier = verifier,
            Inspector = inspector,
            IdleTimeout = IdleTimeout,
            ConnectTimeout = ConnectTimeout,
            Log = Log,
        });

        IpcServerResult result;
        try
        {
            result = await server.RunAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 부모 종료 또는 호출자 취소. 진행 중 항목은 SessionRunner가 저널 기준으로 정리한다.
            return parentExit.IsCompleted ? ExitCodes.ParentExited : ExitCodes.IpcFailed;
        }

        // 서버가 끝나면 감시를 멈춘다.
        await cts.CancelAsync().ConfigureAwait(false);
        return result.Failure == IpcFailure.None ? ExitCodes.Ok : ExitCodes.IpcFailed;
    }

    private async Task WatchParentAsync(Process parent, CancellationTokenSource cts)
    {
        try
        {
            await parent.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            Log?.Invoke("UI 프로세스가 종료되어 작업자도 종료합니다.");
            await cts.CancelAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 정상: 서버가 먼저 끝났다.
        }
    }

    /// <summary>호스트용 기본 신뢰 검증기. Release는 허용 목록, Debug는 빌드 출력 폴더 허용.</summary>
    public static IBinaryTrustVerifier CreateDefaultVerifier(IProcessInspector inspector)
    {
#if DEBUG
        return new DevelopmentTrustVerifier(processInspector: inspector);
#else
        return new HashAllowlistVerifier(processInspector: inspector);
#endif
    }
}
