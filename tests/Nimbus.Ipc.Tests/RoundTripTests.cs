using System.Text.Json;
using Nimbus.Core.Contracts;
using Xunit;

namespace Nimbus.Ipc.Tests;

public class RoundTripTests
{
    [Fact]
    public async Task Requests_RoundTrip_WithProgress_AndMonotonicSeq()
    {
        var progressSeen = new List<IpcProgress>();
        using var harness = new Harness(o => o with
        {
            Handler = async (request, progress, ct) =>
            {
                await progress(new IpcProgress { Seq = 0, Percent = 50, Message = "half" });
                using JsonDocument doc = JsonDocument.Parse($$"""{"echoSeq":{{request.Seq}}}""");
                return new IpcResponse { Seq = 0, Ok = true, Payload = doc.RootElement.Clone() };
            },
        });

        using IpcClient client = await harness.ConnectAsync();
        Assert.Contains(IpcCommand.CleanWer, client.AllowedCommands);

        CancellationToken ct = TestContext.Current.CancellationToken;
        IpcResponse first = await client.SendAsync(IpcCommand.QueryElevatedInfo, null, progressSeen.Add, ct);
        IpcResponse second = await client.SendAsync(IpcCommand.CleanWer, null, progressSeen.Add, ct);

        Assert.True(first.Ok);
        Assert.Equal(1, first.Seq);
        Assert.Equal(2, second.Seq);
        Assert.Equal(2, second.Payload!.Value.GetProperty("echoSeq").GetInt64());
        Assert.Equal(new long[] { 1, 2 }, progressSeen.Select(p => p.Seq).ToArray());

        client.Dispose();
        Assert.Equal(IpcFailure.None, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task HandlerException_ReturnsInternalError_AndSessionContinues()
    {
        int calls = 0;
        using var harness = new Harness(o => o with
        {
            Handler = (request, progress, ct) =>
                ++calls == 1 ? throw new InvalidOperationException("boom") : Task.FromResult(new IpcResponse { Seq = 0, Ok = true }),
        });

        using IpcClient client = await harness.ConnectAsync();
        CancellationToken ct = TestContext.Current.CancellationToken;
        IpcResponse failed = await client.SendAsync(IpcCommand.CleanWer, null, null, ct);
        IpcResponse ok = await client.SendAsync(IpcCommand.CleanWer, null, null, ct);

        Assert.False(failed.Ok);
        Assert.Equal(IpcErrorCode.Internal, failed.ErrorCode);
        Assert.True(ok.Ok);
    }

    [Fact]
    public async Task IdleTimeout_EndsSession()
    {
        using var harness = new Harness(o => o with { IdleTimeout = TimeSpan.FromMilliseconds(300) });
        using IpcClient client = await harness.ConnectAsync();

        Assert.Equal(IpcFailure.Timeout, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task NoHello_AuthTimeout_EndsSession()
    {
        using var harness = new Harness(o => o with { AuthTimeout = TimeSpan.FromMilliseconds(300) });
        using RawClient raw = await RawClient.ConnectAsync(harness, hello: false);

        Assert.Equal(IpcFailure.Timeout, (await harness.ResultAsync()).Failure);
    }
}
