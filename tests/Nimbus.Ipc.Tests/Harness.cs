using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;
using Nimbus.Core.Trust;
using Xunit;

namespace Nimbus.Ipc.Tests;

/// <summary>테스트용 신뢰 검증기. 항상 같은 판정을 돌려준다.</summary>
internal sealed class FakeVerifier(bool trusted = true) : IBinaryTrustVerifier
{
    public TrustResult VerifyFile(string fullPath, TrustPurpose purpose) => Result();

    public TrustResult VerifyProcess(int processId, TrustPurpose purpose) => Result();

    private TrustResult Result() =>
        new(trusted, trusted ? TrustFailure.None : TrustFailure.NotInAllowlist, @"C:\fake\app.exe", null, null);
}

internal sealed class FakeInspector(int sessionId = 1, bool elevated = false) : IProcessInspector
{
    public ProcessInfo? Query(int processId) => new(processId, @"C:\fake\app.exe", sessionId, elevated, DateTime.UtcNow);

    public ProcessInfo QueryCurrent() => Query(Environment.ProcessId)!;
}

/// <summary>같은 프로세스 안에서 서버를 띄우는 테스트 장치. 상대 PID는 모두 현재 프로세스다.</summary>
internal sealed class Harness : IDisposable
{
    public string PipeName { get; } = PipeSecurityFactory.NewPipeName();
    public string Token { get; } = SessionToken.Generate();
    public IpcServer Server { get; }
    public Task<IpcServerResult> Run { get; }
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(30));

    public Harness(Func<IpcServerOptions, IpcServerOptions>? tweak = null)
    {
        var options = new IpcServerOptions
        {
            PipeName = PipeName,
            ExpectedClient = GoodPeer(TrustPurpose.UiClient),
            TokenHash = SessionToken.Hash(Token),
            Handler = EchoHandler,
            Verifier = new FakeVerifier(),
            Inspector = new FakeInspector(),
            AuthTimeout = TimeSpan.FromSeconds(5),
            IdleTimeout = TimeSpan.FromSeconds(10),
        };
        Server = new IpcServer(tweak is null ? options : tweak(options));
        Run = Server.RunAsync(_cts.Token);
    }

    public static PeerExpectation GoodPeer(TrustPurpose purpose) =>
        new() { ProcessId = Environment.ProcessId, SessionId = 1, Purpose = purpose };

    public static Task<IpcResponse> EchoHandler(IpcRequest request, Func<IpcProgress, Task> progress, CancellationToken ct) =>
        Task.FromResult(new IpcResponse { Seq = request.Seq, Ok = true });

    public IpcClientOptions ClientOptions(Func<IpcClientOptions, IpcClientOptions>? tweak = null)
    {
        var options = new IpcClientOptions
        {
            PipeName = PipeName,
            ExpectedServer = GoodPeer(TrustPurpose.ElevatedWorker),
            Token = Token,
            Verifier = new FakeVerifier(),
            Inspector = new FakeInspector(),
            ConnectTimeout = TimeSpan.FromSeconds(5),
            AuthTimeout = TimeSpan.FromSeconds(5),
            RequestTimeout = TimeSpan.FromSeconds(10),
        };
        return tweak is null ? options : tweak(options);
    }

    public Task<IpcClient> ConnectAsync(Func<IpcClientOptions, IpcClientOptions>? tweak = null) =>
        IpcClient.ConnectAsync(ClientOptions(tweak), TestContext.Current.CancellationToken);

    public async Task<IpcServerResult> ResultAsync() => await Run.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

    public void Dispose()
    {
        _cts.Cancel();
        Server.Dispose();
        _cts.Dispose();
    }
}

/// <summary>프로토콜 위반을 직접 만들기 위한 저수준 클라이언트. 인증은 정상으로 끝낸다.</summary>
internal sealed class RawClient : IDisposable
{
    private readonly NamedPipeClientStream _pipe;
    public FrameChannel Channel { get; }
    public Stream Stream => _pipe;
    public string Token { get; }

    private RawClient(NamedPipeClientStream pipe, string token)
    {
        _pipe = pipe;
        Channel = new FrameChannel(pipe);
        Token = token;
    }

    public static async Task<RawClient> ConnectAsync(Harness harness, bool hello = true)
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        var pipe = new NamedPipeClientStream(".", harness.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(5000, ct);
        var client = new RawClient(pipe, harness.Token);
        if (hello)
        {
            var msg = new IpcHello { ProtocolVersion = IpcLimits.ProtocolVersion, Token = harness.Token };
            await client.Channel.WriteAsync(IpcMessageKind.Hello, JsonSerializer.SerializeToUtf8Bytes(msg, NimbusJsonContext.Default.IpcHello), ct);
            IpcFrame? ack = await client.Channel.ReadAsync(TimeSpan.FromSeconds(5), ct);
            Assert.Equal(IpcMessageKind.HelloAck, ack!.Value.Kind);
        }

        return client;
    }

    public Task SendRequestAsync(long seq, IpcCommand command, string? token = null)
    {
        var request = new IpcRequest { Seq = seq, SessionToken = token ?? Token, Command = command };
        return Channel.WriteAsync(
            IpcMessageKind.Request,
            JsonSerializer.SerializeToUtf8Bytes(request, NimbusJsonContext.Default.IpcRequest),
            TestContext.Current.CancellationToken);
    }

    public Task SendRawJsonAsync(string json) =>
        Channel.WriteAsync(IpcMessageKind.Request, Encoding.UTF8.GetBytes(json), TestContext.Current.CancellationToken);

    public async Task<IpcResponse> ReadResponseAsync()
    {
        IpcFrame? frame = await Channel.ReadAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(IpcMessageKind.Response, frame!.Value.Kind);
        return JsonSerializer.Deserialize(frame.Value.Body, NimbusJsonContext.Default.IpcResponse)!;
    }

    public void Dispose()
    {
        Channel.Dispose();
        _pipe.Dispose();
    }
}
