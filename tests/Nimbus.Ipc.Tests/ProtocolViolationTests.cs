using System.Buffers.Binary;
using Nimbus.Core.Contracts;
using Xunit;

namespace Nimbus.Ipc.Tests;

public class ProtocolViolationTests
{
    [Fact]
    public async Task DuplicateSeq_IsRejected()
    {
        using var harness = new Harness();
        using RawClient raw = await RawClient.ConnectAsync(harness);

        await raw.SendRequestAsync(1, IpcCommand.CleanWer);
        Assert.True((await raw.ReadResponseAsync()).Ok);

        await raw.SendRequestAsync(1, IpcCommand.CleanWer);
        IpcResponse rejected = await raw.ReadResponseAsync();

        Assert.False(rejected.Ok);
        Assert.Equal(IpcErrorCode.SequenceViolation, rejected.ErrorCode);
        Assert.Equal(IpcFailure.ProtocolViolation, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task RegressingSeq_IsRejected()
    {
        using var harness = new Harness();
        using RawClient raw = await RawClient.ConnectAsync(harness);

        await raw.SendRequestAsync(1, IpcCommand.CleanWer);
        await raw.ReadResponseAsync();
        await raw.SendRequestAsync(2, IpcCommand.CleanWer);
        await raw.ReadResponseAsync();

        await raw.SendRequestAsync(1, IpcCommand.CleanWer);
        IpcResponse rejected = await raw.ReadResponseAsync();

        Assert.Equal(IpcErrorCode.SequenceViolation, rejected.ErrorCode);
    }

    [Fact]
    public async Task SkippedSeq_IsRejected()
    {
        using var harness = new Harness();
        using RawClient raw = await RawClient.ConnectAsync(harness);

        await raw.SendRequestAsync(2, IpcCommand.CleanWer);

        Assert.Equal(IpcErrorCode.SequenceViolation, (await raw.ReadResponseAsync()).ErrorCode);
    }

    [Fact]
    public async Task CommandOutsideAllowedList_IsRejected()
    {
        using var harness = new Harness(o => o with { AllowedCommands = [IpcCommand.QueryElevatedInfo] });
        using RawClient raw = await RawClient.ConnectAsync(harness);

        await raw.SendRequestAsync(1, IpcCommand.CleanWer);

        Assert.Equal(IpcErrorCode.UnknownCommand, (await raw.ReadResponseAsync()).ErrorCode);
        Assert.Equal(IpcFailure.ProtocolViolation, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task CommandNotInEnum_IsRejectedAsUnknownCommand()
    {
        using var harness = new Harness();
        using RawClient raw = await RawClient.ConnectAsync(harness);

        await raw.SendRawJsonAsync($$"""{"seq":1,"sessionToken":"{{harness.Token}}","command":"FormatDisk"}""");

        Assert.Equal(IpcErrorCode.UnknownCommand, (await raw.ReadResponseAsync()).ErrorCode);
    }

    [Fact]
    public async Task UnknownField_IsRejectedAsInvalidRequest()
    {
        using var harness = new Harness();
        using RawClient raw = await RawClient.ConnectAsync(harness);

        await raw.SendRawJsonAsync($$"""{"seq":1,"sessionToken":"{{harness.Token}}","command":"CleanWer","path":"C:\\Windows"}""");

        Assert.Equal(IpcErrorCode.InvalidRequest, (await raw.ReadResponseAsync()).ErrorCode);
    }

    [Fact]
    public async Task OversizedFrame_IsRejected_BeforeBodyIsRead()
    {
        using var harness = new Harness();
        using RawClient raw = await RawClient.ConnectAsync(harness);

        // 본문은 보내지 않고 헤더만 보낸다. 서버는 길이만 보고 거부해야 한다.
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, IpcLimits.MaxMessageBytes + 2);
        await raw.Stream.WriteAsync(header, TestContext.Current.CancellationToken);
        await raw.Stream.FlushAsync(TestContext.Current.CancellationToken);

        Assert.Equal(IpcErrorCode.MessageTooLarge, (await raw.ReadResponseAsync()).ErrorCode);
        Assert.Equal(IpcFailure.ProtocolViolation, (await harness.ResultAsync()).Failure);
    }

    [Fact]
    public async Task FrameChannel_RefusesToWriteOversizedBody()
    {
        using var stream = new MemoryStream();
        using var channel = new FrameChannel(stream);

        IpcException ex = await Assert.ThrowsAsync<IpcException>(() =>
            channel.WriteAsync(IpcMessageKind.Request, new byte[IpcLimits.MaxMessageBytes + 1], TestContext.Current.CancellationToken));

        Assert.Equal(IpcErrorCode.MessageTooLarge, ex.ErrorCode);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public async Task FrameChannel_RoundTripsMaxSizedBody()
    {
        using var stream = new MemoryStream();
        using var channel = new FrameChannel(stream);
        CancellationToken ct = TestContext.Current.CancellationToken;

        await channel.WriteAsync(IpcMessageKind.Request, new byte[IpcLimits.MaxMessageBytes], ct);
        stream.Position = 0;
        IpcFrame? frame = await channel.ReadAsync(TimeSpan.FromSeconds(5), ct);

        Assert.Equal(IpcMessageKind.Request, frame!.Value.Kind);
        Assert.Equal(IpcLimits.MaxMessageBytes, frame.Value.Body.Length);
    }

    [Fact]
    public async Task FrameChannel_TruncatedBody_IsRejected()
    {
        byte[] data = [10, 0, 0, 0, (byte)IpcMessageKind.Request, 1, 2];
        using var channel = new FrameChannel(new MemoryStream(data));

        IpcException ex = await Assert.ThrowsAsync<IpcException>(() =>
            channel.ReadAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));

        Assert.Equal(IpcErrorCode.InvalidRequest, ex.ErrorCode);
    }
}
