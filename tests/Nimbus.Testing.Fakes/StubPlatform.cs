using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Testing.Fakes;

// 파일·레지스트리 외 플랫폼 객체의 최소 스텁. 아무것도 하지 않거나 고정 값을 돌려준다.
// 필요한 모듈 테스트는 이 클래스를 상속하지 않고 직접 구현해 컨텍스트에 끼운다.

/// <summary>서비스 페이크. 등록한 서비스의 실행 상태를 기억하고 중지·시작 호출과 실패 주입을 지원한다. 등록하지 않은 서비스는 조회 결과가 null이다.</summary>
public sealed class StubServices : IServiceReader, IServiceController
{
    private readonly Dictionary<string, ServiceConfig> _services = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>호출 순서 기록("stop:wuauserv"). 파일 삭제 등 다른 페이크와 같은 목록을 쓰려면 <see cref="EventSink"/>를 지정한다.</summary>
    public List<string> Calls { get; } = [];
    public List<string>? EventSink { get; set; }

    /// <summary>호출하면 예외를 던질 서비스 이름.</summary>
    public HashSet<string> ThrowOnStop { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> ThrowOnStart { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>중지 요청을 받아도 계속 실행 중인 서비스 이름(중지 시간 초과 시험).</summary>
    public HashSet<string> NeverStops { get; } = new(StringComparer.OrdinalIgnoreCase);

    public StubServices AddService(string name, bool running, string startType = "Manual")
    {
        _services[name] = new ServiceConfig(startType, false, false, running, "");
        return this;
    }

    public bool IsRunning(string name) => _services.TryGetValue(name, out var c) && c.IsRunning;
    public string? StartTypeOf(string name) => _services.TryGetValue(name, out var c) ? c.StartType : null;

    public ServiceConfig? QueryConfig(string serviceName) => _services.GetValueOrDefault(serviceName);
    /// <summary>ChangeStartType을 호출하면 던질 서비스 이름(접근 거부 시험).</summary>
    public List<string> StartTypeWrites { get; } = [];
    public HashSet<string> ThrowOnChangeStartType { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>서비스 이름과 시작 유형을 한 줄씩 낸 상태(왕복 비교용).</summary>
    public IEnumerable<string> Snapshot() => _services.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value.StartType}");

    public void ChangeStartType(string serviceName, string startType)
    {
        Record("changeStartType", serviceName);
        if (ThrowOnChangeStartType.Contains(serviceName)) throw new UnauthorizedAccessException("injected changeStartType failure");
        if (_services.TryGetValue(serviceName, out var c)) { _services[serviceName] = c with { StartType = startType }; StartTypeWrites.Add($"{serviceName}={startType}"); }
    }

    public void Start(string serviceName)
    {
        Record("start", serviceName);
        if (ThrowOnStart.Contains(serviceName)) throw new InvalidOperationException("injected start failure");
        if (_services.TryGetValue(serviceName, out var c)) _services[serviceName] = c with { IsRunning = true };
    }

    public void Stop(string serviceName)
    {
        Record("stop", serviceName);
        if (ThrowOnStop.Contains(serviceName)) throw new InvalidOperationException("injected stop failure");
        if (!NeverStops.Contains(serviceName) && _services.TryGetValue(serviceName, out var c)) _services[serviceName] = c with { IsRunning = false };
    }

    private void Record(string verb, string name)
    {
        Calls.Add($"{verb}:{name}");
        EventSink?.Add($"{verb}:{name}");
    }
}

/// <summary>외부 도구 실행기 페이크. 도구별로 정해 둔 결과를 돌려주고 실행한 도구와 제한 시간을 기록한다.</summary>
public sealed class FakeToolRunner : IExternalToolRunner
{
    private readonly Dictionary<ExternalTool, Func<ToolRunResult>> _results = [];

    public List<(ExternalTool Tool, TimeSpan Timeout)> Runs { get; } = [];
    public List<string>? EventSink { get; set; }

    public FakeToolRunner Returns(ExternalTool tool, int exitCode, string output = "") =>
        Set(tool, () => new ToolRunResult(exitCode, false, output));

    public FakeToolRunner TimesOut(ExternalTool tool) => Set(tool, () => new ToolRunResult(null, true, ""));

    public FakeToolRunner Throws(ExternalTool tool) => Set(tool, () => throw new InvalidOperationException("injected tool failure"));

    private FakeToolRunner Set(ExternalTool tool, Func<ToolRunResult> result)
    {
        _results[tool] = result;
        return this;
    }

    public Task<ToolRunResult> RunAsync(ExternalTool tool, TimeSpan timeout, CancellationToken ct)
    {
        Runs.Add((tool, timeout));
        EventSink?.Add($"run:{tool}");
        return Task.FromResult(_results.TryGetValue(tool, out var r) ? r() : new ToolRunResult(0, false, ""));
    }
}

public sealed class StubTasks : ITaskSchedulerReader, ITaskSchedulerWriter
{
    private readonly List<(string Path, bool Enabled, bool Hidden, string Xml)> _tasks = [];

    /// <summary>SetEnabled 호출 기록(경로|값).</summary>
    public List<string> Writes { get; } = [];

    /// <summary>SetEnabled가 던질 예외. null이면 정상 처리한다.</summary>
    public Exception? FailWith { get; set; }

    public void Add(string path, string xml, bool enabled = true, bool hidden = false) => _tasks.Add((path, enabled, hidden, xml));

    public bool IsEnabled(string path) => _tasks.Single(t => t.Path == path).Enabled;

    public IReadOnlyList<TaskInfo> Enumerate(bool includeHidden) =>
        [.. _tasks.Where(t => includeHidden || !t.Hidden).Select(t => new TaskInfo(t.Path, t.Enabled, t.Hidden))];

    public string? GetXml(string taskPath) => _tasks.Where(t => t.Path == taskPath).Select(t => t.Xml).FirstOrDefault();

    public void SetEnabled(string taskPath, bool enabled)
    {
        if (FailWith is not null) throw FailWith;
        var i = _tasks.FindIndex(t => t.Path == taskPath);
        if (i < 0) throw new InvalidOperationException("no such task");
        Writes.Add($"{taskPath}|{enabled}");
        _tasks[i] = _tasks[i] with { Enabled = enabled };
    }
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

public sealed class StubEnvironment(string osBuild = "26200.0") : IEnvironmentInfo
{
    public string OsBuild => osBuild;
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

/// <summary>작업 스케줄러 전체 페이크(조회·사용 여부·등록·삭제). 등록한 XML을 그대로 돌려준다.</summary>
public sealed class FakeTaskScheduler : ITaskSchedulerReader, ITaskSchedulerWriter, ITaskRegistrar
{
    private readonly Dictionary<string, (string Xml, bool Enabled)> _tasks = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Registered { get; } = [];
    public List<string> Deleted { get; } = [];
    public List<string> EnabledWrites { get; } = [];

    public IReadOnlyCollection<string> Paths => _tasks.Keys;

    public IReadOnlyList<TaskInfo> Enumerate(bool includeHidden) => [.. _tasks.Select(t => new TaskInfo(t.Key, t.Value.Enabled, false))];

    public string? GetXml(string taskPath) => _tasks.TryGetValue(taskPath, out var t) ? t.Xml : null;

    public bool IsEnabled(string taskPath) => _tasks[taskPath].Enabled;

    public void Register(string taskPath, string xml)
    {
        Registered.Add(taskPath);
        _tasks[taskPath] = (xml, !xml.Contains("<Enabled>false</Enabled>", StringComparison.Ordinal));
    }

    public void Delete(string taskPath)
    {
        Deleted.Add(taskPath);
        _tasks.Remove(taskPath);
    }

    public void SetEnabled(string taskPath, bool enabled)
    {
        EnabledWrites.Add($"{taskPath}|{enabled}");
        _tasks[taskPath] = (_tasks[taskPath].Xml, enabled);
    }

    /// <summary>외부 도구가 XML을 바꾼 상황.</summary>
    public void Tamper(string taskPath, Func<string, string> edit) => _tasks[taskPath] = (edit(_tasks[taskPath].Xml), _tasks[taskPath].Enabled);
}

/// <summary>볼륨 조회 페이크(F-23). 등록한 볼륨을 그대로 돌려준다.</summary>
public sealed class FakeVolumes : IVolumeInspector
{
    private readonly List<VolumeInfo> _volumes = [];

    public FakeVolumes Add(string volume, string fileSystem, VolumeMediaKind media, bool? trim = true)
    {
        _volumes.Add(new VolumeInfo(volume, fileSystem, media, trim));
        return this;
    }

    public IReadOnlyList<VolumeInfo> Enumerate() => [.. _volumes];
}

public sealed class FakePower : IPowerStatus
{
    public bool? OnBattery { get; set; }

    public bool? IsOnBattery() => OnBattery;
}

/// <summary>defrag 실행기 페이크. 실제로 만들어진 명령줄 인수를 기록한다.</summary>
public sealed class FakeDefragRunner : IDefragRunner
{
    public List<string[]> Runs { get; } = [];
    public int ExitCode { get; set; }
    public bool TimedOut { get; set; }
    public List<string>? EventSink { get; set; }

    public Task<ToolRunResult> RunAsync(DefragCommand command, TimeSpan timeout, CancellationToken ct)
    {
        Runs.Add([.. command.Arguments]);
        EventSink?.Add("defrag:" + string.Join(' ', command.Arguments));
        return Task.FromResult(new ToolRunResult(TimedOut ? null : ExitCode, TimedOut, ""));
    }
}
