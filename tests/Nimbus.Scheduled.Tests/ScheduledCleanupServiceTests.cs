using Nimbus.Core.Contracts;
using Nimbus.Core.Licensing;
using Nimbus.Core.Scheduling;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Scheduled.Tests;

/// <summary>F-19 작업 스케줄러 등록·외부 변경 감지·라이선스 비활성화(페이크 작업 스케줄러).</summary>
public sealed class ScheduledCleanupServiceTests : IDisposable
{
    private const string Exe = @"C:\Program Files\Nimbus\Nimbus.Scheduled.exe";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-sched-svc-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTaskScheduler _tasks = new();
    private readonly FakeElevated _elevated = new();
    private readonly FakeLicense _license = new();
    private readonly SchedulerStateStore _state;
    private readonly ScheduledCleanupService _service;

    public ScheduledCleanupServiceTests()
    {
        Directory.CreateDirectory(_dir);
        _state = new SchedulerStateStore(Path.Combine(_dir, "scheduler-state.json"));
        _service = new ScheduledCleanupService(_tasks, _tasks, _tasks, _elevated, _license, _state, Exe);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private sealed class FakeElevated : IElevatedScheduleRegistrar
    {
        public List<RegisterScheduledCleanupPayload> Calls { get; } = [];
        public bool Succeed { get; set; } = true;

        public Task<bool> RegisterAsync(RegisterScheduledCleanupPayload payload, CancellationToken ct)
        {
            Calls.Add(payload);
            return Task.FromResult(Succeed);
        }
    }

    private sealed class FakeLicense : ILicenseProvider
    {
        public LicenseEdition Edition { get; set; } = LicenseEdition.Pro;

        public Task<LicenseStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LicenseStatus(Edition, LicenseSource.Local, null));

        public Task<bool> IsFeatureAllowedAsync(string featureKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Edition == LicenseEdition.Pro);
    }

    private static SchedulerSettings Weekly(bool enabled = true) => new()
    {
        Enabled = enabled,
        Schedule = new ScheduleSpec { Frequency = ScheduleFrequency.Weekly, Hour = 2, Minute = 30, DaysOfWeek = [1, 4] },
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- 등록 ----

    [Fact]
    public async Task User_scope_registration_creates_exactly_one_task_at_the_fixed_path_with_the_required_conditions()
    {
        var result = await _service.ApplyAsync(Weekly(), includesMachineScope: false, Ct);

        Assert.Equal(ScheduleRegistrationResult.Registered, result);
        Assert.Equal([@"\Nimbus\ScheduledCleanup"], _tasks.Paths);
        Assert.Empty(_elevated.Calls);

        ScheduledTaskSnapshot snapshot = ScheduledTaskSnapshot.TryParse(_tasks.GetXml(ScheduledCleanupTask.TaskPath)!)!;
        Assert.Equal(Exe, snapshot.Command);
        Assert.True(snapshot.OnlyOnAc); // 전원 연결 시에만
        Assert.True(snapshot.RunOnlyIfIdle); // 유휴
        Assert.True(snapshot.StartWhenAvailable); // 놓친 시간 후 가능한 빨리
        Assert.Equal("PT30M", snapshot.TimeLimit); // 30분 제한
        Assert.False(snapshot.Highest); // 사용자 범위는 일반 권한
        Assert.Equal(ScheduleFrequency.Weekly, snapshot.Frequency);
        Assert.Equal("02:30", snapshot.TimeOfDay);
        Assert.Equal("1,4", snapshot.DaysOfWeek);
    }

    [Theory]
    [InlineData(ScheduleFrequency.Daily)]
    [InlineData(ScheduleFrequency.Weekly)]
    [InlineData(ScheduleFrequency.Monthly)]
    public async Task Every_frequency_round_trips_through_the_task_xml(ScheduleFrequency frequency)
    {
        var settings = new SchedulerSettings { Schedule = new ScheduleSpec { Frequency = frequency, Hour = 23, Minute = 5, DaysOfWeek = [0, 6], DayOfMonth = 15 } };

        await _service.ApplyAsync(settings, false, Ct);
        var check = await _service.CheckAsync(settings, false, Ct);

        Assert.Equal(ScheduleHealth.InSync, check.Health);
    }

    [Fact]
    public async Task Machine_scope_items_go_through_the_elevated_command_and_never_register_directly()
    {
        var result = await _service.ApplyAsync(Weekly(), includesMachineScope: true, Ct);

        Assert.Equal(ScheduleRegistrationResult.Registered, result);
        Assert.Single(_elevated.Calls);
        Assert.Equal(ScheduleFrequency.Weekly, _elevated.Calls[0].Schedule.Frequency);
        Assert.Equal([1, 4], _elevated.Calls[0].Schedule.DaysOfWeek);
        Assert.True(_elevated.Calls[0].Enabled);
        Assert.Empty(_tasks.Registered);
    }

    [Fact]
    public async Task Failed_elevation_is_reported_and_leaves_the_task_untouched()
    {
        _elevated.Succeed = false;

        var result = await _service.ApplyAsync(Weekly(), includesMachineScope: true, Ct);

        Assert.Equal(ScheduleRegistrationResult.ElevationFailed, result);
        Assert.Empty(_tasks.Registered);
    }

    [Fact]
    public async Task Invalid_schedule_is_rejected_without_touching_anything()
    {
        var bad = new SchedulerSettings { Schedule = new ScheduleSpec { Hour = 25 } };

        Assert.Equal(ScheduleRegistrationResult.InvalidSchedule, await _service.ApplyAsync(bad, false, Ct));
        Assert.Empty(_tasks.Registered);
        Assert.Empty(_elevated.Calls);
    }

    [Fact]
    public async Task Disabled_settings_register_a_disabled_task()
    {
        await _service.ApplyAsync(Weekly(enabled: false), false, Ct);

        Assert.False(_tasks.IsEnabled(ScheduledCleanupTask.TaskPath));
    }

    // ---- 외부 변경 감지 ----

    [Fact]
    public async Task Untouched_task_is_in_sync()
    {
        await _service.ApplyAsync(Weekly(), false, Ct);

        Assert.Equal(ScheduleHealth.InSync, (await _service.CheckAsync(Weekly(), false, Ct)).Health);
    }

    [Fact]
    public async Task Deleted_task_is_an_external_change()
    {
        await _service.ApplyAsync(Weekly(), false, Ct);
        _tasks.Delete(ScheduledCleanupTask.TaskPath);

        Assert.Equal(ScheduleHealth.ExternalChange, (await _service.CheckAsync(Weekly(), false, Ct)).Health);
    }

    [Theory]
    [InlineData("<ExecutionTimeLimit>PT30M</ExecutionTimeLimit>", "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit>")]
    [InlineData("<DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>", "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>")]
    [InlineData("Nimbus.Scheduled.exe", "evil.exe")]
    [InlineData("<StartWhenAvailable>true</StartWhenAvailable>", "<StartWhenAvailable>false</StartWhenAvailable>")]
    [InlineData("<Command>", "<Arguments>-x</Arguments><Command>")]
    public async Task Tampered_task_xml_is_an_external_change(string find, string replace)
    {
        await _service.ApplyAsync(Weekly(), false, Ct);
        _tasks.Tamper(ScheduledCleanupTask.TaskPath, xml => xml.Replace(find, replace));

        Assert.Equal(ScheduleHealth.ExternalChange, (await _service.CheckAsync(Weekly(), false, Ct)).Health);
    }

    [Fact]
    public async Task Unparseable_task_xml_is_an_external_change()
    {
        await _service.ApplyAsync(Weekly(), false, Ct);
        _tasks.Tamper(ScheduledCleanupTask.TaskPath, _ => "not xml");

        Assert.Equal(ScheduleHealth.ExternalChange, (await _service.CheckAsync(Weekly(), false, Ct)).Health);
    }

    [Fact]
    public async Task Changed_saved_settings_make_the_registered_task_stale()
    {
        await _service.ApplyAsync(Weekly(), false, Ct);
        var changed = Weekly() with { Schedule = Weekly().Schedule with { Hour = 5 } };

        Assert.Equal(ScheduleHealth.ExternalChange, (await _service.CheckAsync(changed, false, Ct)).Health);
    }

    [Fact]
    public async Task No_task_and_disabled_settings_means_not_configured()
    {
        Assert.Equal(ScheduleHealth.NotConfigured, (await _service.CheckAsync(Weekly(enabled: false), false, Ct)).Health);
    }

    [Fact]
    public async Task Three_consecutive_skips_raise_the_guidance_flag()
    {
        await _service.ApplyAsync(Weekly(), false, Ct);
        _state.Save(new SchedulerState { ConsecutiveSkips = 2 });
        Assert.False((await _service.CheckAsync(Weekly(), false, Ct)).RepeatedSkipNotice);

        _state.Save(new SchedulerState { ConsecutiveSkips = 3 });
        Assert.True((await _service.CheckAsync(Weekly(), false, Ct)).RepeatedSkipNotice);
    }

    // ---- 라이선스 ----

    [Fact]
    public async Task Non_pro_license_disables_the_task_without_deleting_it_and_raises_the_notice_once()
    {
        await _service.ApplyAsync(Weekly(), false, Ct);
        _license.Edition = LicenseEdition.Free;

        var first = await _service.CheckAsync(Weekly(), false, Ct);
        var second = await _service.CheckAsync(Weekly(), false, Ct);

        Assert.Equal(ScheduleHealth.LicenseDisabled, first.Health);
        Assert.True(first.ShowLicenseNotice);
        Assert.False(second.ShowLicenseNotice);
        Assert.Empty(_tasks.Deleted);
        Assert.Contains(ScheduledCleanupTask.TaskPath, _tasks.Paths);
        Assert.False(_tasks.IsEnabled(ScheduledCleanupTask.TaskPath));
        Assert.Single(_tasks.EnabledWrites);
    }

    [Fact]
    public async Task Returning_to_pro_clears_the_notice_flag_so_a_later_downgrade_notifies_again()
    {
        await _service.ApplyAsync(Weekly(), false, Ct);
        _license.Edition = LicenseEdition.Free;
        await _service.CheckAsync(Weekly(), false, Ct);
        _license.Edition = LicenseEdition.Pro;
        await _service.CheckAsync(Weekly(), false, Ct);
        _license.Edition = LicenseEdition.Free;

        Assert.True((await _service.CheckAsync(Weekly(), false, Ct)).ShowLicenseNotice);
    }

    [Fact]
    public async Task Non_pro_license_refuses_new_registration()
    {
        _license.Edition = LicenseEdition.Free;

        Assert.Equal(ScheduleRegistrationResult.LicenseRequired, await _service.ApplyAsync(Weekly(), false, Ct));
        Assert.Empty(_tasks.Registered);
    }

    [Fact]
    public async Task Always_pro_local_license_never_disables_anything()
    {
        var service = new ScheduledCleanupService(_tasks, _tasks, _tasks, _elevated, new LocalLicenseProvider(), _state, Exe);
        await service.ApplyAsync(Weekly(), false, Ct);

        var check = await service.CheckAsync(Weekly(), false, Ct);

        Assert.Equal(ScheduleHealth.InSync, check.Health);
        Assert.Empty(_tasks.EnabledWrites);
    }
}
