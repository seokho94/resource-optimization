using System.Text.Json;
using Nimbus.Core.Scheduling;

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

/// <summary>RunDefragOptimize 요청(F-23). 볼륨 문자("C:")만 받으며 명령줄 옵션은 작업자가 <c>/O /U</c>로 고정한다.</summary>
public sealed record RunDefragOptimizePayload
{
    public required string SessionId { get; init; }
    public required string Volume { get; init; }
}

/// <summary>SetScheduledDefragEnabled 요청(F-23). 켜기(true)만 허용하며 끄기(false)는 L1에서 거부된다.</summary>
public sealed record SetScheduledDefragPayload
{
    public required string SessionId { get; init; }
    public required bool Enabled { get; init; }
}

public sealed record RollbackItemsPayload
{
    public required string SessionId { get; init; }
    public required IReadOnlyList<string> ItemIds { get; init; }
}

/// <summary>CreateRestorePoint 요청(F-21). 설명 문자열은 작업자가 만들며 경로를 받지 않는다. 생략하면 시도형(Attempt)이다.</summary>
public sealed record CreateRestorePointPayload
{
    /// <summary>true면 필수형: 만들 수 없을 때 '없이 계속' 선택지가 없고 진행하지 않는다.</summary>
    public required bool Mandatory { get; init; }
}

/// <summary>CreateRestorePoint 결과. 열거형 이름을 문자열로 담는다(RestorePointOutcomeKind·SkipReason·Choice).</summary>
public sealed record RestorePointResultPayload
{
    public required string Kind { get; init; }
    public required string SkipReason { get; init; }
    public required IReadOnlyList<string> Choices { get; init; }
    public required long SequenceNumber { get; init; }
}

/// <summary>EndRestorePoint 요청. 작업자가 만든 순번만 받아들인다.</summary>
public sealed record EndRestorePointPayload
{
    public required long SequenceNumber { get; init; }
}

/// <summary>RollbackItems 결과. 외부에서 바뀐 항목은 롤백 대상에서 빠지고 여기에 표시된다(N12).</summary>
public sealed record RollbackResultPayload
{
    /// <summary>롤백 세션 ID. 롤백할 항목이 하나도 남지 않았으면 null.</summary>
    public string? RollbackSessionId { get; init; }
    public required IReadOnlyList<string> ExternallyChangedItemIds { get; init; }
}

/// <summary>중단 세션 하나의 복구 제안. 자동 롤백하지 않는다.</summary>
public sealed record RecoverySessionInfo
{
    public required string SessionId { get; init; }

    /// <summary>항목별 판정(InterruptedItemStatus 이름)과 제안(RecoverySuggestion 이름).</summary>
    public required IReadOnlyList<RecoveryItemInfo> Items { get; init; }
}

public sealed record RecoveryItemInfo
{
    public required string ItemId { get; init; }
    public required string Status { get; init; }
    public required string Suggestion { get; init; }
}

public sealed record ProcessRecoveryResultPayload
{
    public required IReadOnlyList<RecoverySessionInfo> Sessions { get; init; }
}

/// <summary>RegisterScheduledCleanup 페이로드(F-19). 일정과 사용 여부만 담는다. 작업 경로·실행 파일 경로는 작업자가 고정 값을 쓰므로 필드가 없다.</summary>
public sealed record RegisterScheduledCleanupPayload
{
    public required ScheduleSpec Schedule { get; init; }
    public required bool Enabled { get; init; }
}
