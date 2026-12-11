using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Trust;
using Nimbus.Ipc;
using Nimbus.Ui.Services;
using Xunit;

namespace Nimbus.Ui.Tests;

public sealed class ElevationLauncherTests
{
    private sealed class FakeVerifier(TrustFailure failure) : IBinaryTrustVerifier
    {
        public int Calls { get; private set; }

        public TrustResult VerifyFile(string fullPath, TrustPurpose purpose)
        {
            Calls++;
            Assert.Equal(TrustPurpose.ElevatedWorker, purpose);
            return failure == TrustFailure.None
                ? new TrustResult(true, TrustFailure.None, fullPath, "abc", null)
                : new TrustResult(false, failure, fullPath, null, null);
        }

        public TrustResult VerifyProcess(int processId, TrustPurpose purpose) => throw new NotSupportedException();
    }

    private sealed class FakeStarter(ElevatedStartResult result) : IElevatedProcessStarter
    {
        public List<(string Path, string Args)> Started { get; } = [];

        public ElevatedStartResult Start(string executablePath, string arguments)
        {
            Started.Add((executablePath, arguments));
            return result;
        }
    }

    private sealed class FakeInspector : IProcessInspector
    {
        public ProcessInfo? Query(int processId) =>
            new(processId, @"C:\x.exe", 1, processId == 4242, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

        public ProcessInfo QueryCurrent() => Query(Environment.ProcessId)!;
    }

    private static ElevationLauncher Create(FakeVerifier verifier, FakeStarter starter) =>
        new(verifier, starter, new FakeInspector(), @"C:\Program Files\Nimbus\Nimbus.Elevated.exe");

    [Theory]
    [InlineData(TrustFailure.NotInAllowlist)]
    [InlineData(TrustFailure.HashMismatch)]
    [InlineData(TrustFailure.PathNotAllowed)]
    [InlineData(TrustFailure.AclNotAdminOnly)]
    [InlineData(TrustFailure.FileNotFound)]
    public void Verification_failure_does_not_start_the_worker(TrustFailure failure)
    {
        var verifier = new FakeVerifier(failure);
        var starter = new FakeStarter(new ElevatedStartResult(ElevatedStartStatus.Started, 4242, 0));

        ElevationLaunchResult result = Create(verifier, starter).Launch();

        Assert.Equal(ElevationOutcome.TrustFailed, result.Outcome);
        Assert.Equal(failure, result.TrustFailure);
        Assert.Null(result.Session);
        Assert.Equal(1, verifier.Calls);
        Assert.Empty(starter.Started);
    }

    [Fact]
    public void Trusted_worker_is_started_with_hash_only_arguments()
    {
        var starter = new FakeStarter(new ElevatedStartResult(ElevatedStartStatus.Started, 4242, 0));

        ElevationLaunchResult result = Create(new FakeVerifier(TrustFailure.None), starter).Launch();

        Assert.True(result.Started);
        ElevatedSession session = Assert.IsType<ElevatedSession>(result.Session);
        Assert.Equal(4242, session.WorkerProcessId);
        var (path, args) = Assert.Single(starter.Started);
        Assert.Equal(@"C:\Program Files\Nimbus\Nimbus.Elevated.exe", path);
        Assert.DoesNotContain(session.Token, args);
        Assert.True(ElevatedLaunchArguments.TryParse(args.Split(' '), out ElevatedLaunchArguments? parsed));
        Assert.Equal(session.PipeName, parsed!.PipeName);
        Assert.Equal(Environment.ProcessId, parsed.UiProcessId);
        Assert.Equal(SessionToken.Hash(session.Token), parsed.TokenHash);
    }

    [Fact]
    public void Uac_cancel_is_reported_without_a_session()
    {
        var starter = new FakeStarter(new ElevatedStartResult(ElevatedStartStatus.Cancelled, 0, 1223));

        ElevationLaunchResult result = Create(new FakeVerifier(TrustFailure.None), starter).Launch();

        Assert.Equal(ElevationOutcome.UserCancelled, result.Outcome);
        Assert.Null(result.Session);
        Assert.Equal(1223, result.Win32Error);
    }

    [Fact]
    public void Start_failure_is_reported()
    {
        var starter = new FakeStarter(new ElevatedStartResult(ElevatedStartStatus.Failed, 0, 2));

        ElevationLaunchResult result = Create(new FakeVerifier(TrustFailure.None), starter).Launch();

        Assert.Equal(ElevationOutcome.StartFailed, result.Outcome);
    }

    [Fact]
    public void Client_options_expect_the_pid_returned_by_the_shell()
    {
        ElevationLauncher launcher = Create(new FakeVerifier(TrustFailure.None), new FakeStarter(new ElevatedStartResult(ElevatedStartStatus.Started, 4242, 0)));
        ElevatedSession session = launcher.Launch().Session!;

        IpcClientOptions options = launcher.CreateClientOptions(session);

        Assert.Equal(4242, options.ExpectedServer.ProcessId);
        Assert.True(options.ExpectedServer.IsElevated);
        Assert.Equal(TrustPurpose.ElevatedWorker, options.ExpectedServer.Purpose);
    }

    /// <summary>개발 모드 형식은 Debug 빌드에만 존재한다. Release 빌드(dotnet test -c Release)에서는 없어야 한다.</summary>
    [Fact]
    public void Development_mode_exists_only_in_debug_builds()
    {
        Type? type = typeof(Nimbus.Platform.Windows.Info.ShellExecuteElevatedStarter).Assembly
            .GetType("Nimbus.Platform.Windows.Trust.DevelopmentTrustVerifier");
#if DEBUG
        Assert.NotNull(type);
#else
        Assert.Null(type);
#endif
    }
}
