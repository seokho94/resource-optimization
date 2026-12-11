using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>왕복 후 세션 JSON과 저널에 항목 기록이 남는지(사용자 범위, 페이크 레지스트리).</summary>
public sealed class StartupSessionHistoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "NimbusTest-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();
    private readonly StartupAppsModule _module = new();

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private ModuleSessionService Create(HistoryStore store)
    {
        StartupSeeds.SeedUser(_env);
        return new ModuleSessionService(store, SessionScope.User, id => { _env.SessionId = id; return _env.CreateMutationContext(); }, "9.9.9");
    }

    private async Task<IReadOnlyList<PlannedChange>> PlanAsync(params string[] ids)
    {
        var scan = await _module.ScanAsync(_env.CreateScanContext(), CancellationToken.None);
        var plan = await _module.PreviewAsync(scan, new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual), _env.CreatePreviewContext(), CancellationToken.None);
        return plan.Changes;
    }

    [Fact]
    public async Task Apply_then_rollback_leaves_session_json_and_journal_entries()
    {
        var store = new HistoryStore(_root);
        var sessions = Create(store);
        var original = _env.Registry.GetValue("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha").Bytes;
        var changes = await PlanAsync("RunUser:Alpha", "RunUser:Beta");

        var (_, result) = await sessions.ApplyAsync(_module, changes, "plan-hash", "sess-apply", SessionTrigger.Manual, CancellationToken.None);
        Assert.All(result.Items, r => Assert.Equal(ItemState.Verified, r.State));

        // 세션 JSON: 디스크에서 다시 읽은 내용으로 확인한다.
        string path = Assert.Single(store.ListSessionFiles());
        SessionRecord applied = store.ReadSession(path);
        Assert.Equal("sess-apply", applied.SessionId);
        Assert.Equal(SessionKind.Apply, applied.Kind);
        Assert.Equal(SessionScope.User, applied.Scope);
        Assert.Equal("plan-hash", applied.PlanHash);
        Assert.Equal(2, applied.Result!.Succeeded);
        Assert.All(applied.Items, i =>
        {
            Assert.Equal("F-06", i.ModuleId);
            Assert.Equal(ItemState.Verified, i.State);
            Assert.Equal(RequiredPrivilege.User, i.RequiredPrivilege);
            Assert.True(i.Before is not null && i.After is not null);
            Assert.NotNull(i.AppliedAt);
        });
        ItemRecord alpha = applied.Items.Single(i => i.Target.ValueName == "Alpha");
        Assert.Equal(Convert.ToBase64String(StartupSeeds.EnabledVariant), alpha.Before!.Data);
        Assert.Equal(1, Convert.FromBase64String(alpha.After!.Data!)[0] & 1);
        Assert.False(applied.Items.Single(i => i.Target.ValueName == "Beta").Before!.Exists);

        // 저널: 시작 → 항목마다 prepared/applied/verified → 종료.
        var journal = store.ReadJournal("sess-apply");
        Assert.Empty(journal.Warnings);
        Assert.Equal(JournalEvent.SessionStarted, journal.Records[0].Event);
        Assert.Equal(JournalEvent.SessionEnded, journal.Records[^1].Event);
        foreach (string itemId in new[] { "i-0001", "i-0002" })
        {
            Assert.Equal([JournalEvent.Prepared, JournalEvent.Applied, JournalEvent.Verified],
                journal.Records.Where(r => r.ItemId == itemId).Select(r => r.Event).ToArray());
        }
        Assert.NotNull(journal.Records.First(r => r.Event == JournalEvent.Prepared && r.ItemId == "i-0001").Before);

        // 롤백.
        SessionRollbackResult rb = await sessions.RollbackAsync(_module, "sess-apply", null, CancellationToken.None);

        Assert.True(rb.AllRolledBack);
        Assert.Equal(original, _env.Registry.GetValue("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha").Bytes);
        Assert.False(_env.Registry.GetValue("HKCU", "64", StartupSeeds.ApprovedRunKey, "Beta").Exists);

        SessionRecord rolled = sessions.FindSession(rb.RollbackSessionId)!;
        Assert.Equal(SessionKind.Rollback, rolled.Kind);
        Assert.Equal("sess-apply", rolled.RollbackOf);
        Assert.All(rolled.Items, i => Assert.Equal(ItemState.RolledBack, i.State));
        Assert.All(sessions.FindSession("sess-apply")!.Items, i => Assert.Equal(ItemState.RolledBack, i.State));

        var rbJournal = store.ReadJournal(rb.RollbackSessionId);
        Assert.Equal(2, rbJournal.Records.Count(r => r.Event == JournalEvent.RolledBack));
        Assert.Equal(JournalEvent.SessionEnded, rbJournal.Records[^1].Event);
        Assert.Empty(store.FindInterruptedJournals());
    }

    [Fact]
    public async Task Rollback_conflict_is_recorded_as_failed_and_keeps_current_value()
    {
        var store = new HistoryStore(_root);
        var sessions = Create(store);
        var changes = await PlanAsync("RunUser:Alpha");
        await sessions.ApplyAsync(_module, changes, null, "sess-conflict", SessionTrigger.Manual, CancellationToken.None);
        byte[] external = [7, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 1];
        _env.Registry.Seed("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha", "REG_BINARY", external);

        SessionRollbackResult rb = await sessions.RollbackAsync(_module, "sess-conflict", null, CancellationToken.None);

        Assert.False(rb.AllRolledBack);
        Assert.Equal(RollbackStatus.Conflict, Assert.Single(rb.Items).Status);
        Assert.Equal(external, _env.Registry.GetValue("HKCU", "64", StartupSeeds.ApprovedRunKey, "Alpha").Bytes);
        Assert.Equal(ItemState.Failed, Assert.Single(sessions.FindSession(rb.RollbackSessionId)!.Items).State);
        Assert.Equal(ItemState.Verified, Assert.Single(sessions.FindSession("sess-conflict")!.Items).State);
    }

    [Fact]
    public void Session_ids_are_unique_ulids_and_machine_ids_have_suffix()
    {
        var now = DateTimeOffset.UtcNow;
        string a = SessionIds.New(now);
        string b = SessionIds.New(now);
        Assert.Equal(26, a.Length);
        Assert.NotEqual(a, b);
        Assert.EndsWith("-m", SessionIds.New(now, machine: true));
    }
}
