using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Testing.Fakes;

// 파일·레지스트리 외 플랫폼 객체의 최소 스텁. 아무것도 하지 않거나 고정 값을 돌려준다.
// 필요한 모듈 테스트는 이 클래스를 상속하지 않고 직접 구현해 컨텍스트에 끼운다.

public sealed class StubServices : IServiceReader, IServiceController
{
    public ServiceConfig? QueryConfig(string serviceName) => null;
    public void ChangeStartType(string serviceName, string startType) { }
    public void Start(string serviceName) { }
    public void Stop(string serviceName) { }
}

public sealed class StubTasks : ITaskSchedulerReader, ITaskSchedulerWriter
{
    public IReadOnlyList<TaskInfo> Enumerate(bool includeHidden) => [];
    public string? GetXml(string taskPath) => null;
    public void SetEnabled(string taskPath, bool enabled) { }
}

public sealed class StubInspectors : ISignatureInspector, IProcessInspector, IEventLogReader
{
    /// <summary>경로별 서명 결과. 없으면 서명 정보 없음(null)을 돌려준다.</summary>
    public Dictionary<string, SignerInfo> Signers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public SignerInfo? GetSigner(string path) => Signers.GetValueOrDefault(path);

    /// <summary>채널별로 돌려줄 이벤트(XML 문자열) 목록.</summary>
    public Dictionary<string, List<string>> Events { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>실행 중인 것으로 취급할 이미지 이름(또는 경로). 비교는 대소문자를 구분하지 않는다.</summary>
    public HashSet<string> RunningImages { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsRunning(string imagePath) => RunningImages.Contains(imagePath);
    public IReadOnlyList<string> Query(string channel, string xpath, int max) =>
        Events.TryGetValue(channel, out var list) ? [.. list.Take(max)] : [];
}

public sealed class StubEnvironment : IEnvironmentInfo
{
    public string OsBuild => "26200.0";
    public EditionInfo Edition => new("Pro", false, false);
    public string Architecture => "x64";
    public string UserSid => "S-1-5-21-test";
}

public sealed class StubDefinitions : IDefinitionSet
{
    public string? Version => "test@1";
}

public sealed class StubModuleLog : IModuleLog
{
    public List<(LogLevel Level, string EventId)> Entries { get; } = [];
    public void Write(LogLevel level, string eventId, string? detail = null) => Entries.Add((level, eventId));
}

public sealed class StubPolicy : IPolicyEvaluator
{
    public PolicyVerdict Evaluate(TargetRef target, ChangeScope scope, RiskLevel risk) => new(PolicyDecision.Allowed, null);
}

/// <summary>복구 플래그 저장소(메모리).</summary>
public sealed class MemoryRecoveryFlags : IRecoveryFlagStore
{
    public Dictionary<string, string> Flags { get; } = [];
    public void Write(string name, string content) => Flags[name] = content;
    public void Delete(string name) => Flags.Remove(name);
}

/// <summary>백업 보관소(메모리). 저장한 바이트의 SHA-256을 계산해 돌려준다.</summary>
public sealed class MemoryArtifactStore : IArtifactStore
{
    public Dictionary<string, byte[]> Saved { get; } = [];

    public BackupArtifact Save(string sessionId, string itemId, string kind, ReadOnlySpan<byte> content)
    {
        var path = $"backup/{sessionId}/{itemId}";
        Saved[path] = content.ToArray();
        return new BackupArtifact(path, kind, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)).ToLowerInvariant());
    }
}
