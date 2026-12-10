using System.Text;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Xunit;

namespace Nimbus.Storage.Tests;

public sealed class HistoryStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-storage-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingProvisioner : IHistoryDirectoryProvisioner
    {
        public List<string> Paths { get; } = [];

        public void EnsureSecureDirectory(string path)
        {
            Paths.Add(path);
            Directory.CreateDirectory(path);
        }
    }

    private static SessionRecord Session(string id, DateTimeOffset started, string appVersion = "1.0.0", bool rollbackable = false) => new()
    {
        SchemaVersion = HistorySchema.CurrentVersion,
        SessionId = id,
        Scope = SessionScope.User,
        Trigger = SessionTrigger.Manual,
        Kind = SessionKind.Apply,
        StartedAt = started,
        AppVersion = appVersion,
        OsBuild = "26200.1",
        Items = rollbackable
            ?
            [
                new ItemRecord
                {
                    ItemId = "i-1",
                    ModuleId = "F-06",
                    Operation = "Set",
                    Target = new TargetRef { Type = TargetType.RegistryValue, Hive = "HKCU", Key = "k", ValueName = "v" },
                    Risk = RiskLevel.Low,
                    RollbackKind = RollbackKind.Full,
                    RequiredPrivilege = RequiredPrivilege.User,
                    State = ItemState.Verified,
                },
            ]
            : [],
    };

    private static JournalRecord Rec(long seq, JournalEvent ev) =>
        new() { Seq = seq, Time = DateTimeOffset.UnixEpoch, Event = ev };

    [Fact]
    public void AtomicWrite_FaultBeforeCommit_KeepsExistingSessionIntact()
    {
        var started = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        new HistoryStore(_dir).SaveSession(Session("S1", started, "1.0.0"));

        var failing = new HistoryStore(_dir, null, new HistoryStoreOptions
        {
            BeforeAtomicCommit = _ => throw new IOException("주입된 오류"),
        });
        Assert.Throws<IOException>(() => failing.SaveSession(Session("S1", started, "9.9.9")));

        var store = new HistoryStore(_dir);
        var path = Assert.Single(store.ListSessionFiles());
        Assert.Equal("1.0.0", store.ReadSession(path).AppVersion);
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    [Fact]
    public void AtomicWrite_ReplacesExistingSession()
    {
        var store = new HistoryStore(_dir);
        var started = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
        store.SaveSession(Session("S1", started, "1.0.0"));
        store.SaveSession(Session("S1", started, "2.0.0"));
        Assert.Equal("2.0.0", store.ReadSession(Assert.Single(store.ListSessionFiles())).AppVersion);
    }

    [Fact]
    public void Journal_TruncatedLastLine_RecoversPriorRecordsWithWarning()
    {
        var store = new HistoryStore(_dir);
        store.AppendJournal("S1", Rec(1, JournalEvent.SessionStarted));
        store.AppendJournal("S1", Rec(2, JournalEvent.Prepared));
        File.AppendAllText(store.JournalPath("S1"), "{\"seq\":3,\"t\":\"2026-12-09T10:21", new UTF8Encoding(false));

        var result = store.ReadJournal("S1");

        Assert.Equal(new[] { 1L, 2L }, result.Records.Select(r => r.Seq));
        Assert.True(result.HasWarnings);
        Assert.Contains("마지막 줄", Assert.Single(result.Warnings));
    }

    [Fact]
    public void Journal_AppendAfterTruncatedTail_DoesNotMergeLines()
    {
        var store = new HistoryStore(_dir);
        store.AppendJournal("S1", Rec(1, JournalEvent.SessionStarted));
        File.AppendAllText(store.JournalPath("S1"), "{\"seq\":2,", new UTF8Encoding(false));
        store.AppendJournal("S1", Rec(3, JournalEvent.Applied));

        var result = store.ReadJournal("S1");
        Assert.Equal(new[] { 1L, 3L }, result.Records.Select(r => r.Seq));
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void Journal_WithoutSessionEnded_IsInterrupted()
    {
        var store = new HistoryStore(_dir);
        store.AppendJournal("A", Rec(1, JournalEvent.SessionStarted));
        store.AppendJournal("B", Rec(1, JournalEvent.SessionStarted));
        store.AppendJournal("B", Rec(2, JournalEvent.SessionEnded));
        Assert.Equal(new[] { "A" }, store.FindInterruptedJournals());
    }

    [Fact]
    public void Retention_DeletesSessionsOlderThanMaxAge()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var store = new HistoryStore(_dir, null, new HistoryStoreOptions { TimeProvider = new FixedTime(now) });
        store.SaveSession(Session("OLD", now.AddDays(-366)));
        store.SaveSession(Session("NEW", now.AddDays(-364)));

        var result = store.ApplyRetention();

        Assert.Equal(new[] { "OLD" }, result.DeletedSessionIds);
        Assert.Single(store.ListSessionFiles());
    }

    [Fact]
    public void Retention_DeletesOldestBeyondMaxCount()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var store = new HistoryStore(_dir, null, new HistoryStoreOptions
        {
            TimeProvider = new FixedTime(now),
            Retention = new RetentionPolicy(TimeSpan.FromDays(365), 3),
        });
        for (var i = 0; i < 5; i++)
        {
            store.SaveSession(Session($"S{i}", now.AddDays(-i)));
        }

        var result = store.ApplyRetention();

        Assert.Equal(new[] { "S3", "S4" }, result.DeletedSessionIds.Order());
        Assert.Equal(3, store.ListSessionFiles().Count);
    }

    [Fact]
    public void Retention_DefaultPolicyIsOneYearOr500Sessions()
    {
        Assert.Equal(TimeSpan.FromDays(365), RetentionPolicy.Default.MaxAge);
        Assert.Equal(500, RetentionPolicy.Default.MaxSessions);
    }

    [Fact]
    public void Retention_KeepsNewestRollbackableBaselineEvenIfExpired()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var store = new HistoryStore(_dir, null, new HistoryStoreOptions { TimeProvider = new FixedTime(now) });
        store.SaveSession(Session("BASE", now.AddDays(-400), rollbackable: true));
        store.SaveSession(Session("OLDER", now.AddDays(-500), rollbackable: true));

        var result = store.ApplyRetention();

        Assert.Equal(new[] { "OLDER" }, result.DeletedSessionIds);
    }

    [Fact]
    public void Retention_QuarantinesCorruptSessionFile()
    {
        var now = new DateTimeOffset(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);
        var store = new HistoryStore(_dir, null, new HistoryStoreOptions { TimeProvider = new FixedTime(now) });
        store.SaveSession(Session("OK", now));
        var day = Path.Combine(_dir, NimbusPaths.SessionsFolder, "20260101");
        Directory.CreateDirectory(day);
        File.WriteAllText(Path.Combine(day, "BAD.json"), "{ not json");

        var result = store.ApplyRetention();

        Assert.Single(result.QuarantinedFiles);
        Assert.True(File.Exists(result.QuarantinedFiles[0]));
        Assert.Single(store.ListSessionFiles());
    }

    [Fact]
    public void MachineScope_DelegatesRootCreationToProvisioner()
    {
        var provisioner = new RecordingProvisioner();
        var root = Path.Combine(_dir, "machine");
        var store = new HistoryStore(root, provisioner);
        store.AppendJournal("S1", Rec(1, JournalEvent.SessionStarted));
        Assert.Equal(new[] { root }, provisioner.Paths);
    }

    [Fact]
    public void InvalidSessionId_IsRejected()
    {
        var store = new HistoryStore(_dir);
        Assert.Throws<ArgumentException>(() => store.JournalPath("..\\evil"));
    }

    [Fact]
    public void Paths_UseNimbusProductFolder()
    {
        Assert.Equal("Nimbus", NimbusPaths.ProductFolder);
        Assert.EndsWith(Path.Combine("Nimbus", "history"), NimbusPaths.UserHistoryRoot());
        Assert.EndsWith(Path.Combine("Nimbus", "history"), NimbusPaths.MachineHistoryRoot());
    }
}
