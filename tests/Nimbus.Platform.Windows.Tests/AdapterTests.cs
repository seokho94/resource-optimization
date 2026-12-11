using System.Diagnostics;
using Nimbus.Core.Paths;
using Nimbus.Core.Platform;
using Nimbus.Platform.Windows.Events;
using Nimbus.Platform.Windows.Files;
using Nimbus.Platform.Windows.Services;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

public sealed class WindowsFileSystemTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-fs-" + Guid.NewGuid().ToString("N"));
    private readonly string _outside = Path.Combine(Path.GetTempPath(), "nimbus-out-" + Guid.NewGuid().ToString("N"));
    private readonly WindowsFileSystem _fs;

    public WindowsFileSystemTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "sub"));
        Directory.CreateDirectory(_outside);
        File.WriteAllBytes(Path.Combine(_root, "a.bin"), new byte[10]);
        File.WriteAllBytes(Path.Combine(_root, "sub", "b.bin"), new byte[20]);
        File.WriteAllBytes(Path.Combine(_outside, "secret.bin"), new byte[1000]);

        var roots = AllowedRootSet.Create(new Dictionary<AllowedRootId, IReadOnlyList<string>>
        {
            [AllowedRootId.UserTemp] = [_root],
        });
        _fs = new WindowsFileSystem(roots);
    }

    private string MakeJunction(string name)
    {
        var link = Path.Combine(_root, name);
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{_outside}\"")
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
#pragma warning disable RS0030 // 테스트 전용: 고정 명령(cmd.exe mklink)으로 정션을 만든다.
        using var p = Process.Start(psi)!;
#pragma warning restore RS0030
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return link;
    }

    [Fact]
    public void GetSize_SumsFilesAndSkipsJunction()
    {
        MakeJunction("junc");

        var size = _fs.GetSize(AllowedRootId.UserTemp, _root, TestContext.Current.CancellationToken);

        Assert.Equal(PathAccessStatus.Ok, size.Status);
        Assert.Equal(30, size.Bytes);
        Assert.Equal(2, size.FileCount);
        Assert.Equal(1, size.SkippedReparsePoints);
    }

    [Fact]
    public void Enumerate_SkipsJunctionAndDoesNotFollowIt()
    {
        MakeJunction("junc");

        var list = _fs.Enumerate(AllowedRootId.UserTemp, _root, recursive: true, TestContext.Current.CancellationToken);

        Assert.Equal(PathAccessStatus.Ok, list.Status);
        Assert.DoesNotContain(list.Entries, e => e.Path.Contains("secret", StringComparison.OrdinalIgnoreCase) || e.Path.EndsWith("junc", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(3, list.Entries.Count);
        Assert.Equal(1, list.SkippedReparsePoints);
    }

    [Fact]
    public void JunctionAsTargetOrOnTheWay_IsRejected()
    {
        var junc = MakeJunction("junc");

        Assert.Equal(PathAccessStatus.ReparsePoint, _fs.GetSize(AllowedRootId.UserTemp, junc, TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.ReparsePoint, _fs.Enumerate(AllowedRootId.UserTemp, junc, true, TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.ReparsePoint, _fs.GetSize(AllowedRootId.UserTemp, Path.Combine(junc, "secret.bin"), TestContext.Current.CancellationToken).Status);
    }

    [Fact]
    public void OutsideRootAndTraversal_AreRejected()
    {
        Assert.Equal(PathAccessStatus.OutsideAllowedRoot, _fs.GetSize(AllowedRootId.UserTemp, _outside, TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.OutsideAllowedRoot, _fs.Enumerate(AllowedRootId.UserTemp, Path.Combine(_root, "..", Path.GetFileName(_outside)), true, TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.OutsideAllowedRoot, _fs.GetSize(AllowedRootId.WindowsTemp, _root, TestContext.Current.CancellationToken).Status);
    }

    [Fact]
    public void InvalidAndMissing_AreReported()
    {
        Assert.Equal(PathAccessStatus.InvalidPath, _fs.GetSize(AllowedRootId.UserTemp, @"\\server\share", TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.NotFound, _fs.GetSize(AllowedRootId.UserTemp, Path.Combine(_root, "nope"), TestContext.Current.CancellationToken).Status);
    }

    [Fact]
    public void SingleFile_ReturnsItsSize() =>
        Assert.Equal(10, _fs.GetSize(AllowedRootId.UserTemp, Path.Combine(_root, "a.bin"), TestContext.Current.CancellationToken).Bytes);

    public void Dispose()
    {
        // 정션은 대상 내용을 지우지 않도록 먼저 링크만 지운다.
        foreach (var dir in Directory.EnumerateDirectories(_root))
        {
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                Directory.Delete(dir);
        }

        Directory.Delete(_root, true);
        Directory.Delete(_outside, true);
    }
}

public class WindowsServiceControlTests
{
    [Fact]
    public void Query_KnownService_ReportsStateAndStartType()
    {
        var status = new WindowsServiceControl().Query("EventLog");

        Assert.NotNull(status);
        Assert.Equal(ServiceRunState.Running, status.State);
        Assert.Equal(ServiceStartType.Automatic, status.StartType);
    }

    [Theory]
    [InlineData("NimbusNoSuchService")]
    [InlineData("")]
    [InlineData(@"bad\name")]
    public void Query_UnknownOrInvalid_ReturnsNull(string name) =>
        Assert.Null(new WindowsServiceControl().Query(name));

    [Theory]
    [InlineData(2u, false, ServiceStartType.Automatic)]
    [InlineData(2u, true, ServiceStartType.AutomaticDelayed)]
    [InlineData(3u, false, ServiceStartType.Manual)]
    [InlineData(4u, false, ServiceStartType.Disabled)]
    [InlineData(9u, false, ServiceStartType.Unknown)]
    public void MapStartType_Maps(uint raw, bool delayed, ServiceStartType expected) =>
        Assert.Equal(expected, WindowsServiceControl.MapStartType(raw, delayed));
}

public class WindowsEventLogReaderTests
{
    [Fact]
    public void BuildXPath_UsesIdsAndTime()
    {
        var q = new EventLogQuery(EventLogChannel.System, [41, 6008], new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), "EventLog");

        Assert.Equal(
            "*[System[(EventID=41 or EventID=6008) and Provider[@Name='EventLog'] and TimeCreated[@SystemTime>='2026-12-01T00:00:00.000Z']]]",
            WindowsEventLogReader.BuildXPath(q));
    }

    [Fact]
    public void BuildXPath_RejectsInjectedProvider()
    {
        var q = new EventLogQuery(EventLogChannel.System, [41], DateTime.UtcNow, "x'] or 1=1 or ['");
        Assert.Throws<ArgumentException>(() => WindowsEventLogReader.BuildXPath(q));
    }

    [Fact]
    public void ParseEvent_ReadsSystemMetadata()
    {
        const string xml = "<Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System>"
            + "<Provider Name='Microsoft-Windows-Kernel-Power'/><EventID>41</EventID><Level>1</Level>"
            + "<TimeCreated SystemTime='2026-12-02T03:04:05.0000000Z'/><EventRecordID>77</EventRecordID></System></Event>";

        var e = WindowsEventLogReader.ParseEvent(xml, EventLogChannel.System);

        Assert.NotNull(e);
        Assert.Equal(41, e.EventId);
        Assert.Equal(77, e.RecordId);
        Assert.Equal("Microsoft-Windows-Kernel-Power", e.Provider);
        Assert.Equal(EventLogLevel.Critical, e.Level);
        Assert.Equal(new DateTime(2026, 12, 2, 3, 4, 5, DateTimeKind.Utc), e.TimeUtc);
    }

    [Fact]
    public void Query_RealSystemLog_DoesNotThrowAndRespectsMax()
    {
        var q = new EventLogQuery(EventLogChannel.System, [7036], DateTime.UtcNow.AddDays(-30), "Service Control Manager", 5);

        var result = new WindowsEventLogReader().Query(q);

        Assert.True(result.Count <= 5);
        Assert.All(result, e => Assert.Equal(7036, e.EventId));
        Assert.Equal(result.OrderByDescending(e => e.TimeUtc), result);
    }
}
