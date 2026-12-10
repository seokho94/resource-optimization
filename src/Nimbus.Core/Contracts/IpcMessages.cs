using System.Text.Json;

namespace Nimbus.Core.Contracts;

/// <summary>IPC 한도 상수.</summary>
public static class IpcLimits
{
    /// <summary>현재 프로토콜 버전.</summary>
    public const int ProtocolVersion = 1;

    /// <summary>메시지 최대 크기(1 MiB). 초과하면 거부한다.</summary>
    public const int MaxMessageBytes = 1024 * 1024;
}

/// <summary>연결 직후 UI가 보내는 첫 메시지. 토큰 원문은 여기서만 전달된다.</summary>
public sealed record IpcHello
{
    public required int ProtocolVersion { get; init; }
    public required string Token { get; init; }
}

/// <summary>작업자의 Hello 응답. 서버 nonce와 허용 명령 목록을 알린다.</summary>
public sealed record IpcHelloAck
{
    public required int ProtocolVersion { get; init; }
    public required string ServerNonce { get; init; }
    public required IReadOnlyList<IpcCommand> AllowedCommands { get; init; }
}

/// <summary>명령 요청. <see cref="Seq"/>는 1부터 1씩 증가해야 한다.</summary>
public sealed record IpcRequest
{
    public required long Seq { get; init; }
    public required string SessionToken { get; init; }
    public required IpcCommand Command { get; init; }

    /// <summary>명령별 페이로드(예: <see cref="ApplyBatchPayload"/>). 없으면 null.</summary>
    public JsonElement? Payload { get; init; }
}

/// <summary>진행 상황 알림. 요청 하나에 여러 건이 올 수 있다.</summary>
public sealed record IpcProgress
{
    public required long Seq { get; init; }
    public required int Percent { get; init; }
    public string? Message { get; init; }
}

/// <summary>요청에 대한 최종 응답(요청당 1건).</summary>
public sealed record IpcResponse
{
    public required long Seq { get; init; }
    public required bool Ok { get; init; }

    /// <summary><see cref="Ok"/>가 false일 때만 설정한다.</summary>
    public IpcErrorCode? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public JsonElement? Payload { get; init; }
}

/// <summary>ApplyBatch·RollbackItems의 항목. targetId는 스캔에서 얻은 식별자이며 작업자가 재검증한다.</summary>
public sealed record BatchItem
{
    public required string ModuleId { get; init; }
    public required string Operation { get; init; }
    public required string TargetId { get; init; }
    public IReadOnlyDictionary<string, string>? Params { get; init; }
}

public sealed record ApplyBatchPayload
{
    public required string SessionId { get; init; }
    public required IReadOnlyList<BatchItem> Items { get; init; }
}

public sealed record RollbackItemsPayload
{
    public required string SessionId { get; init; }
    public required IReadOnlyList<string> ItemIds { get; init; }
}
