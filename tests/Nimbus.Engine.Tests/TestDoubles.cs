using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Engine.Tests;

/// <summary>테스트용 시계. 시간을 직접 움직인다.</summary>
public sealed class FakeClock(DateTimeOffset now) : IClock
{
    public DateTimeOffset UtcNow { get; set; } = now;
}

/// <summary>쓰기 호출을 기록하는 페이크. 기록형 구현은 Scan 단계 쓰기 금지(M-1) 검증에 쓴다.</summary>
public sealed class RecordingWrites
{
    public List<string> Calls { get; } = [];
}

public sealed class FakeFileReader : IFileSystemReader
{
    public async IAsyncEnumerable<FileEntry> EnumerateAsync(string allowedRootId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await Task.CompletedTask;
        yield break;
    }

    public long GetVolumeFreeSpace(string volume) => 0;
}

public sealed class FakeFileWriter(RecordingWrites log) : IFileSystemWriter
{
    public DeleteResult DeleteUnderRoot(string allowedRootId, FileEntry entry, DateTime expectedLastWriteUtc)
    {
        log.Calls.Add($"delete:{allowedRootId}:{entry.RelativePath}");
        return DeleteResult.Deleted;
    }
}

public sealed class FakeRegistry(RecordingWrites log) : IRegistryReader, IRegistryWriter
{
    public Dictionary<string, byte[]> Values { get; } = [];

    private static string K(string hive, string view, string key, string name) => $"{hive}|{view}|{key}|{name}";

    public RegValue GetValue(string hive, string view, string key, string name) =>
        Values.TryGetValue(K(hive, view, key, name), out var b) ? new RegValue(true, "REG_BINARY", b) : new RegValue(false, null, null);

    public IReadOnlyList<string> GetValueNames(string hive, string view, string key) => [];

    public IReadOnlyList<string> GetSubKeyNames(string hive, string view, string key) => [];

    public void SetValue(string hive, string view, string key, string name, string kind, byte[] data)
    {
        log.Calls.Add($"set:{K(hive, view, key, name)}");
        Values[K(hive, view, key, name)] = data;
    }

    public void DeleteValue(string hive, string view, string key, string name)
    {
        log.Calls.Add($"del:{K(hive, view, key, name)}");
        Values.Remove(K(hive, view, key, name));
    }
}

public sealed class FakeServices : IServiceReader, IServiceController
{
    public ServiceConfig? QueryConfig(string serviceName) => null;
    public void ChangeStartType(string serviceName, string startType) { }
    public void Start(string serviceName) { }
    public void Stop(string serviceName) { }
}

public sealed class FakeTasks : ITaskSchedulerReader, ITaskSchedulerWriter
{
    public IReadOnlyList<TaskInfo> Enumerate(bool includeHidden) => [];
    public string? GetXml(string taskPath) => null;
    public void SetEnabled(string taskPath, bool enabled) { }
}

public sealed class FakeMisc : ISignatureInspector, IProcessInspector, IEventLogReader, IEnvironmentInfo, IDefinitionSet, IRecoveryFlagStore, IArtifactStore, IModuleLog, IPolicyEvaluator
{
    public SignerInfo? GetSigner(string path) => null;
    public bool IsRunning(string imagePath) => false;
    public IReadOnlyList<string> Query(string channel, string xpath, int max) => [];
    public string OsBuild => "26200.0";
    public EditionInfo Edition => new("Pro", false, false);
    public string Architecture => "x64";
    public string UserSid => "S-1-5-21-test";
    public string? Version => "test@1";
    public void Write(string name, string content) { }
    public void Delete(string name) { }
    public BackupArtifact Save(string sessionId, string itemId, string kind, ReadOnlySpan<byte> content) =>
        new($"backup/{sessionId}/{itemId}", kind, "00");
    public void Write(LogLevel level, string eventId, string? detail = null) { }
    public PolicyVerdict Evaluate(TargetRef target, ChangeScope scope, RiskLevel risk) => new(PolicyDecision.Allowed, null);
}

public sealed class SyncProgress<T>(Action<T> handler) : IProgress<T>
{
    public void Report(T value) => handler(value);
}

public static class TestContexts
{
    public static ScanContext Scan(FakeClock clock, FakeRegistry reg, List<ScanProgress> progress) => new()
    {
        Host = HostKind.Ui,
        Files = new FakeFileReader(),
        Registry = reg,
        Services = new FakeServices(),
        Tasks = new FakeTasks(),
        Signatures = new FakeMisc(),
        Processes = new FakeMisc(),
        EventLog = new FakeMisc(),
        Environment = new FakeMisc(),
        Definitions = new FakeMisc(),
        Clock = clock,
        Progress = new SyncProgress<ScanProgress>(progress.Add),
        Log = new FakeMisc(),
    };

    public static MutationContext Mutation(FakeClock clock, FakeRegistry reg, RecordingWrites log, List<ScanProgress> progress) => new()
    {
        Host = HostKind.Ui,
        Files = new FakeFileReader(),
        Registry = reg,
        Services = new FakeServices(),
        Tasks = new FakeTasks(),
        Signatures = new FakeMisc(),
        Processes = new FakeMisc(),
        EventLog = new FakeMisc(),
        Environment = new FakeMisc(),
        Definitions = new FakeMisc(),
        Clock = clock,
        Progress = new SyncProgress<ScanProgress>(progress.Add),
        Log = new FakeMisc(),
        SessionId = "s-1",
        Scope = ChangeScope.User,
        FileWriter = new FakeFileWriter(log),
        RegistryWriter = reg,
        ServiceController = new FakeServices(),
        TaskWriter = new FakeTasks(),
        RecoveryFlags = new FakeMisc(),
        Artifacts = new FakeMisc(),
    };

    public static PreviewContext Preview(FakeClock clock) => new()
    {
        Policy = new PolicyContext { Evaluator = new FakeMisc(), ManagedPc = new ManagedPcState(false), Edition = new EditionInfo("Pro", false, false) },
        Settings = new UserSettings([], 7),
        Clock = clock,
    };
}
