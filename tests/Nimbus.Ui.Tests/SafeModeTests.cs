using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>크래시 루프 안전 모드: 3회 연속 비정상 종료 뒤 다음 실행은 적용을 끄고 인포바를 띄운다.</summary>
public sealed class SafeModeTests : IDisposable
{
    private static readonly System.Resources.ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _path = Path.Combine(Path.GetTempPath(), "nimbus-startlog-" + Guid.NewGuid().ToString("N") + ".json");
    private DateTimeOffset _now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }

    private CrashLoopGuard Guard() => new(_path, () => _now);

    private void Crash(int times)
    {
        for (int i = 0; i < times; i++)
        {
            Guard().BeginSession(); // 안정·정상 종료 표시 없이 끝남 = 비정상 종료
            _now = _now.AddSeconds(5);
        }
    }

    private static ShellViewModel Shell(CrashLoopGuard guard, SafeModeState? state = null) =>
        new(new LocalizationService(Resources, LocalizationService.English), new NoopThemeApplier(),
            new MemorySettingsStore { Current = new UserSettings { OnboardingCompleted = true } },
            crashGuard: guard, safeModeState: state);

    [Fact]
    public void Three_abnormal_exits_start_the_shell_in_safe_mode()
    {
        Crash(3);
        var state = new SafeModeState();

        ShellViewModel shell = Shell(Guard(), state);

        Assert.True(shell.IsSafeMode);
        Assert.True(state.IsActive);
        Assert.False(shell.ScanFlow.ApplyCommand.CanExecute(null));
        Assert.True(shell.ScanFlow.ApplyBlocked);
        Assert.True(shell.Cleanup.ApplyBlocked);
        Assert.True(shell.IsInfoBarVisible);
        Assert.Contains("safe mode", shell.InfoBarMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Two_abnormal_exits_are_not_a_crash_loop()
    {
        Crash(2);
        Assert.False(Shell(Guard()).IsSafeMode);
    }

    [Fact]
    public void A_stable_or_clean_session_resets_the_count()
    {
        Crash(2);
        var guard = Guard();
        guard.BeginSession();
        guard.MarkStable();
        Crash(2);

        Assert.False(Shell(Guard()).IsSafeMode);
    }

    [Fact]
    public void Old_abnormal_exits_outside_the_window_do_not_count()
    {
        Crash(3);
        _now = _now.Add(CrashLoopGuard.Window).AddMinutes(1);

        Assert.False(Guard().BeginSession());
    }

    [Fact]
    public void Corrupt_log_does_not_trigger_safe_mode()
    {
        File.WriteAllText(_path, "{ broken");
        Assert.False(Shell(Guard()).IsSafeMode);
    }

    [Fact]
    public void Normal_start_keeps_apply_enabled_state_default()
    {
        ShellViewModel shell = Shell(Guard());
        Assert.False(shell.IsSafeMode);
        Assert.False(shell.ScanFlow.ApplyBlocked);
    }
}
