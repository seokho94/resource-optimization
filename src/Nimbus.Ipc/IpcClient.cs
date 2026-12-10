using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;
using Nimbus.Core.Trust;

namespace Nimbus.Ipc;

public sealed record IpcClientOptions
{
    /// <summary>파이프 이름(<c>\\.\pipe\</c> 제외).</summary>
    public required string PipeName { get; init; }

    public required PeerExpectation ExpectedServer { get; init; }

    /// <summary>토큰 원문. 서버 검증이 끝난 뒤에만 전송한다.</summary>
    public required string Token { get; init; }

    public required IBinaryTrustVerifier Verifier { get; init; }
    public required IProcessInspector Inspector { get; init; }
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan AuthTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>응답·진행 알림 사이 최대 대기. 진행 알림이 오면 다시 센다.</summary>
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromMinutes(5);
}

/// <summary>UI 쪽 파이프 클라이언트. 연결 시 서버를 검증하고, 요청은 한 번에 하나씩 보낸다.</summary>
public sealed class IpcClient : IDisposable
{
    private readonly IpcClientOptions _options;
    private readonly NamedPipeClientStream _pipe;
    private readonly FrameChannel _channel;
    private readonly SemaphoreSlim _requestLock = new(1, 1);
    private long _seq;

    private IpcClient(IpcClientOptions options, NamedPipeClientStream pipe)
    {
        _options = options;
        _pipe = pipe;
        _channel = new FrameChannel(pipe);
    }

    public IReadOnlyList<IpcCommand> AllowedCommands { get; private set; } = [];

    /// <summary>연결 → 서버 PID·이미지 검증 → Hello(토큰). 어느 단계든 실패하면 <see cref="IpcException"/>.</summary>
    public static async Task<IpcClient> ConnectAsync(IpcClientOptions options, CancellationToken ct)
    {
        var pipe = new NamedPipeClientStream(".", options.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        var client = new IpcClient(options, pipe);
        try
        {
            using (var cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(options.ConnectTimeout);
                try
                {
                    await pipe.ConnectAsync(cts.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    throw new IpcException(IpcFailure.Timeout, "서버 연결 시간이 초과되었습니다.");
                }
            }

            int serverPid = PipeNative.GetServerProcessId(pipe.SafePipeHandle);
            PeerVerifier.Verify(serverPid, options.ExpectedServer, options.Inspector, options.Verifier);
            await client.HandshakeAsync(ct).ConfigureAwait(false);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private async Task HandshakeAsync(CancellationToken ct)
    {
        var hello = new IpcHello { ProtocolVersion = IpcLimits.ProtocolVersion, Token = _options.Token };
        await _channel.WriteAsync(IpcMessageKind.Hello, JsonSerializer.SerializeToUtf8Bytes(hello, NimbusJsonContext.Default.IpcHello), ct)
            .ConfigureAwait(false);

        IpcFrame frame = await _channel.ReadAsync(_options.AuthTimeout, ct).ConfigureAwait(false)
            ?? throw new IpcException(IpcFailure.Disconnected, "서버가 인증 중 연결을 닫았습니다.");
        if (frame.Kind == IpcMessageKind.Response)
            throw ErrorFrom(Deserialize(frame.Body, NimbusJsonContext.Default.IpcResponse));
        if (frame.Kind != IpcMessageKind.HelloAck)
            throw new IpcException(IpcFailure.ProtocolViolation, "HelloAck가 아닌 메시지를 받았습니다.");

        IpcHelloAck ack = Deserialize(frame.Body, NimbusJsonContext.Default.IpcHelloAck);
        if (ack.ProtocolVersion != IpcLimits.ProtocolVersion)
            throw new IpcException(IpcFailure.ProtocolMismatch, "서버 프로토콜 버전이 다릅니다.");
        AllowedCommands = ack.AllowedCommands;
    }

    /// <summary>명령을 보내고 최종 응답을 기다린다. 진행 알림은 <paramref name="onProgress"/>로 전달한다.</summary>
    public async Task<IpcResponse> SendAsync(IpcCommand command, JsonElement? payload, Action<IpcProgress>? onProgress, CancellationToken ct)
    {
        await _requestLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            long seq = ++_seq;
            var request = new IpcRequest { Seq = seq, SessionToken = _options.Token, Command = command, Payload = payload };
            await _channel.WriteAsync(IpcMessageKind.Request, JsonSerializer.SerializeToUtf8Bytes(request, NimbusJsonContext.Default.IpcRequest), ct)
                .ConfigureAwait(false);

            while (true)
            {
                IpcFrame frame = await _channel.ReadAsync(_options.RequestTimeout, ct).ConfigureAwait(false)
                    ?? throw new IpcException(IpcFailure.Disconnected, "응답 전에 서버가 연결을 닫았습니다.");

                switch (frame.Kind)
                {
                    case IpcMessageKind.Progress:
                        IpcProgress progress = Deserialize(frame.Body, NimbusJsonContext.Default.IpcProgress);
                        if (progress.Seq != seq)
                            throw new IpcException(IpcFailure.ProtocolViolation, "진행 알림 seq가 요청과 다릅니다.");
                        onProgress?.Invoke(progress);
                        break;
                    case IpcMessageKind.Response:
                        IpcResponse response = Deserialize(frame.Body, NimbusJsonContext.Default.IpcResponse);
                        if (response.Seq != seq && response.Seq != 0)
                            throw new IpcException(IpcFailure.ProtocolViolation, "응답 seq가 요청과 다릅니다.");
                        return response;
                    default:
                        throw new IpcException(IpcFailure.ProtocolViolation, "예상하지 못한 메시지 종류입니다.");
                }
            }
        }
        finally
        {
            _requestLock.Release();
        }
    }

    private static T Deserialize<T>(byte[] body, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
    {
        try
        {
            return JsonSerializer.Deserialize(body, info) ?? throw new JsonException("null");
        }
        catch (JsonException)
        {
            throw new IpcException(IpcFailure.ProtocolViolation, "서버 메시지 형식이 잘못되었습니다.");
        }
    }

    private static IpcException ErrorFrom(IpcResponse response) =>
        new(response.ErrorCode == IpcErrorCode.ProtocolMismatch ? IpcFailure.ProtocolMismatch
            : response.ErrorCode == IpcErrorCode.Unauthorized ? IpcFailure.TokenMismatch
            : IpcFailure.ProtocolViolation,
            response.ErrorMessage ?? "서버가 연결을 거부했습니다.",
            response.ErrorCode);

    public void Dispose()
    {
        _channel.Dispose();
        _pipe.Dispose();
        _requestLock.Dispose();
    }
}
