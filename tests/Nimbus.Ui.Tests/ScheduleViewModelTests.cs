using System.Resources;
using System.Text.RegularExpressions;
using Nimbus.Core.Contracts;
using Nimbus.Core.Licensing;
using Nimbus.Core.Scheduling;
using Nimbus.Scheduled;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>S-12 예약 설정: 대상 선택 제한, 상승 등록 경로, 상태 인포바, 마지막 실행 문구, 라이선스 안내 1회, 업셀 문구 부재.</summary>
public sealed class ScheduleViewModelTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-schedvm-" + Guid.NewGuid().ToString("N"));

    public ScheduleViewModelTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static LocalizationService English() => new(Resources, LocalizationService.English);

    private static readonly ScheduleTarget UserTemp = new("temp.user", "User temp files", true, false, true);
    private static readonly ScheduleTarget MachineTemp = new("temp.machine", "System temp files", true, true, false);
    private static readonly ScheduleTarget Medium = new("recycle.all", "Recycle Bin", false, false, false);

    private sealed class FakeService : IScheduleService
    {
        public ScheduleStatus Status { get; set; } = new(new SchedulerSettings(), new SchedulerState(), new ScheduleCheckResult(ScheduleHealth.NotConfigured, false, false));
        public IReadOnlyList<ScheduleTarget> Targets { get; set; } = [];
        public List<(SchedulerSettings Settings, bool Machine)> Saves { get; } = [];

        public Task<ScheduleStatus> CheckAsync(CancellationToken ct) => Task.FromResult(Status);

        public Task<IReadOnlyList<ScheduleTarget>> LoadTargetsAsync(CancellationToken ct) => Task.FromResult(Targets);

        public Task<ScheduleRegistrationResult> SaveAsync(SchedulerSettings settings, bool includesMachineScope, CancellationToken ct)
        {
            Saves.Add((settings, includesMachineScope));
            return Task.FromResult(ScheduleRegistrationResult.Registered);
        }
    }

    private static ScheduleViewModel Create(IScheduleService service, Action? openResult = null, Action? openSelf = null) =>
        new(English(), service, openResult ?? (() => { }), openSelf ?? (() => { }), () => new DateTime(2026, 12, 13, 10, 0, 0));

    // ---- 대상 항목 ----

    [Fact]
    public async Task Medium_risk_item_cannot_be_selected_and_is_marked_not_a_target()
    {
        var service = new FakeService { Targets = [UserTemp, Medium] };
        var vm = Create(service);
        await vm.LoadAsync();

        ScheduleTargetViewModel medium = vm.Targets.Single(t => t.TargetId == Medium.TargetId);
        medium.IsSelected = true;

        Assert.False(medium.IsSelected);
        Assert.False(medium.IsSelectable);
        Assert.True(medium.IsNotTarget);
        Assert.Equal(["temp.user"], vm.Targets.Where(t => t.IsSelected).Select(t => t.TargetId));

        await vm.SaveAsync();
        Assert.Equal(["temp.user"], service.Saves.Single().Settings.Items);
    }

    [Fact]
    public async Task Save_is_blocked_until_at_least_one_item_is_selected()
    {
        var vm = Create(new FakeService { Targets = [UserTemp, MachineTemp] });
        await vm.LoadAsync();
        vm.Targets.Single(t => t.TargetId == UserTemp.TargetId).IsSelected = false;

        Assert.False(vm.CanSave);
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    // ---- 상승 등록 경로 ----

    [Fact]
    public async Task Machine_scope_is_requested_only_when_a_shield_item_is_selected()
    {
        var service = new FakeService { Targets = [UserTemp, MachineTemp] };
        var vm = Create(service);
        await vm.LoadAsync();

        await vm.SaveAsync();
        Assert.False(service.Saves[0].Machine);
        Assert.False(vm.ShowUacNote);

        vm.Targets.Single(t => t.TargetId == MachineTemp.TargetId).IsSelected = true;
        Assert.True(vm.ShowUacNote);
        await vm.SaveAsync();
        Assert.True(service.Saves[1].Machine);
        Assert.Contains("temp.machine", service.Saves[1].Settings.Items);
    }

    [Fact]
    public async Task Real_registration_uses_the_elevated_registrar_only_for_machine_scope()
    {
        var tasks = new FakeTaskScheduler();
        var elevated = new FakeElevated();
        var service = CreateRealService(tasks, elevated, LicenseEdition.Pro, [UserTemp, MachineTemp]);
        var vm = Create(service);
        await vm.LoadAsync();

        await vm.SaveAsync(); // 사용자 범위 항목만
        Assert.Empty(elevated.Calls);
        Assert.Equal([ScheduledCleanupTask.TaskPath], tasks.Paths);

        vm.Targets.Single(t => t.TargetId == MachineTemp.TargetId).IsSelected = true;
        await vm.SaveAsync(); // 시스템 범위 항목 포함
        Assert.Single(elevated.Calls);
    }

    // ---- 상태 인포바 ----

    [Fact]
    public async Task External_change_shows_a_notice_with_a_re_register_button_that_registers_the_stored_settings()
    {
        var service = new FakeService
        {
            Targets = [UserTemp],
            Status = new ScheduleStatus(
                new SchedulerSettings { Items = ["temp.user"], MachineScope = true },
                new SchedulerState(),
                new ScheduleCheckResult(ScheduleHealth.ExternalChange, false, false)),
        };
        var vm = Create(service);
        await vm.LoadAsync();

        ScheduleNotice notice = Assert.Single(vm.Notices);
        Assert.Equal(ScheduleNoticeKind.ExternalChange, notice.Kind);
        Assert.True(notice.HasAction);
        Assert.Equal("Register again", notice.ActionText);

        await vm.ReRegisterAsync();
        (SchedulerSettings settings, bool machine) = Assert.Single(service.Saves);
        Assert.Equal(["temp.user"], settings.Items);
        Assert.True(machine);
    }

    [Fact]
    public async Task Three_skips_in_a_row_show_the_conditions_notice_and_opening_it_goes_to_the_page()
    {
        int opened = 0;
        var service = new FakeService
        {
            Status = new ScheduleStatus(
                new SchedulerSettings(),
                new SchedulerState { ConsecutiveSkips = 3, LastSkipReason = SkipReason.OnBattery },
                new ScheduleCheckResult(ScheduleHealth.InSync, true, false)),
        };
        var vm = Create(service, openSelf: () => opened++);
        await vm.CheckAsync();

        ScheduleNotice notice = Assert.Single(vm.Notices);
        Assert.Equal(ScheduleNoticeKind.RepeatedSkips, notice.Kind);
        Assert.Contains("on battery", notice.Text);
        notice.ActionCommand!.Execute(null);
        Assert.Equal(1, opened);
        Assert.True(vm.AreConditionsHighlighted);
    }

    [Fact]
    public async Task Integrity_failure_shows_the_fixed_message_without_a_button()
    {
        var service = new FakeService
        {
            Status = new ScheduleStatus(
                new SchedulerSettings(),
                new SchedulerState { LastOutcome = ScheduledOutcome.IntegrityFailed, LastRunAt = DateTimeOffset.UtcNow },
                new ScheduleCheckResult(ScheduleHealth.InSync, false, false)),
        };
        var vm = Create(service);
        await vm.CheckAsync();

        ScheduleNotice notice = Assert.Single(vm.Notices);
        Assert.Equal("Scheduled cleanup could not run (file integrity).", notice.Text);
        Assert.False(notice.HasAction);
    }

    [Fact]
    public async Task Without_any_run_the_header_says_it_has_not_run_yet()
    {
        var vm = Create(new FakeService());
        await vm.CheckAsync();

        Assert.Equal("It has not run yet.", vm.LastRunText);
        Assert.False(vm.HasLastRun);
    }

    [Fact]
    public async Task A_completed_run_shows_the_freed_size_and_the_result_button()
    {
        var service = new FakeService
        {
            Status = new ScheduleStatus(
                new SchedulerSettings(),
                new SchedulerState { LastRunAt = DateTimeOffset.UtcNow, LastOutcome = ScheduledOutcome.Completed, LastFreedBytes = 800L << 20 },
                new ScheduleCheckResult(ScheduleHealth.InSync, false, false)),
        };
        var vm = Create(service);
        await vm.CheckAsync();

        Assert.Contains("800 MB freed", vm.LastRunText);
        Assert.True(vm.HasLastRun);
    }

    // ---- 라이선스 안내 1회 ----

    [Fact]
    public async Task License_pause_notice_appears_once_and_not_on_the_next_app_start()
    {
        var tasks = new FakeTaskScheduler();
        var elevated = new FakeElevated();

        // Pro로 등록한 뒤 라이선스가 사라진 상황.
        var pro = CreateRealService(tasks, elevated, LicenseEdition.Pro, [UserTemp]);
        var first = Create(pro);
        await first.LoadAsync();
        await first.SaveAsync();

        var free = CreateRealService(tasks, elevated, LicenseEdition.Free, [UserTemp]);
        var session1 = Create(free);
        await session1.CheckAsync();
        Assert.Contains(session1.Notices, n => n.Kind == ScheduleNoticeKind.LicensePaused);
        Assert.False(session1.IsEditable);
        Assert.False(tasks.IsEnabled(ScheduledCleanupTask.TaskPath)); // 지우지 않고 사용 안 함으로만 바꿨다

        // 같은 세션에서 화면을 다시 열어도 안내는 유지된다.
        await session1.LoadAsync();
        Assert.Contains(session1.Notices, n => n.Kind == ScheduleNoticeKind.LicensePaused);

        // 다음 앱 시작(새 뷰모델)에서는 다시 보이지 않는다.
        var session2 = Create(CreateRealService(tasks, elevated, LicenseEdition.Free, [UserTemp]));
        await session2.CheckAsync();
        Assert.DoesNotContain(session2.Notices, n => n.Kind == ScheduleNoticeKind.LicensePaused);
    }

    // ---- 업셀·가격 문구 ----

    [Fact]
    public void Schedule_resources_have_no_price_or_upsell_wording()
    {
        var forbidden = new Regex(
            @"원\b|₩|\$\s*\d|\d[\d,]*\s*원|연\s*\d|평생|구독|결제|할인|업그레이드|가격|upgrade|price|pricing|subscribe|subscription|purchase|lifetime|discount|per\s+year|\bbuy\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        foreach (var culture in new[] { LocalizationService.Korean, LocalizationService.English })
        {
            var loc = new LocalizationService(Resources, culture);
            foreach (string key in ScheduleKeys())
            {
                string text = loc[key];
                Assert.False(forbidden.IsMatch(text), $"{culture.Name}/{key}: 가격·업셀 표현 '{text}'");
            }
        }
    }

    private static IEnumerable<string> ScheduleKeys()
    {
        // 리소스 파일에서 Schedule_* 키와 Nav_Schedule만 골라 검사한다(키 목록을 코드에 복제하지 않는다).
        string resx = FindResx();
        foreach (Match m in Regex.Matches(File.ReadAllText(resx), "<data name=\"((?:Schedule_[A-Za-z0-9_]+)|Nav_Schedule)\""))
            yield return m.Groups[1].Value;
    }

    private static string FindResx()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            string candidate = Path.Combine(dir, "src", "Nimbus.Ui", "Resources", "Strings.resx");
            if (File.Exists(candidate))
                return candidate;
            dir = Path.GetDirectoryName(dir);
        }
        throw new FileNotFoundException("Strings.resx를 찾지 못했다.");
    }

    // ---- 실제 서비스 조립 ----

    private sealed class FakeElevated : IElevatedScheduleRegistrar
    {
        public List<RegisterScheduledCleanupPayload> Calls { get; } = [];

        public Task<bool> RegisterAsync(RegisterScheduledCleanupPayload payload, CancellationToken ct)
        {
            Calls.Add(payload);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeLicense(LicenseEdition edition) : ILicenseProvider
    {
        public Task<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LicenseStatus(edition, LicenseSource.Local, null));

        public Task<bool> IsFeatureAllowedAsync(string featureKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(edition == LicenseEdition.Pro);
    }

    private sealed class FixedTargets(IReadOnlyList<ScheduleTarget> targets) : IScheduleService
    {
        public ScheduleService? Inner { get; set; }

        public Task<ScheduleStatus> CheckAsync(CancellationToken ct) => Inner!.CheckAsync(ct);

        public Task<IReadOnlyList<ScheduleTarget>> LoadTargetsAsync(CancellationToken ct) => Task.FromResult(targets);

        public Task<ScheduleRegistrationResult> SaveAsync(SchedulerSettings settings, bool includesMachineScope, CancellationToken ct) =>
            Inner!.SaveAsync(settings, includesMachineScope, ct);
    }

    /// <summary>실제 ScheduledCleanupService·ScheduleService에 페이크 작업 스케줄러·상승 등록기를 끼운다. 설정·상태 파일은 같은 임시 폴더를 쓴다.</summary>
    private IScheduleService CreateRealService(
        FakeTaskScheduler tasks, FakeElevated elevated, LicenseEdition edition, IReadOnlyList<ScheduleTarget> targets)
    {
        var state = new SchedulerStateStore(Path.Combine(_dir, "scheduler-state.json"));
        var cleanup = new ScheduledCleanupService(tasks, tasks, tasks, elevated, new FakeLicense(edition), state,
            @"C:\Program Files\Nimbus\Nimbus.Scheduled.exe");
        var inner = new ScheduleService(cleanup, state, new EmptyModuleOrchestrator(), key => key, Path.Combine(_dir, "scheduler.json"));
        return new FixedTargets(targets) { Inner = inner };
    }
}
