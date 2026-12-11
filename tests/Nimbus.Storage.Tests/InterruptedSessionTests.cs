using Nimbus.Core.History;
using Nimbus.Engine.Recovery;
using Nimbus.Storage.Sessions;
using Xunit;
using TargetState = Nimbus.Core.History.StateSnapshot;

namespace Nimbus.Storage.Tests;

public sealed class InterruptedSessionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-int-" + Guid.NewGuid().ToString("N"));
    private readonly HistoryStore _store;
    private int _seq;

    public InterruptedSessionTests() => _store = new HistoryStore(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static TargetState S(string data) => new() { Exists = true, Kind = "REG_BINARY", Data = data };
    private static TargetRef T(string name) => new() { Type = TargetType.RegistryValue, Hive = "HKCU", View = "64", Key = @"Software\Nimbus", ValueName = name };

    private void Write(string sid, JournalEvent ev, string? item = null, TargetRef? target = null, TargetState? before = null, TargetState? after = null) =>
        _store.AppendJournal(sid, new JournalRecord
        {
            Seq = ++_seq, Time = DateTimeOffset.UtcNow, Event = ev, ItemId = item, Target = target, Before = before, After = after,
        });

    /// <summary>Apply 중간에 프로세스가 끝난 저널: 항목 3개가 prepared만 남았다.</summary>
    private void WriteInterrupted(string sid)
    {
        Write(sid, JournalEvent.SessionStarted);
        foreach (var n in new[] { "applied", "notapplied", "external" })
            Write(sid, JournalEvent.Prepared, n, T(n), S("00"), S("01"));
    }

    private static (ReadCurrentState Read, Dictionary<string, TargetState> Values, List<string> Reads) Fake(Dictionary<string, TargetState> values)
    {
        var reads = new List<string>();
        ReadCurrentState read = (t, _) =>
        {
            reads.Add(t.ValueName!);
            return Task.FromResult<TargetState?>(values.GetValueOrDefault(t.ValueName!));
        };
        return (read, values, reads);
    }

    [Fact]
    public async Task InterruptedJournal_IsDetectedAndFlagged_WithPerItemStatus()
    {
        WriteInterrupted("S1");
        var (read, _, _) = Fake(new() { ["applied"] = S("01"), ["notapplied"] = S("00"), ["external"] = S("99") });

        var found = await InterruptedSessionDetector.DetectAsync(_store, read, TestContext.Current.CancellationToken);

        var session = Assert.Single(found);
        Assert.Equal("S1", session.SessionId);
        Assert.True(_store.IsRecoveryNeeded("S1"));
        Assert.Equal(new[] { "S1" }, _store.ListRecoveryFlags());
        var byId = session.Items.ToDictionary(i => i.ItemId);
        Assert.Equal(InterruptedItemStatus.Applied, byId["applied"].Status);
        Assert.Equal(RecoverySuggestion.Rollbackable, byId["applied"].Suggestion);
        Assert.Equal(InterruptedItemStatus.NotApplied, byId["notapplied"].Status);
        Assert.Equal(RecoverySuggestion.NotRollbackable, byId["notapplied"].Suggestion);
        Assert.Equal(InterruptedItemStatus.ExternallyChanged, byId["external"].Status);
    }

    [Fact]
    public async Task ExternallyChanged_NeedsConfirmation_AndIsNeverRolledBack()
    {
        WriteInterrupted("S2");
        var values = new Dictionary<string, TargetState> { ["applied"] = S("01"), ["notapplied"] = S("00"), ["external"] = S("99") };
        var snapshot = new Dictionary<string, TargetState>(values);
        var (read, _, reads) = Fake(values);

        var found = await InterruptedSessionDetector.DetectAsync(_store, read, TestContext.Current.CancellationToken);

        var external = found.Single().Items.Single(i => i.ItemId == "external");
        Assert.Equal(RecoverySuggestion.NeedsConfirmation, external.Suggestion);
        Assert.Equal(S("99"), external.Current);
        // 읽기 함수만 받으므로 쓸 수단이 없고, 값도 그대로다.
        Assert.Equal(snapshot, values);
        Assert.Equal(3, reads.Count);
    }

    [Fact]
    public async Task UnreadableTarget_NeedsConfirmation()
    {
        WriteInterrupted("S3");
        var (read, _, _) = Fake(new());

        var found = await InterruptedSessionDetector.DetectAsync(_store, read, TestContext.Current.CancellationToken);

        Assert.All(found.Single().Items, i =>
        {
            Assert.Equal(InterruptedItemStatus.Unknown, i.Status);
            Assert.Equal(RecoverySuggestion.NeedsConfirmation, i.Suggestion);
        });
    }

    [Fact]
    public async Task CleanlyEndedSession_IsNotDetected()
    {
        Write("OK", JournalEvent.SessionStarted);
        Write("OK", JournalEvent.Prepared, "a", T("a"), S("00"), S("01"));
        Write("OK", JournalEvent.Applied, "a", after: S("01"));
        Write("OK", JournalEvent.Verified, "a", after: S("01"));
        Write("OK", JournalEvent.SessionEnded);
        var (read, _, reads) = Fake(new() { ["a"] = S("01") });

        var found = await InterruptedSessionDetector.DetectAsync(_store, read, TestContext.Current.CancellationToken);

        Assert.Empty(found);
        Assert.Empty(_store.ListRecoveryFlags());
        Assert.Empty(reads);
    }

    [Fact]
    public async Task ItemsAlreadyFinished_AreNotReported()
    {
        Write("P", JournalEvent.SessionStarted);
        Write("P", JournalEvent.Prepared, "done", T("done"), S("00"), S("01"));
        Write("P", JournalEvent.Applied, "done", after: S("01"));
        Write("P", JournalEvent.Verified, "done", after: S("01"));
        var (read, _, _) = Fake(new() { ["done"] = S("01") });

        var found = await InterruptedSessionDetector.DetectAsync(_store, read, TestContext.Current.CancellationToken);

        Assert.Empty(Assert.Single(found).Items);
    }

    [Fact]
    public void RecoveryFlag_CanBeCleared()
    {
        _store.MarkRecoveryNeeded("S9");
        _store.MarkRecoveryNeeded("S9");
        Assert.Single(_store.ListRecoveryFlags());
        _store.ClearRecoveryFlag("S9");
        Assert.False(_store.IsRecoveryNeeded("S9"));
    }

    [Fact]
    public async Task ExternalChangeDetector_ReportsVerifiedItemsWhoseValueDiffers()
    {
        var now = DateTimeOffset.UtcNow;
        SessionRecord Sess(string id, DateTimeOffset at, string name) => new()
        {
            SchemaVersion = 1, AppVersion = "t", OsBuild = "t", SessionId = id, StartedAt = at, Kind = SessionKind.Apply, Trigger = SessionTrigger.Manual, Scope = SessionScope.User,
            Items = [new ItemRecord { ItemId = name, ModuleId = "F-06", Operation = "Set", Target = T(name), Risk = RiskLevel.Low,
                RollbackKind = RollbackKind.Full, RequiredPrivilege = RequiredPrivilege.User, After = S("01"), State = ItemState.Verified }],
        };
        var (read, _, _) = Fake(new() { ["same"] = S("01"), ["diff"] = S("05"), ["old"] = S("05") });

        var changes = await ExternalChangeDetector.DetectAsync(
            [Sess("A", now.AddDays(-1), "same"), Sess("B", now.AddDays(-2), "diff"), Sess("C", now.AddDays(-200), "old")],
            read, now, ExternalChangeDetector.DefaultWindow, TestContext.Current.CancellationToken);

        Assert.Equal(new[] { "diff" }, changes.Select(c => c.ItemId));
    }
}
