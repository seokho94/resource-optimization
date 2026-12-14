using System.Text.Json;
using System.Text.Json.Serialization;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;

namespace Nimbus.Core.Serialization;

/// <summary>
/// 모든 계약·이력 타입의 소스 생성 직렬화 컨텍스트(리플렉션 없음).
/// 알 수 없는 필드·열거형 이름·필수 필드 누락·null 위반은 모두 <see cref="JsonException"/>으로 거부된다.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(IpcHello))]
[JsonSerializable(typeof(IpcHelloAck))]
[JsonSerializable(typeof(IpcRequest))]
[JsonSerializable(typeof(IpcProgress))]
[JsonSerializable(typeof(IpcResponse))]
[JsonSerializable(typeof(ApplyBatchPayload))]
[JsonSerializable(typeof(RollbackItemsPayload))]
[JsonSerializable(typeof(RegisterScheduledCleanupPayload))]
[JsonSerializable(typeof(RunDefragOptimizePayload))]
[JsonSerializable(typeof(SetScheduledDefragPayload))]
[JsonSerializable(typeof(CreateRestorePointPayload))]
[JsonSerializable(typeof(RestorePointResultPayload))]
[JsonSerializable(typeof(EndRestorePointPayload))]
[JsonSerializable(typeof(RollbackResultPayload))]
[JsonSerializable(typeof(ProcessRecoveryResultPayload))]
[JsonSerializable(typeof(SessionRecord))]
[JsonSerializable(typeof(JournalRecord))]
[JsonSerializable(typeof(string))]
public partial class NimbusJsonContext : JsonSerializerContext
{
}

/// <summary>세션 파일 읽기 보조.</summary>
public static class HistoryJson
{
    /// <summary>세션 JSON을 읽고 스키마 버전을 확인한다. 지원하지 않는 버전이면 <see cref="NotSupportedException"/>.</summary>
    public static SessionRecord ReadSession(string json)
    {
        var session = JsonSerializer.Deserialize(json, NimbusJsonContext.Default.SessionRecord)
            ?? throw new JsonException("세션 JSON이 null입니다.");
        if (session.SchemaVersion != HistorySchema.CurrentVersion)
        {
            throw new NotSupportedException($"지원하지 않는 이력 스키마 버전: {session.SchemaVersion}");
        }

        return session;
    }
}
