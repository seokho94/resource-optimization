using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Cleanup;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>F-02(사용자 TEMP·WER·썸네일)·F-04(휴지통)·F-05(브라우저 캐시) 모듈을 메모리 파일 시스템으로 검증한다.</summary>
public class CleanupModuleTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly DateTime Now = FixedClock.DefaultNow.UtcDateTime;
    private static readonly DateTime Old = Now.AddDays(-30);
    private static readonly DateTime Fresh = Now.AddHours(-1);

    // ---- 규칙 ----

    private static CleanupRule Rule(string id, string moduleId, string root, string[] paths, RuleFilters filters,
        RuleProfiles? profiles = null, RuleApp? app = null, RuleRequiresClosed? closed = null, string scope = "user", bool selected = true) =>
        new(id, 1, moduleId, "g", scope, root, paths, filters, "low", selected, true,
            new RuleText(new RuleLocalizedText(id, id), new RuleLocalizedText(id, id)), profiles, app, closed);

    private static CleanupRulesFile Rules(params CleanupRule[] rules) =>
        new(1, "cleanup-rules", "test", DateTimeOffset.UnixEpoch, "1.0.0", rules);

    private static CleanupRule TempRule() =>
        Rule("temp.user", "F-02", "UserTemp", [""], new RuleFilters(24, MaxDepth: 16));

    private static CleanupRule ThumbRule() =>
        Rule("explorer.thumbcache", "F-02", "ExplorerCache", [""],
            new RuleFilters(0, ["thumbcache_*.db"], ["iconcache_*.db"], Recursive: false), selected: false);

    private static CleanupRule WerRule() =>
        Rule("wer.user", "F-02", "WerUser", [""], new RuleFilters(24, MaxDepth: 8));

    private static CleanupRule ChromeRule() =>
        Rule("browser.chrome.cache", "F-05", "LocalAppData",
            ["{profile}\\Cache\\Cache_Data", "{profile}\\Code Cache", "{profile}\\GPUCache"], new RuleFilters(0),
            new RuleProfiles("chromium", "Google\\Chrome\\User Data"),
            new RuleApp("Chrome", new RuleAppDetect(["Google\\Chrome\\User Data\\Local State"])),
            new RuleRequiresClosed(["chrome.exe"], ["Google\\Chrome\\User Data\\lockfile"]));

    private static CleanupRule FirefoxRule() =>
        Rule("browser.firefox.cache", "F-05", "LocalAppData", ["{profile}\\cache2"], new RuleFilters(0),
            new RuleProfiles("firefox", "Mozilla\\Firefox\\Profiles"),
            new RuleApp("Firefox", new RuleAppDetect(["Mozilla\\Firefox\\Profiles"])),
            new RuleRequiresClosed(["firefox.exe"]));

    private static async Task<(ScanResult Scan, ChangeSet Plan)> PlanAsync(FileCleanupModuleBase m, ModuleTestEnvironment env, params string[] ids)
    {
        var scan = await m.ScanAsync(env.CreateScanContext(), Ct);
        var plan = await m.PreviewAsync(scan, new Selection(ids, new Dictionary<string, string>(), SelectionSource.Manual), env.CreatePreviewContext(), Ct);
        return (scan, plan);
    }

    private static async Task<ApplyOutcome> ApplyAsync(FileCleanupModuleBase m, ModuleTestEnvironment env, PlannedChange change) =>
        await m.ApplyAsync(change, env.CreateMutationContext(), Ct);

    private sealed class Gate(params string[] revoked) : Nimbus.Core.Safety.ISafetyGate
    {
        public bool IsReadable => true;
        public bool IsModuleDisabled(string moduleId) => false;
        public bool IsRuleRevoked(string ruleId) => revoked.Contains(ruleId);
        public void Refresh() { }
    }

    [Fact]
    public async Task Revoked_rule_is_removed_from_cleanup_scan_result()
    {
        var env = TempEnv();
        env.Files.AddFile("ExplorerCache", "thumbcache_32.db", 10, Old);
        var module = new TempCleanupModule(() => Rules(TempRule(), ThumbRule()));
        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);
        Assert.Contains(scan.Items, i => i.TargetId == "temp.user");

        var filtered = Nimbus.Core.Safety.SafetyGateExtensions.WithoutRevoked(new Gate("temp.user"), scan);

        var item = Assert.Single(filtered.Items);
        Assert.Equal("explorer.thumbcache", item.TargetId);
    }

    // ---- F-02 사용자 TEMP ----

    private static ModuleTestEnvironment TempEnv()
    {
        var env = new ModuleTestEnvironment();
        env.Files.AddFile("UserTemp", "a.tmp", 100, Old)
            .AddFile("UserTemp", "sub\\b.tmp", 200, Old)
            .AddFile("UserTemp", "recent.tmp", 999, Fresh)
            .AddFile("UserTemp", "setup\\old.dat", 50, Old)
            .AddFile("UserTemp", "setup\\running.dat", 60, Fresh);
        return env;
    }

    [Fact]
    public async Task Temp_scan_sums_only_files_older_than_the_rule_age_and_keeps_active_folders()
    {
        var env = TempEnv();
        var module = new TempCleanupModule(() => Rules(TempRule()));

        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);

        var item = Assert.Single(scan.Items);
        Assert.Equal("temp.user", item.TargetId);
        Assert.Equal(2, item.ItemCount);
        Assert.Equal(300, item.EstimatedBytes); // a.tmp + sub\b.tmp. recent.tmp와 최근 파일이 든 setup 폴더는 남는다.
        Assert.Equal(2, item.Current!.FileCount);
        Assert.True(item.DefaultSelected);
        Assert.Contains(FileCleanupModuleBase.IrreversibleBadge, item.Badges);
        Assert.Equal(RollbackKind.None, item.Rollback);
        Assert.Equal(ScanStatus.Completed, scan.Status);
    }

    [Fact]
    public async Task Temp_apply_deletes_eligible_files_and_reports_counts()
    {
        var env = TempEnv();
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var (_, plan) = await PlanAsync(module, env, "temp.user");

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.True(outcome.Success);
        Assert.Equal(2, outcome.ProcessedCount);
        Assert.Equal(300, outcome.FreedBytesEstimate);
        Assert.Equal(0, outcome.SkippedCount);
        Assert.False(env.Files.Exists("UserTemp", "a.tmp"));
        Assert.False(env.Files.Exists("UserTemp", "sub\\b.tmp"));
        Assert.True(env.Files.Exists("UserTemp", "recent.tmp"));
        Assert.True(env.Files.Exists("UserTemp", "setup\\old.dat"));
        Assert.True(env.Files.Exists("UserTemp", "setup\\running.dat"));
        Assert.False(plan.RequiresElevation);
        Assert.Equal(RestorePointRequirement.None, plan.RestorePoint);
    }

    [Fact]
    public async Task Locked_files_are_skipped_and_counted_while_the_rest_are_deleted()
    {
        var env = TempEnv();
        env.Files.Lock("UserTemp", "a.tmp").DenyAccess("UserTemp", "sub\\b.tmp");
        env.Files.AddFile("UserTemp", "c.tmp", 7, Old);
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var (_, plan) = await PlanAsync(module, env, "temp.user");

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.True(outcome.Success);
        Assert.Equal(1, outcome.ProcessedCount);
        Assert.Equal(2, outcome.SkippedCount);
        Assert.Equal(300, outcome.SkippedBytes);
        Assert.Equal(7, outcome.FreedBytesEstimate);
        Assert.True(env.Files.Exists("UserTemp", "a.tmp"));
        Assert.Contains(env.Log.Entries, e => e.EventId == "cleanup.locked");
    }

    [Fact]
    public async Task Apply_fails_with_locked_when_nothing_could_be_deleted()
    {
        var env = new ModuleTestEnvironment();
        env.Files.AddFile("UserTemp", "a.tmp", 100, Old).Lock("UserTemp", "a.tmp");
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var (_, plan) = await PlanAsync(module, env, "temp.user");

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.Locked, outcome.Error!.Code);
        Assert.Equal(1, outcome.SkippedCount);
    }

    [Fact]
    public async Task File_changed_after_scan_is_protected_by_the_age_recheck()
    {
        var env = TempEnv();
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var (_, plan) = await PlanAsync(module, env, "temp.user");
        env.Files.Touch("UserTemp", "a.tmp", Fresh); // 스캔 뒤 앱이 파일을 갱신했다.

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.Equal(1, outcome.ProcessedCount);
        Assert.True(env.Files.Exists("UserTemp", "a.tmp"));
    }

    // ---- 재분석 지점 · 하드 링크 · 허용 루트 ----

    [Fact]
    public async Task Reparse_points_hard_links_and_dotdot_paths_are_never_deleted()
    {
        var env = new ModuleTestEnvironment();
        env.Files.AddFile("UserTemp", "ok.tmp", 10, Old)
            .AddReparsePoint("UserTemp", "junction", Old)
            .AddFile("UserTemp", "junction\\inside.tmp", 500, Old)
            .AddReparsePoint("UserTemp", "link.tmp", Old)
            .AddFile("UserTemp", "hard.tmp", 20, Old).SetHardLinks("UserTemp", "hard.tmp", 2)
            .AddFile("UserTemp", "..\\escape.tmp", 30, Old);
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var (scan, plan) = await PlanAsync(module, env, "temp.user");

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.Equal(1, outcome.ProcessedCount);
        Assert.Equal(3, scan.Coverage.SkippedPathCount); // junction, junction\inside.tmp, link.tmp
        Assert.True(env.Files.Exists("UserTemp", "junction\\inside.tmp"));
        Assert.True(env.Files.Exists("UserTemp", "link.tmp"));
        Assert.True(env.Files.Exists("UserTemp", "hard.tmp"));
        Assert.True(env.Files.Exists("UserTemp", "..\\escape.tmp"));
        Assert.Equal(["delete:UserTemp:ok.tmp"], env.Files.WriteLog);
    }

    [Fact]
    public async Task Forged_targets_outside_the_scanned_rules_are_refused_and_delete_nothing()
    {
        var env = TempEnv();
        env.Files.AddFile("WindowsTemp", "sys.tmp", 5, Old);
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var (_, plan) = await PlanAsync(module, env, "temp.user");
        var real = Assert.Single(plan.Changes);

        var forged = new[]
        {
            real with { Target = real.Target with { Key = "WindowsTemp" } },                   // 허용 루트 바꿔치기(시스템 범위)
            real with { Target = real.Target with { ValueName = "temp.system" } },             // 정의에 없는 규칙
            real with { Target = real.Target with { Key = "LocalAppData" } },                  // 규칙의 루트와 다름
            real with { Target = real.Target with { View = "Default" } },                      // 없는 프로필
            real with { Scope = ChangeScope.Machine },
            real with { ModuleId = "F-05" },
        };

        foreach (var change in forged)
        {
            var outcome = await ApplyAsync(module, env, change);
            Assert.False(outcome.Success);
            Assert.Equal(ErrorCodes.NotPermittedInHost, outcome.Error!.Code);
        }

        var elevated = new ModuleTestEnvironment { Host = HostKind.Elevated };
        Assert.Equal(ErrorCodes.NotPermittedInHost, (await ApplyAsync(module, elevated, real)).Error!.Code);
        Assert.Empty(env.Files.WriteLog);
        Assert.True(env.Files.Exists("WindowsTemp", "sys.tmp"));
    }

    [Fact]
    public void Rule_sets_with_roots_outside_the_allowed_list_or_wrong_scope_are_rejected_by_the_catalog()
    {
        var before = CleanupRuleCatalog.Current;
        var outside = Rule("evil", "F-02", "SystemRoot", [""], new RuleFilters(24));
        var machineRootInUserRule = Rule("evil2", "F-02", "WindowsTemp", [""], new RuleFilters(24));
        var personal = Rule("evil3", "F-02", "LocalAppData", ["Documents"], new RuleFilters(24));

        Assert.NotEmpty(CleanupRuleCatalog.Use(Rules(outside)));
        Assert.NotEmpty(CleanupRuleCatalog.Use(Rules(machineRootInUserRule)));
        Assert.NotEmpty(CleanupRuleCatalog.Use(Rules(personal)));
        Assert.Same(before, CleanupRuleCatalog.Current);
    }

    [Fact]
    public async Task Machine_scope_rules_are_not_offered_to_the_scheduled_host()
    {
        var env = new ModuleTestEnvironment { Host = HostKind.Scheduled };
        env.Files.AddFile("WindowsTemp", "sys.tmp", 5, Old);
        var machine = Rule("temp.system", "F-02", "WindowsTemp", [""], new RuleFilters(168), scope: "machine");
        var module = new TempCleanupModule(() => Rules(machine));

        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);

        Assert.Empty(scan.Items);
    }

    // ---- F-02 썸네일 · WER ----

    [Fact]
    public async Task Thumbnail_cache_touches_only_thumbcache_files_and_not_iconcache()
    {
        var env = new ModuleTestEnvironment();
        env.Files.AddFile("ExplorerCache", "thumbcache_256.db", 4000, Fresh)
            .AddFile("ExplorerCache", "thumbcache_idx.db", 100, Fresh)
            .AddFile("ExplorerCache", "iconcache_256.db", 900, Old)
            .AddFile("ExplorerCache", "other.txt", 1, Old)
            .AddFile("ExplorerCache", "nested\\thumbcache_x.db", 2, Old);
        var module = new TempCleanupModule(() => Rules(ThumbRule()));
        var (scan, plan) = await PlanAsync(module, env, "explorer.thumbcache");

        var item = Assert.Single(scan.Items);
        Assert.False(item.DefaultSelected);
        Assert.Equal(4100, item.EstimatedBytes);

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.Equal(2, outcome.ProcessedCount);
        Assert.True(env.Files.Exists("ExplorerCache", "iconcache_256.db"));
        Assert.True(env.Files.Exists("ExplorerCache", "other.txt"));
        Assert.True(env.Files.Exists("ExplorerCache", "nested\\thumbcache_x.db"));
    }

    [Fact]
    public async Task Wer_reports_older_than_a_day_are_removed()
    {
        var env = new ModuleTestEnvironment();
        env.Files.AddFile("WerUser", "ReportArchive\\Report1\\Report.wer", 3000, Old)
            .AddFile("WerUser", "ReportQueue\\Report2\\Report.wer", 2000, Old)
            .AddFile("WerUser", "ReportQueue\\Report3\\Report.wer", 1000, Fresh);
        var module = new TempCleanupModule(() => Rules(WerRule()));
        var (scan, plan) = await PlanAsync(module, env, "wer.user");

        Assert.Equal(5000, Assert.Single(scan.Items).EstimatedBytes);

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.Equal(5000, outcome.FreedBytesEstimate);
        Assert.True(env.Files.Exists("WerUser", "ReportQueue\\Report3\\Report.wer"));
    }

    // ---- F-05 브라우저 캐시 ----

    private static ModuleTestEnvironment BrowserEnv()
    {
        var env = new ModuleTestEnvironment();
        const string ud = "Google\\Chrome\\User Data";
        env.Files.AddFile("LocalAppData", ud + "\\Local State", 10, Fresh)
            .AddFile("LocalAppData", ud + "\\Default\\Cache\\Cache_Data\\f_001", 1000, Fresh)
            .AddFile("LocalAppData", ud + "\\Default\\Code Cache\\js\\a", 500, Fresh)
            .AddFile("LocalAppData", ud + "\\Default\\Network\\Cookies", 77, Old)
            .AddFile("LocalAppData", ud + "\\Default\\History", 88, Old)
            .AddFile("LocalAppData", ud + "\\Default\\Login Data", 99, Old)
            .AddFile("LocalAppData", ud + "\\Profile 1\\GPUCache\\data_0", 300, Fresh)
            .AddFile("LocalAppData", ud + "\\Guest Profile\\Cache\\Cache_Data\\x", 5, Old)
            .AddFile("LocalAppData", "Mozilla\\Firefox\\Profiles\\abcd.default\\cache2\\entries\\e1", 400, Fresh)
            .AddFile("LocalAppData", "Mozilla\\Firefox\\Profiles\\abcd.default\\cookies.sqlite", 66, Old)
            .AddFile("LocalAppData", "Mozilla\\Firefox\\Profiles\\abcd.default\\places.sqlite", 55, Old);
        return env;
    }

    [Fact]
    public async Task Browser_scan_lists_one_item_per_detected_profile_and_never_selects_personal_data()
    {
        var env = BrowserEnv();
        var module = new BrowserCacheModule(() => Rules(ChromeRule(), FirefoxRule()));

        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);

        Assert.Equal(["browser.chrome.cache:Default", "browser.chrome.cache:Profile 1", "browser.firefox.cache:abcd.default"],
            scan.Items.Select(i => i.TargetId).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(1500, scan.Items.Single(i => i.TargetId == "browser.chrome.cache:Default").EstimatedBytes);
        Assert.Equal(300, scan.Items.Single(i => i.TargetId == "browser.chrome.cache:Profile 1").EstimatedBytes);
        Assert.Equal(400, scan.Items.Single(i => i.TargetId == "browser.firefox.cache:abcd.default").EstimatedBytes);

        var (_, plan) = await PlanAsync(module, env, scan.Items.Select(i => i.TargetId).ToArray());
        foreach (var change in plan.Changes)
            Assert.True((await ApplyAsync(module, env, change)).Success);

        Assert.True(env.Files.Exists("LocalAppData", "Google\\Chrome\\User Data\\Default\\Network\\Cookies"));
        Assert.True(env.Files.Exists("LocalAppData", "Google\\Chrome\\User Data\\Default\\History"));
        Assert.True(env.Files.Exists("LocalAppData", "Google\\Chrome\\User Data\\Default\\Login Data"));
        Assert.True(env.Files.Exists("LocalAppData", "Google\\Chrome\\User Data\\Local State"));
        Assert.True(env.Files.Exists("LocalAppData", "Google\\Chrome\\User Data\\Guest Profile\\Cache\\Cache_Data\\x"));
        Assert.True(env.Files.Exists("LocalAppData", "Mozilla\\Firefox\\Profiles\\abcd.default\\cookies.sqlite"));
        Assert.True(env.Files.Exists("LocalAppData", "Mozilla\\Firefox\\Profiles\\abcd.default\\places.sqlite"));
        Assert.False(env.Files.Exists("LocalAppData", "Google\\Chrome\\User Data\\Default\\Cache\\Cache_Data\\f_001"));
        Assert.False(env.Files.Exists("LocalAppData", "Mozilla\\Firefox\\Profiles\\abcd.default\\cache2\\entries\\e1"));
    }

    [Fact]
    public async Task Browser_not_installed_produces_no_item()
    {
        var env = new ModuleTestEnvironment();
        var module = new BrowserCacheModule(() => Rules(ChromeRule(), FirefoxRule()));

        Assert.Empty((await module.ScanAsync(env.CreateScanContext(), Ct)).Items);
    }

    [Fact]
    public async Task Running_browser_is_reported_as_skipped_in_scan_and_plan_and_nothing_is_deleted()
    {
        var env = BrowserEnv();
        env.Inspectors.RunningImages.Add("chrome.exe");
        var module = new BrowserCacheModule(() => Rules(ChromeRule(), FirefoxRule()));

        var (scan, plan) = await PlanAsync(module, env, "browser.chrome.cache:Default", "browser.firefox.cache:abcd.default");

        Assert.All(scan.Items.Where(i => i.TargetId.StartsWith("browser.chrome", StringComparison.Ordinal)),
            i =>
            {
                Assert.Contains(FileCleanupModuleBase.AppRunningBadge, i.Badges);
                Assert.False(i.DefaultSelected);
            });
        Assert.DoesNotContain(FileCleanupModuleBase.AppRunningBadge, scan.Items.Single(i => i.TargetId.StartsWith("browser.firefox", StringComparison.Ordinal)).Badges);
        var excluded = Assert.Single(plan.Excluded);
        Assert.Equal("browser.chrome.cache:Default", excluded.TargetId);
        Assert.Equal(FileCleanupModuleBase.SkippedAppRunning, excluded.ReasonCode);
        Assert.Equal("browser.firefox.cache", Assert.Single(plan.Changes).Target.ValueName);
        Assert.Empty(env.Files.WriteLog);
    }

    [Fact]
    public async Task Browser_started_after_preview_is_caught_at_apply_time()
    {
        var env = BrowserEnv();
        var module = new BrowserCacheModule(() => Rules(ChromeRule()));
        var (_, plan) = await PlanAsync(module, env, "browser.chrome.cache:Default");
        env.Inspectors.RunningImages.Add("chrome.exe");

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.False(outcome.Success);
        Assert.Equal(ErrorCodes.Precondition, outcome.Error!.Code);
        Assert.Equal(2, outcome.SkippedCount);
        Assert.Equal(0, outcome.ProcessedCount);
        Assert.Empty(env.Files.WriteLog);
    }

    [Fact]
    public async Task Chromium_lockfile_marks_the_browser_as_running()
    {
        var env = BrowserEnv();
        env.Files.AddFile("LocalAppData", "Google\\Chrome\\User Data\\lockfile", 0, Fresh);
        var module = new BrowserCacheModule(() => Rules(ChromeRule()));

        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);

        Assert.All(scan.Items, i => Assert.Contains(FileCleanupModuleBase.AppRunningBadge, i.Badges));
    }

    // ---- F-04 휴지통 ----

    private static ModuleTestEnvironment BinEnv()
    {
        var env = new ModuleTestEnvironment();
        env.Files.AddFile("RecycleBin", "$IOLD1.txt", 100, Old).AddFile("RecycleBin", "$ROLD1.txt", 5000, Old)
            .AddFile("RecycleBin", "$IOLD2", 100, Old).AddFile("RecycleBin", "$ROLD2\\a.bin", 700, Old).AddFile("RecycleBin", "$ROLD2\\sub\\b.bin", 300, Old)
            .AddFile("RecycleBin", "$INEW1.txt", 100, Now.AddDays(-2)).AddFile("RecycleBin", "$RNEW1.txt", 9000, Now.AddDays(-40));
        return env;
    }

    [Fact]
    public async Task Recycle_bin_scan_separates_expired_from_all_and_deletes_pairs()
    {
        var env = BinEnv();
        var module = new RecycleBinModule();

        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);

        var expired = scan.Items.Single(i => i.TargetId == "recyclebin.expired");
        var all = scan.Items.Single(i => i.TargetId == "recyclebin.all");
        Assert.Equal(5, expired.ItemCount); // $IOLD1·$ROLD1·$IOLD2·a.bin·b.bin
        Assert.Equal(100 + 5000 + 100 + 700 + 300, expired.EstimatedBytes);
        Assert.Equal(7, all.ItemCount);
        Assert.True(expired.DefaultSelected);
        Assert.False(all.DefaultSelected);
        Assert.Equal(RiskLevel.Medium, all.Risk);

        var (_, plan) = await PlanAsync(module, env, "recyclebin.expired");
        var change = Assert.Single(plan.Changes);
        Assert.Equal("7", change.Parameters[FileCleanupModuleBase.MinAgeParameter]);

        var outcome = await ApplyAsync(module, env, change);

        Assert.Equal(5, outcome.ProcessedCount);
        Assert.False(env.Files.Exists("RecycleBin", "$IOLD1.txt"));
        Assert.False(env.Files.Exists("RecycleBin", "$ROLD2\\sub\\b.bin"));
        Assert.True(env.Files.Exists("RecycleBin", "$INEW1.txt"));
        Assert.True(env.Files.Exists("RecycleBin", "$RNEW1.txt"));
    }

    [Fact]
    public async Task Recycle_bin_all_empties_everything_and_marker_is_kept_when_original_is_locked()
    {
        var env = BinEnv();
        env.Files.Lock("RecycleBin", "$ROLD1.txt");
        var module = new RecycleBinModule();
        var (_, plan) = await PlanAsync(module, env, "recyclebin.all");

        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.True(outcome.Success);
        Assert.Equal(2, outcome.SkippedCount); // 잠긴 $ROLD1.txt와 그 표식 $IOLD1.txt
        Assert.True(env.Files.Exists("RecycleBin", "$IOLD1.txt"));
        Assert.True(env.Files.Exists("RecycleBin", "$ROLD1.txt"));
        Assert.False(env.Files.Exists("RecycleBin", "$INEW1.txt"));
        Assert.False(env.Files.Exists("RecycleBin", "$RNEW1.txt"));
    }

    [Fact]
    public async Task Recycle_bin_honors_the_configured_min_age()
    {
        var env = BinEnv();
        var module = new RecycleBinModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);
        var preview = env.CreatePreviewContext();
        var ctx = new PreviewContext { Policy = preview.Policy, Settings = new UserSettings([], 1), Clock = preview.Clock };

        var plan = await module.PreviewAsync(scan, new Selection(["recyclebin.expired"], new Dictionary<string, string>(), SelectionSource.Manual), ctx, Ct);
        var outcome = await ApplyAsync(module, env, Assert.Single(plan.Changes));

        Assert.Equal(7, outcome.ProcessedCount); // 2일 전 항목도 1일 기준으로는 경과분
        Assert.Empty(env.Files.Snapshot());
    }

    // ---- 공통 ----

    [Fact]
    public async Task Verify_matches_after_apply_and_rollback_is_not_available()
    {
        var env = TempEnv();
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var (_, plan) = await PlanAsync(module, env, "temp.user");
        var change = Assert.Single(plan.Changes);
        var before = await module.CaptureAsync(change, env.CreateMutationContext(), Ct);
        Assert.Equal(2, before.State.FileCount);
        Assert.Equal(300, before.State.TotalBytes);

        await ApplyAsync(module, env, change);
        var verify = await module.VerifyAsync(change, before, env.CreateMutationContext(), Ct);
        var rollback = await module.RollbackAsync(
            new RollbackRequest(new RollbackToken("s-1", change.ItemId, "F-02", ChangeScope.User, TargetKeys.Of(change.Target), before.Sha256,
                RollbackKind.None, FixedClock.DefaultNow), before, null, ConflictResolution.StopOnConflict, "r-1"),
            env.CreateMutationContext(), Ct);

        Assert.Equal(VerifyStatus.Matched, verify.Status);
        Assert.Equal(RollbackStatus.NotRollbackable, rollback.Status);
    }

    [Fact]
    public async Task Preview_excludes_items_denied_by_policy()
    {
        var env = TempEnv();
        var module = new TempCleanupModule(() => Rules(TempRule()));
        var scan = await module.ScanAsync(env.CreateScanContext(), Ct);
        var denied = new PreviewContext
        {
            Policy = new PolicyContext
            {
                Evaluator = new DenyAll(),
                ManagedPc = new ManagedPcState(false),
                Edition = new EditionInfo("Pro", false, false),
            },
            Settings = new UserSettings([], 7),
            Clock = env.Clock,
        };

        var plan = await module.PreviewAsync(scan, new Selection(["temp.user"], new Dictionary<string, string>(), SelectionSource.Manual), denied, Ct);

        Assert.Empty(plan.Changes);
        Assert.Equal("L4.UserExclusion", Assert.Single(plan.Excluded).ReasonCode);
    }

    [Fact]
    public void Descriptors_are_valid_and_only_the_temp_module_also_runs_system_scope_in_the_elevated_host()
    {
        foreach (FileCleanupModuleBase module in new FileCleanupModuleBase[] { new TempCleanupModule(), new RecycleBinModule(), new BrowserCacheModule() })
        {
            var isTemp = module is TempCleanupModule;
            Assert.Null(module.Descriptor.Validate());
            Assert.Equal(isTemp ? ScopeSupport.Both : ScopeSupport.User, module.Descriptor.Scopes);
            Assert.Equal(RollbackKind.None, module.Descriptor.Rollback);
            Assert.Equal(isTemp, module.Descriptor.IsAllowedOn(HostKind.Elevated));
        }
    }

    private sealed class DenyAll : IPolicyEvaluator
    {
        public PolicyVerdict Evaluate(TargetRef target, ChangeScope scope, RiskLevel risk) => new(PolicyDecision.Denied, "L4.UserExclusion");
    }
}
