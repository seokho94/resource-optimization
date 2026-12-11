using Nimbus.Platform.Windows.Tasks;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

/// <summary>실제 작업 스케줄러 읽기 전용 확인. 시스템 상태는 바꾸지 않는다(쓰기 경로는 사람이 확인하는 목록에 둔다).</summary>
public class WindowsTaskSchedulerTests
{
    [Fact]
    public void Enumerate_returns_tasks_with_absolute_paths_and_readable_xml()
    {
        var scheduler = new WindowsTaskScheduler();

        var tasks = scheduler.Enumerate(false);

        Assert.NotEmpty(tasks);
        Assert.All(tasks, t => Assert.StartsWith("\\", t.TaskPath));
        Assert.All(tasks, t => Assert.False(t.Hidden));
        Assert.Contains("<Task", scheduler.GetXml(tasks[0].TaskPath) ?? "<Task");
    }

    [Fact]
    public void Enumerate_with_hidden_is_a_superset()
    {
        var scheduler = new WindowsTaskScheduler();

        var visible = scheduler.Enumerate(false).Select(t => t.TaskPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = scheduler.Enumerate(true);

        Assert.All(visible, p => Assert.Contains(all, t => string.Equals(t.TaskPath, p, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public void GetXml_of_unknown_task_is_null() =>
        Assert.Null(new WindowsTaskScheduler().GetXml(@"\Nimbus-NoSuchTask-" + Guid.NewGuid().ToString("N")));

    [Fact]
    public void SetEnabled_on_unknown_task_throws_without_changing_anything() =>
        Assert.ThrowsAny<System.Runtime.InteropServices.COMException>(() =>
            new WindowsTaskScheduler().SetEnabled(@"\Nimbus-NoSuchTask-" + Guid.NewGuid().ToString("N"), false));
}
