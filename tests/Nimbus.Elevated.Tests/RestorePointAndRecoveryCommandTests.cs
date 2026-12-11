using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Nimbus.Engine.Safety;
using Nimbus.Storage;
using Nimbus.Testing.Fakes;
using Xunit;
using IProcessInspector = Nimbus.Core.Platform.IProcessInspector;

namespace Nimbus.Elevated.Tests;

public sealed class RestorePointAndRecoveryCommandTests : IDisposable
{
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private sealed class Inspector : IProcessInspector
    {
        public ProcessInfo? Query(int processId) => new(processId, null, 1, true, null);
        public ProcessInfo QueryCurrent() => Query(Environment.ProcessId)!;
    }

    private sealed class NoopExecutor : IBatchExecutor
    {
        public Task<IpcResponse> ApplyAsync(ApplyBatchPayload payload, ModuleRegistry registry, Func<IpcProgress, Task> reportProgress, CancellationToken ct) =>
            Task.FromResult(new IpcResponse { Seq = 0, Ok = true });
    }

    private sealed class Api(RestorePointApiResult begin) : IRestorePointApi
    {
        public List<long> Ended { get; } = [];
        public RestorePointApiResult Begin(string description) => begin;

        public RestorePointApiResult End(long sequenceNumber)
        {
            Ended.Add(sequenceNumber);
            return begin;
        }
    }

    private readonly string _root = Path.Combine(Path.GetTempPath(), "NimbusTest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static RestorePointApiResult R(RestorePointApiStatus s, long seq = 0) => new(s, seq, 0);

    private static CommandDispatcher Create(Api? api, IRecoveryService? recovery = null) => new(
        ElevatedComposition.CreateModuleRegistry(), new NoopExecutor(), new Inspector(), null,
        api is null ? null : new RestorePointPolicy(api), recovery);

    private static Task<IpcResponse> Send(CommandDispatcher d, IpcCommand command, JsonElement? payload = null) =>
        d.DispatchAsync(new IpcRequest { Seq = 3, SessionToken = "t", Command = command, Payload = payload }, _ => Task.CompletedTask, CancellationToken.None);

    private static JsonElement CreatePayload(bool mandatory) =>
        JsonSerializer.SerializeToElement(new CreateRestorePointPayload { Mandatory = mandatory }, NimbusJsonContext.Default.CreateRestorePointPayload);

    private static JsonElement EndPayload(long seq) =>
        JsonSerializer.SerializeToElement(new EndRestorePointPayload { SequenceNumber = seq }, NimbusJsonContext.Default.EndRestorePointPayload);

    private static RestorePointResultPayload Result(IpcResponse r) =>
        r.Payload!.Value.Deserialize(NimbusJsonContext.Default.RestorePointResultPayload)!;

    private static IReadOnlyList<RecoverySessionInfo> Sessions(IpcResponse r) =>
        r.Payload!.Value.Deserialize(NimbusJsonContext.Default.ProcessRecoveryResultPayload)!.Sessions;

    [Fact]
    public async Task Create_restore_point_succeeds_and_end_closes_it_once()
    {
        var api = new Api(R(RestorePointApiStatus.Created, 42));
        CommandDispatcher d = Create(api);

        IpcResponse created = await Send(d, IpcCommand.CreateRestorePoint, CreatePayload(false));
        Assert.True(created.Ok);
        Assert.Equal(3, created.Seq);
        Assert.Equal(42, Result(created).SequenceNumber);

        Assert.True((await Send(d, IpcCommand.EndRestorePoint, EndPayload(42))).Ok);
        Assert.Equal([42L], api.Ended);
        Assert.Equal(IpcErrorCode.TargetNotFound, (await Send(d, IpcCommand.EndRestorePoint, EndPayload(42))).ErrorCode);
    }

    [Fact]
    public async Task Disabled_system_protection_asks_the_user_when_no_payload_is_sent()
    {
        CommandDispatcher d = Create(new Api(R(RestorePointApiStatus.SystemProtectionDisabled)));

        IpcResponse r = await Send(d, IpcCommand.CreateRestorePoint);

        Assert.False(r.Ok);
        Assert.Equal(IpcErrorCode.OperationFailed, r.ErrorCode);
        Assert.Equal("SystemProtectionDisabled", Result(r).SkipReason);
        Assert.Contains("ContinueWithoutRestorePoint", Result(r).Choices);
    }

    [Fact]
    public async Task Frequency_limit_offers_recent_point_and_mandatory_has_no_continue_choice()
    {
        CommandDispatcher d = Create(new Api(R(RestorePointApiStatus.FrequencyLimited)));

        RestorePointResultPayload attempt = Result(await Send(d, IpcCommand.CreateRestorePoint, CreatePayload(false)));
        Assert.Contains("UseRecentRestorePoint", attempt.Choices);
        Assert.Contains("ContinueWithoutRestorePoint", attempt.Choices);

        RestorePointResultPayload mandatory = Result(await Send(d, IpcCommand.CreateRestorePoint, CreatePayload(true)));
        Assert.Contains("UseRecentRestorePoint", mandatory.Choices);
        Assert.DoesNotContain("ContinueWithoutRestorePoint", mandatory.Choices);
    }

    [Fact]
    public async Task Mandatory_restore_point_that_cannot_be_made_is_blocked()
    {
        CommandDispatcher d = Create(new Api(R(RestorePointApiStatus.SystemProtectionDisabled)));

        IpcResponse r = await Send(d, IpcCommand.CreateRestorePoint, CreatePayload(true));

        Assert.Equal(IpcErrorCode.PolicyViolation, r.ErrorCode);
        Assert.Equal("Blocked", Result(r).Kind);
    }

    [Fact]
    public async Task Restore_point_commands_reject_bad_payloads_and_unknown_sequences()
    {
        var api = new Api(R(RestorePointApiStatus.Created, 5));
        CommandDispatcher d = Create(api);

        using JsonDocument bad = JsonDocument.Parse("""{"unknown":1}""");
        Assert.Equal(IpcErrorCode.InvalidRequest, (await Send(d, IpcCommand.CreateRestorePoint, bad.RootElement.Clone())).ErrorCode);
        Assert.Equal(IpcErrorCode.InvalidRequest, (await Send(d, IpcCommand.EndRestorePoint)).ErrorCode);
        Assert.Equal(IpcErrorCode.InvalidRequest, (await Send(d, IpcCommand.EndRestorePoint, EndPayload(0))).ErrorCode);
        Assert.Equal(IpcErrorCode.TargetNotFound, (await Send(d, IpcCommand.EndRestorePoint, EndPayload(999))).ErrorCode);
        Assert.Empty(api.Ended);
    }

    [Fact]
    public async Task Commands_are_refused_when_the_worker_has_no_handler()
    {
        CommandDispatcher d = Create(api: null);

        Assert.Equal(IpcErrorCode.OperationFailed, (await Send(d, IpcCommand.CreateRestorePoint)).ErrorCode);
        Assert.Equal(IpcErrorCode.OperationFailed, (await Send(d, IpcCommand.EndRestorePoint, EndPayload(1))).ErrorCode);
        Assert.Equal(IpcErrorCode.OperationFailed, (await Send(d, IpcCommand.ProcessRecoveryFlags)).ErrorCode);
    }

    private (CommandDispatcher Dispatcher, HistoryStore Store, ModuleTestEnvironment Env) CreateRecovery()
    {
        var env = new ModuleTestEnvironment { Host = HostKind.Elevated, Scope = ChangeScope.Machine };
        var store = new HistoryStore(_root);
        var recovery = new HistoryRecoveryService(store, id => { env.SessionId = id; return env.CreateMutationContext(); });
        return (Create(null, recovery), store, env);
    }

    private static TargetRef Target() => new()
    {
        Type = TargetType.RegistryValue, Hive = "HKLM", View = "64", Key = ApprovedKey, ValueName = "Contoso",
    };

    private static StateSnapshot Bin(params byte[] b) => new() { Exists = true, Kind = "REG_BINARY", Data = Convert.ToBase64String(b) };

    private static void WriteInterrupted(HistoryStore store, string id, StateSnapshot before, StateSnapshot after, bool applied)
    {
        var t = DateTimeOffset.UtcNow;
        store.AppendJournal(id, new JournalRecord { Seq = 1, Time = t, Event = JournalEvent.SessionStarted });
        store.AppendJournal(id, new JournalRecord { Seq = 2, Time = t, Event = JournalEvent.Prepared, ItemId = "i-0001", Target = Target(), Before = before, After = after });
        if (applied)
            store.AppendJournal(id, new JournalRecord { Seq = 3, Time = t, Event = JournalEvent.Applied, ItemId = "i-0001", After = after });
    }

    [Fact]
    public async Task Recovery_flags_mark_interrupted_session_and_suggest_rollback_without_writing()
    {
        var (d, store, env) = CreateRecovery();
        byte[] before = [6, 0, 0, 0, 1], after = [7, 0, 0, 0, 1];
        env.Registry.Seed("HKLM", "64", ApprovedKey, "Contoso", "REG_BINARY", after);
        WriteInterrupted(store, "sys-9-m", Bin(before), Bin(after), applied: true);

        IpcResponse r = await Send(d, IpcCommand.ProcessRecoveryFlags);

        Assert.True(r.Ok, r.ErrorMessage);
        RecoveryItemInfo item = Assert.Single(Assert.Single(Sessions(r)).Items);
        Assert.Equal(("Applied", "Rollbackable"), (item.Status, item.Suggestion));
        Assert.True(store.IsRecoveryNeeded("sys-9-m"));
        Assert.Empty(env.Registry.WriteLog);
    }

    [Fact]
    public async Task Recovery_flags_close_sessions_that_never_applied_and_ignore_clean_stores()
    {
        var (d, store, env) = CreateRecovery();
        Assert.Empty(Sessions(await Send(d, IpcCommand.ProcessRecoveryFlags)));

        byte[] before = [6, 0, 0, 0, 1], after = [7, 0, 0, 0, 1];
        env.Registry.Seed("HKLM", "64", ApprovedKey, "Contoso", "REG_BINARY", before);
        WriteInterrupted(store, "sys-10-m", Bin(before), Bin(after), applied: false);

        IpcResponse r = await Send(d, IpcCommand.ProcessRecoveryFlags);

        Assert.Equal("NotApplied", Sessions(r)[0].Items[0].Status);
        Assert.False(store.IsRecoveryNeeded("sys-10-m"));
        Assert.Empty(store.FindInterruptedJournals());
    }
}
