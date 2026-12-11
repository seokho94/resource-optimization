using Nimbus.Core.Contracts;
using Nimbus.Core.Trust;
using Xunit;

namespace Nimbus.Ipc.Tests;

public class AuthenticationFailureTests
{
    [Fact]
    public async Task Server_RejectsClient_WhenPidMismatch()
    {
        using var harness = new Harness(o => o with
        {
            ExpectedClient = o.ExpectedClient with { ProcessId = Environment.ProcessId + 100_000 },
        });

        await Assert.ThrowsAsync<IpcException>(() => harness.ConnectAsync());
        Assert.Equal(IpcFailure.PidMismatch, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task Client_RejectsServer_WhenPidMismatch_AndSendsNoToken()
    {
        using var harness = new Harness(o => o with { AuthTimeout = TimeSpan.FromMilliseconds(500) });

        IpcException ex = await Assert.ThrowsAsync<IpcException>(() => harness.ConnectAsync(o => o with
        {
            ExpectedServer = o.ExpectedServer with { ProcessId = Environment.ProcessId + 100_000 },
        }));

        Assert.Equal(IpcFailure.PidMismatch, ex.Failure);
        // 서버는 Hello(토큰)를 한 번도 받지 못한다.
        Assert.NotEqual(IpcFailure.TokenMismatch, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task Server_RejectsClient_WhenSessionMismatch()
    {
        using var harness = new Harness(o => o with
        {
            ExpectedClient = o.ExpectedClient with { SessionId = 99 },
        });

        await Assert.ThrowsAsync<IpcException>(() => harness.ConnectAsync());
        Assert.Equal(IpcFailure.SessionMismatch, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task Server_RejectsClient_WhenElevationMismatch()
    {
        using var harness = new Harness(o => o with
        {
            ExpectedClient = o.ExpectedClient with { IsElevated = false },
            Inspector = new FakeInspector(elevated: true),
        });

        await Assert.ThrowsAsync<IpcException>(() => harness.ConnectAsync());
        Assert.Equal(IpcFailure.ElevationMismatch, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task Server_RejectsClient_WhenTrustVerificationFails()
    {
        using var harness = new Harness(o => o with { Verifier = new FakeVerifier(trusted: false) });

        await Assert.ThrowsAsync<IpcException>(() => harness.ConnectAsync());
        Assert.Equal(IpcFailure.TrustFailed, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task Client_RejectsServer_WhenTrustVerificationFails()
    {
        using var harness = new Harness(o => o with { AuthTimeout = TimeSpan.FromMilliseconds(500) });

        IpcException ex = await Assert.ThrowsAsync<IpcException>(() => harness.ConnectAsync(o => o with
        {
            Verifier = new FakeVerifier(trusted: false),
        }));

        Assert.Equal(IpcFailure.TrustFailed, ex.Failure);
    }

    [Fact]
    public async Task Server_RejectsHello_WhenTokenMismatch()
    {
        using var harness = new Harness();

        IpcException ex = await Assert.ThrowsAsync<IpcException>(() => harness.ConnectAsync(o => o with
        {
            Token = SessionToken.Generate(),
        }));

        Assert.Equal(IpcFailure.TokenMismatch, ex.Failure);
        Assert.Equal(IpcFailure.TokenMismatch, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task Server_RejectsRequest_WhenSessionTokenMismatch()
    {
        using var harness = new Harness();
        using RawClient raw = await RawClient.ConnectAsync(harness);

        await raw.SendRequestAsync(1, IpcCommand.CleanWer, token: SessionToken.Generate());

        IpcResponse response = await raw.ReadResponseAsync();
        Assert.Equal(IpcErrorCode.Unauthorized, response.ErrorCode);
        Assert.Equal(IpcFailure.TokenMismatch, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task Server_RejectsHello_WhenProtocolVersionDiffers()
    {
        using var harness = new Harness();

        IpcException ex = await Assert.ThrowsAsync<IpcException>(async () =>
        {
            using var raw = await RawClient.ConnectAsync(harness, hello: false);
            await raw.Channel.WriteAsync(
                IpcMessageKind.Hello,
                System.Text.Encoding.UTF8.GetBytes($$"""{"protocolVersion":99,"token":"{{harness.Token}}"}"""),
                TestContext.Current.CancellationToken);
            IpcFrame? frame = await raw.Channel.ReadAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            throw new IpcException(IpcFailure.None, frame!.Value.Kind.ToString());
        });

        Assert.Equal(nameof(IpcMessageKind.Response), ex.Message);
        Assert.Equal(IpcFailure.ProtocolMismatch, (await harness.ResultAsync()).Failure);
    }
}
