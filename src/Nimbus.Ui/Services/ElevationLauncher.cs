using System.Security.Principal;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Trust;
using Nimbus.Ipc;

namespace Nimbus.Ui.Services;

public enum ElevationOutcome
{
    /// <summary>작업자를 시작했다. <see cref="ElevationLaunchResult.Session"/>으로 파이프에 연결한다.</summary>
    Started,

    /// <summary>사용자가 UAC 동의를 취소했다. 시스템 범위 항목을 권한 없음으로 건너뛰고 계속한다(C6).</summary>
    UserCancelled,

    /// <summary>작업자 파일 신뢰 검증에 실패해 실행하지 않았다.</summary>
    TrustFailed,

    /// <summary>그 밖의 시작 실패.</summary>
    StartFailed,
}

/// <summary>시작한 작업자와 연결에 필요한 값. 토큰 원문은 파이프로만 보낸다.</summary>
public sealed record ElevatedSession(string PipeName, string Token, int WorkerProcessId, DateTime? WorkerCreationTimeUtc);

public sealed record ElevationLaunchResult(
    ElevationOutcome Outcome,
    ElevatedSession? Session,
    TrustFailure TrustFailure,
    int Win32Error)
{
    public bool Started => Outcome == ElevationOutcome.Started;
}

/// <summary>
/// 상승 작업자 실행기(architecture.md 3.1·3.2). 실행 전 <see cref="IBinaryTrustVerifier"/>로 작업자 파일을 검증하고,
/// 통과한 경우에만 runas로 실행한다. 검증한 파일은 실행 요청이 끝날 때까지 열어 둔 핸들로 고정한다(TOCTOU 방지).
/// </summary>
public sealed class ElevationLauncher(
    IBinaryTrustVerifier verifier,
    IElevatedProcessStarter starter,
    IProcessInspector inspector,
    string workerPath)
{
    public string WorkerPath { get; } = workerPath;

    public ElevationLaunchResult Launch()
    {
        TrustResult trust = verifier.VerifyFile(WorkerPath, TrustPurpose.ElevatedWorker);
        using (trust.PinnedHandle)
        {
            if (!trust.IsTrusted)
                return new ElevationLaunchResult(ElevationOutcome.TrustFailed, null, trust.Failure, 0);

            ProcessInfo self = inspector.QueryCurrent();
            if (self.CreationTimeUtc is not { } uiStart)
                return new ElevationLaunchResult(ElevationOutcome.StartFailed, null, TrustFailure.None, 0);

            string token = SessionToken.Generate();
            var args = new ElevatedLaunchArguments
            {
                PipeName = PipeSecurityFactory.NewPipeName(),
                UiProcessId = self.ProcessId,
                UiStartFileTime = uiStart.ToFileTimeUtc(),
                UiSid = CurrentUserSid(),
                TokenHash = SessionToken.Hash(token),
            };

            // 검증한 최종 경로를 그대로 실행한다. 핸들이 FILE_SHARE_READ로 열려 있어 그 사이 쓰기·교체는 막힌다.
            ElevatedStartResult started = starter.Start(trust.ImagePath ?? WorkerPath, args.ToCommandLine());
            switch (started.Status)
            {
                case ElevatedStartStatus.Cancelled:
                    return new ElevationLaunchResult(ElevationOutcome.UserCancelled, null, TrustFailure.None, started.Win32Error);
                case ElevatedStartStatus.Failed:
                    return new ElevationLaunchResult(ElevationOutcome.StartFailed, null, TrustFailure.None, started.Win32Error);
            }

            // 다른 사용자 계정으로 상승하면 UI가 조회하지 못할 수 있으므로 생성 시각은 있을 때만 쓴다.
            DateTime? workerCreated = inspector.Query(started.ProcessId)?.CreationTimeUtc;
            return new ElevationLaunchResult(
                ElevationOutcome.Started,
                new ElevatedSession(args.PipeName, token, started.ProcessId, workerCreated),
                TrustFailure.None,
                0);
        }
    }

    /// <summary>시작한 작업자에 연결하기 위한 IPC 클라이언트 옵션. 서버 PID는 ShellExecuteEx가 돌려준 값과 일치해야 한다.</summary>
    public IpcClientOptions CreateClientOptions(ElevatedSession session) => new()
    {
        PipeName = session.PipeName,
        Token = session.Token,
        Verifier = verifier,
        Inspector = inspector,
        ExpectedServer = new PeerExpectation
        {
            ProcessId = session.WorkerProcessId,
            CreationTimeUtc = session.WorkerCreationTimeUtc,
            IsElevated = true,
            Purpose = TrustPurpose.ElevatedWorker,
        },
    };

    private static string CurrentUserSid()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return identity.User?.Value ?? throw new InvalidOperationException("현재 사용자 SID를 얻지 못했습니다.");
    }
}
