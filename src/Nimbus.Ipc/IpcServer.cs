using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;
using Nimbus.Core.Trust;

namespace Nimbus.Ipc;

/// <summary>요청 처리기. 응답의 Seq는 서버가 요청 값으로 덮어쓴다.</summary>
public delegate Task<IpcResponse> IpcRequestHandler(IpcRequest request, Func<IpcProgress, Task> reportProgress, CancellationToken ct);

public sealed record IpcServerOptions
{
    /// <summary>파이프 이름(<c>\\.\pipe\</c> 제외). <see cref="PipeSecurityFactory.NewPipeName"/> 참고.</summary>
    public required string PipeName { get; init; }

    public required PeerExpectation ExpectedClient { get; init; }

    /// <summary>명령줄로 받은 <see cref="SessionToken.Hash"/> 값.</summary>
    public required string TokenHash { get; init; }

    public required IpcRequestHandler Handler { get; init; }
    public required IBinaryTrustVerifier Verifier { get; init; }
    public required IProcessInspector Inspector { get; init; }

    /// <summary>허용 명령. null이면 <see cref="IpcCommand"/> 전체.</summary>
    public IReadOnlyCollection<IpcCommand>? AllowedCommands { get; init; }

    /// <summary>파이프 DACL에 넣을 사용자. null이면 현재 사용자.</summary>
    public SecurityIdentifier? PipeUser { get; init; }

    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>연결 후 Hello까지의 제한(ADR-001 3.2절 5초).</summary>
    public TimeSpan AuthTimeout { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>요청 사이 유휴 제한(architecture.md 3.1절 60초).</summary>
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>실패 사유 기록(%ProgramData%\Nimbus\logs 연결은 호출자 몫).</summary>
    public Action<string>? Log { get; init; }
}

/// <param name="Failure">정상 종료(클라이언트가 연결을 닫음)면 <see cref="IpcFailure.None"/>.</param>
public sealed record IpcServerResult(IpcFailure Failure, string? Detail);

/// <summary>
/// 상승 작업자 쪽 파이프 서버. 연결 한 번(일회용 토큰)만 처리하고 끝난다.
/// 생성 즉시 파이프가 열리므로(첫 인스턴스 전용·최대 1) 클라이언트는 <see cref="RunAsync"/> 전에도 연결할 수 있다.
/// 원격 클라이언트는 .NET이 PIPE_REJECT_REMOTE_CLIENTS로 거부한다.
/// </summary>
public sealed class IpcServer : IDisposable
{
    private static readonly HashSet<string> CommandNames = [.. Enum.GetNames<IpcCommand>()];

    private readonly IpcServerOptions _options;
    private readonly NamedPipeServerStream _pipe;
    private readonly HashSet<IpcCommand> _allowed;

    public IpcServer(IpcServerOptions options)
    {
        _options = options;
        _allowed = [.. options.AllowedCommands ?? Enum.GetValues<IpcCommand>()];
        _pipe = NamedPipeServerStreamAcl.Create(
            options.PipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance,
            inBufferSize: 0,
            outBufferSize: 0,
            PipeSecurityFactory.Create(options.PipeUser ?? PipeSecurityFactory.CurrentUser()));
    }

    /// <summary>파이프의 현재 DACL(테스트·진단용).</summary>
    public PipeSecurity GetAccessControl() => _pipe.GetAccessControl();

    public async Task<IpcServerResult> RunAsync(CancellationToken ct)
    {
        FrameChannel? channel = null;
        try
        {
            await WaitForClientAsync(ct).ConfigureAwait(false);
            int clientPid = PipeNative.GetClientProcessId(_pipe.SafePipeHandle);
            PeerVerifier.Verify(clientPid, _options.ExpectedClient, _options.Inspector, _options.Verifier);

            channel = new FrameChannel(_pipe);
            string token = await HandshakeAsync(channel, ct).ConfigureAwait(false);
            await ServeAsync(channel, token, ct).ConfigureAwait(false);
            return new IpcServerResult(IpcFailure.None, null);
        }
        catch (IpcException ex)
        {
            _options.Log?.Invoke($"IPC 서버 종료: {ex.Failure} - {ex.Message}");
            if (channel is not null && ex.ErrorCode is { } code)
                await TrySendErrorAsync(channel, 0, code, ex.Message).ConfigureAwait(false);
            return new IpcServerResult(ex.Failure, ex.Message);
        }
        finally
        {
            channel?.Dispose();
            _pipe.Dispose();
        }
    }

    private async Task WaitForClientAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_options.ConnectTimeout);
        try
        {
            await _pipe.WaitForConnectionAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new IpcException(IpcFailure.Timeout, "클라이언트 연결 대기 시간이 초과되었습니다.");
        }
    }

    private async Task<string> HandshakeAsync(FrameChannel channel, CancellationToken ct)
    {
        IpcFrame frame = await channel.ReadAsync(_options.AuthTimeout, ct).ConfigureAwait(false)
            ?? throw new IpcException(IpcFailure.Disconnected, "Hello 전에 연결이 닫혔습니다.");
        if (frame.Kind != IpcMessageKind.Hello)
            throw new IpcException(IpcFailure.ProtocolViolation, "첫 메시지가 Hello가 아닙니다.", IpcErrorCode.Unauthorized);

        IpcHello hello;
        try
        {
            hello = JsonSerializer.Deserialize(frame.Body, NimbusJsonContext.Default.IpcHello)
                ?? throw new JsonException("null");
        }
        catch (JsonException)
        {
            throw new IpcException(IpcFailure.ProtocolViolation, "Hello 형식이 잘못되었습니다.", IpcErrorCode.InvalidRequest);
        }

        if (hello.ProtocolVersion != IpcLimits.ProtocolVersion)
            throw new IpcException(IpcFailure.ProtocolMismatch, $"프로토콜 버전 {hello.ProtocolVersion}은(는) 지원하지 않습니다.", IpcErrorCode.ProtocolMismatch);
        if (!SessionToken.MatchesHash(hello.Token, _options.TokenHash))
            throw new IpcException(IpcFailure.TokenMismatch, "세션 토큰이 일치하지 않습니다.", IpcErrorCode.Unauthorized);

        var ack = new IpcHelloAck
        {
            ProtocolVersion = IpcLimits.ProtocolVersion,
            ServerNonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)),
            AllowedCommands = [.. _allowed],
        };
        await channel.WriteAsync(IpcMessageKind.HelloAck, JsonSerializer.SerializeToUtf8Bytes(ack, NimbusJsonContext.Default.IpcHelloAck), ct)
            .ConfigureAwait(false);
        return hello.Token;
    }

    private async Task ServeAsync(FrameChannel channel, string token, CancellationToken ct)
    {
        long lastSeq = 0;
        while (true)
        {
            IpcFrame? frame = await channel.ReadAsync(_options.IdleTimeout, ct).ConfigureAwait(false);
            if (frame is null)
                return;

            if (frame.Value.Kind != IpcMessageKind.Request)
                throw new IpcException(IpcFailure.ProtocolViolation, "요청이 아닌 메시지를 받았습니다.", IpcErrorCode.InvalidRequest);

            IpcRequest request = ParseRequest(frame.Value.Body);
            try
            {
                if (!SessionToken.FixedEquals(request.SessionToken, token))
                    throw new IpcException(IpcFailure.TokenMismatch, "요청의 세션 토큰이 일치하지 않습니다.", IpcErrorCode.Unauthorized);
                if (request.Seq != lastSeq + 1)
                    throw new IpcException(IpcFailure.ProtocolViolation, $"seq {request.Seq}은(는) 기대값 {lastSeq + 1}이(가) 아닙니다.", IpcErrorCode.SequenceViolation);
                if (!_allowed.Contains(request.Command))
                    throw new IpcException(IpcFailure.ProtocolViolation, $"허용되지 않은 명령: {request.Command}", IpcErrorCode.UnknownCommand);
            }
            catch (IpcException ex)
            {
                await TrySendErrorAsync(channel, request.Seq, ex.ErrorCode!.Value, ex.Message).ConfigureAwait(false);
                throw new IpcException(ex.Failure, ex.Message);
            }

            lastSeq = request.Seq;
            IpcResponse response;
            try
            {
                response = await _options.Handler(
                    request,
                    progress => channel.WriteAsync(
                        IpcMessageKind.Progress,
                        JsonSerializer.SerializeToUtf8Bytes(progress with { Seq = request.Seq }, NimbusJsonContext.Default.IpcProgress),
                        ct),
                    ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not IpcException)
            {
                _options.Log?.Invoke($"요청 처리 중 예외({request.Command}): {ex.GetType().Name}");
                response = new IpcResponse { Seq = request.Seq, Ok = false, ErrorCode = IpcErrorCode.Internal, ErrorMessage = "내부 오류" };
            }

            await channel.WriteAsync(
                IpcMessageKind.Response,
                JsonSerializer.SerializeToUtf8Bytes(response with { Seq = request.Seq }, NimbusJsonContext.Default.IpcResponse),
                ct).ConfigureAwait(false);
        }
    }

    /// <summary>알 수 없는 필드·누락 등은 InvalidRequest, 열거형에 없는 명령 이름은 UnknownCommand로 구분한다.</summary>
    private static IpcRequest ParseRequest(byte[] body)
    {
        try
        {
            return JsonSerializer.Deserialize(body, NimbusJsonContext.Default.IpcRequest) ?? throw new JsonException("null");
        }
        catch (JsonException)
        {
            throw new IpcException(
                IpcFailure.ProtocolViolation,
                "요청 형식이 잘못되었습니다.",
                HasUnknownCommand(body) ? IpcErrorCode.UnknownCommand : IpcErrorCode.InvalidRequest);
        }
    }

    private static bool HasUnknownCommand(byte[] body)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("command", out JsonElement command)
                && command.ValueKind == JsonValueKind.String
                && !CommandNames.Contains(command.GetString()!);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static async Task TrySendErrorAsync(FrameChannel channel, long seq, IpcErrorCode code, string message)
    {
        try
        {
            var response = new IpcResponse { Seq = seq, Ok = false, ErrorCode = code, ErrorMessage = message };
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await channel.WriteAsync(IpcMessageKind.Response, JsonSerializer.SerializeToUtf8Bytes(response, NimbusJsonContext.Default.IpcResponse), cts.Token)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IpcException or OperationCanceledException or ObjectDisposedException)
        {
            // 상대가 이미 끊었으면 알릴 방법이 없다.
        }
    }

    public void Dispose() => _pipe.Dispose();
}
