using Nimbus.Core.Paths;
using Nimbus.Core.Platform;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Testing.Fakes.Tests;

public class FakeFileSystemTests
{
    private const string Temp = @"C:\Users\u\AppData\Local\Temp";

    private static readonly AllowedRootSet Roots = AllowedRootSet.Create(new Dictionary<AllowedRootId, IReadOnlyList<string>>
    {
        [AllowedRootId.UserTemp] = [Temp],
    });

    private static FakeFileSystem Build() => new FakeFileSystem(Roots)
        .AddDirectory(Temp)
        .AddFile($@"{Temp}\a.tmp", 10)
        .AddDirectory($@"{Temp}\sub")
        .AddFile($@"{Temp}\sub\b.tmp", 20)
        .AddReparsePoint($@"{Temp}\link")
        .AddFile($@"{Temp}\link\secret.bin", 999);

    [Fact]
    public void GetSize_SumsFilesAndSkipsReparsePoints()
    {
        var size = Build().GetSize(AllowedRootId.UserTemp, Temp, TestContext.Current.CancellationToken);

        Assert.Equal(PathAccessStatus.Ok, size.Status);
        Assert.Equal(30, size.Bytes);
        Assert.Equal(2, size.FileCount);
        Assert.Equal(1, size.SkippedReparsePoints);
    }

    [Fact]
    public void Enumerate_Recursive_SkipsReparsePoints()
    {
        var list = Build().Enumerate(AllowedRootId.UserTemp, Temp, recursive: true, TestContext.Current.CancellationToken);

        Assert.Equal([$@"{Temp}\a.tmp", $@"{Temp}\sub", $@"{Temp}\sub\b.tmp"], list.Entries.Select(e => e.Path));
        Assert.Equal(1, list.SkippedReparsePoints);
    }

    [Fact]
    public void Enumerate_NonRecursive_ListsOnlyChildren()
    {
        var list = Build().Enumerate(AllowedRootId.UserTemp, Temp, recursive: false, TestContext.Current.CancellationToken);
        Assert.Equal([$@"{Temp}\a.tmp", $@"{Temp}\sub"], list.Entries.Select(e => e.Path));
    }

    [Theory]
    [InlineData(@"C:\Users\u\AppData\Local\Temp\link")]
    [InlineData(@"C:\Users\u\AppData\Local\Temp\link\secret.bin")]
    public void TargetOnOrBehindReparsePoint_IsRejected(string path)
    {
        var fs = Build();
        Assert.Equal(PathAccessStatus.ReparsePoint, fs.GetSize(AllowedRootId.UserTemp, path, TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.ReparsePoint, fs.Enumerate(AllowedRootId.UserTemp, path, true, TestContext.Current.CancellationToken).Status);
    }

    [Theory]
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Users\u\AppData\Local\Temp\..\Documents")]
    public void OutsideAllowedRoot_IsRejected(string path)
    {
        var fs = Build();
        Assert.Equal(PathAccessStatus.OutsideAllowedRoot, fs.GetSize(AllowedRootId.UserTemp, path, TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.OutsideAllowedRoot, fs.Enumerate(AllowedRootId.UserTemp, path, true, TestContext.Current.CancellationToken).Status);
    }

    [Fact]
    public void InvalidAndMissingPaths_AreReported()
    {
        var fs = Build();
        Assert.Equal(PathAccessStatus.InvalidPath, fs.GetSize(AllowedRootId.UserTemp, @"\\server\share", TestContext.Current.CancellationToken).Status);
        Assert.Equal(PathAccessStatus.NotFound, fs.GetSize(AllowedRootId.UserTemp, $@"{Temp}\nope", TestContext.Current.CancellationToken).Status);
    }
}

public class FakeServiceAndEventLogTests
{
    [Fact]
    public void ServiceControl_ReturnsConfiguredStatusOrNull()
    {
        var svc = new FakeServiceControl().Add("Spooler", ServiceRunState.Running, ServiceStartType.Automatic);

        Assert.Equal(new ServiceStatus("Spooler", ServiceRunState.Running, ServiceStartType.Automatic), svc.Query("spooler"));
        Assert.Null(svc.Query("Nope"));
    }

    [Fact]
    public void EventLog_FiltersByQueryAndOrdersNewestFirst()
    {
        var since = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var log = new FakeEventLogReader()
            .Add(EventLogChannel.System, 41, "Microsoft-Windows-Kernel-Power", since.AddDays(1))
            .Add(EventLogChannel.System, 6008, "EventLog", since.AddDays(3))
            .Add(EventLogChannel.System, 41, "Microsoft-Windows-Kernel-Power", since.AddDays(-1))
            .Add(EventLogChannel.System, 7, "disk", since.AddDays(2))
            .Add(EventLogChannel.Application, 41, "App", since.AddDays(2));

        var shutdowns = log.Query(EventLogQueries.UnexpectedShutdown(since));
        Assert.Equal([6008, 41], shutdowns.Select(e => e.EventId));

        var disk = log.Query(EventLogQueries.DiskErrors(since));
        Assert.Equal([7], disk.Select(e => e.EventId));

        Assert.Single(log.Query(EventLogQueries.UnexpectedShutdown(since, max: 1)));
    }
}
