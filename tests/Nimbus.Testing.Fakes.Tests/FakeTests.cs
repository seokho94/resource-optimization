using Nimbus.Engine.Abstractions;
using Nimbus.Testing.Fakes;
using Xunit;

namespace Nimbus.Testing.Fakes.Tests;

public class MemoryFileSystemTests
{
    private static readonly DateTime T = new(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);

    private static async Task<List<FileEntry>> List(MemoryFileSystem fs, string root)
    {
        var list = new List<FileEntry>();
        await foreach (var e in fs.EnumerateAsync(root, CancellationToken.None)) list.Add(e);
        return list;
    }

    [Fact]
    public async Task Enumerate_MarksReparsePointsAndHardLinks()
    {
        var fs = new MemoryFileSystem()
            .AddFile("temp", "a.tmp", 10, T)
            .AddReparsePoint("temp", "junction", T)
            .AddFile("temp", "linked.bin", 5, T).SetHardLinks("temp", "linked.bin", 3)
            .AddFile("other", "x", 1, T);

        var entries = await List(fs, "temp");

        Assert.Equal(new[] { "a.tmp", "junction", "linked.bin" }, entries.Select(e => e.RelativePath));
        var junction = entries.Single(e => e.RelativePath == "junction");
        Assert.True(junction.IsReparsePoint);
        Assert.True(junction.Attributes.HasFlag(FileAttributes.ReparsePoint));
        Assert.False(entries.Single(e => e.RelativePath == "a.tmp").IsReparsePoint);
        Assert.Equal(3, entries.Single(e => e.RelativePath == "linked.bin").LinkCount);
    }

    [Fact]
    public async Task Delete_ReportsLockedDeniedChangedGone()
    {
        var fs = new MemoryFileSystem()
            .AddFile("temp", "locked", 1, T).Lock("temp", "locked")
            .AddFile("temp", "denied", 1, T).DenyAccess("temp", "denied")
            .AddFile("temp", "moved", 1, T).Touch("temp", "moved", T.AddMinutes(1))
            .AddFile("temp", "ok", 1, T);
        var e = (await List(fs, "temp")).ToDictionary(x => x.RelativePath);

        Assert.Equal(DeleteResult.Locked, fs.DeleteUnderRoot("temp", e["locked"], T));
        Assert.Equal(DeleteResult.AccessDenied, fs.DeleteUnderRoot("temp", e["denied"], T));
        Assert.Equal(DeleteResult.Changed, fs.DeleteUnderRoot("temp", e["moved"], T));
        Assert.Equal(DeleteResult.Deleted, fs.DeleteUnderRoot("temp", e["ok"], T));
        Assert.Equal(DeleteResult.Gone, fs.DeleteUnderRoot("temp", e["ok"], T));
        Assert.True(fs.Exists("temp", "locked"));
        Assert.False(fs.Exists("temp", "ok"));
        Assert.Equal(new[] { "delete:temp:ok" }, fs.WriteLog);
    }

    [Fact]
    public async Task Delete_UnlockedFile_Succeeds()
    {
        var fs = new MemoryFileSystem().AddFile("temp", "f", 1, T).Lock("temp", "f").Lock("temp", "f", false);
        var entry = (await List(fs, "temp")).Single();
        Assert.Equal(DeleteResult.Deleted, fs.DeleteUnderRoot("temp", entry, T));
    }

    [Fact]
    public async Task Enumerate_HonorsCancellation()
    {
        var fs = new MemoryFileSystem().AddFile("temp", "f", 1, T);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in fs.EnumerateAsync("temp", cts.Token)) { }
        });
    }

    [Fact]
    public void PathLookup_IsCaseInsensitive_AndFreeSpaceIsReported()
    {
        var fs = new MemoryFileSystem().AddFile("temp", @"Dir\File.TMP", 1, T).SetVolumeFreeSpace("C:", 123);
        Assert.True(fs.Exists("temp", "dir/file.tmp"));
        Assert.Equal(123, fs.GetVolumeFreeSpace("C:"));
        Assert.Equal(0, fs.GetVolumeFreeSpace("D:"));
    }
}

public class MemoryRegistryTests
{
    [Fact]
    public void Views_AndHives_AreIsolated()
    {
        var reg = new MemoryRegistry();
        reg.SetValue("HKCU", "64", @"Software\X", "v", "REG_DWORD", [1]);
        reg.SetValue("HKLM", "32", @"Software\X", "v", "REG_DWORD", [2]);

        Assert.Equal(new byte[] { 1 }, reg.GetValue("HKCU", "64", @"Software\X", "v").Bytes);
        Assert.Equal(new byte[] { 2 }, reg.GetValue("HKLM", "32", @"Software\X", "v").Bytes);
        Assert.False(reg.GetValue("HKCU", "32", @"Software\X", "v").Exists);
        Assert.False(reg.GetValue("HKLM", "64", @"Software\X", "v").Exists);
    }

    [Fact]
    public void KeyAndName_AreCaseInsensitive_AndDeleteWorks()
    {
        var reg = new MemoryRegistry();
        reg.SetValue("HKCU", "64", @"Software\Key", "Name", "REG_SZ", [7]);
        Assert.True(reg.GetValue("HKCU", "64", @"software\KEY\", "NAME").Exists);
        reg.DeleteValue("HKCU", "64", @"SOFTWARE\key", "name");
        Assert.False(reg.GetValue("HKCU", "64", @"Software\Key", "Name").Exists);
        Assert.Equal(new[] { "set:HKCU|64|SOFTWARE\\KEY|NAME", "del:HKCU|64|SOFTWARE\\KEY|NAME" }, reg.WriteLog);
    }

    [Fact]
    public void ReturnedBytes_AreCopies()
    {
        var reg = new MemoryRegistry().Seed("HKCU", "64", "K", "n", "REG_BINARY", [1, 2]);
        reg.GetValue("HKCU", "64", "K", "n").Bytes![0] = 9;
        Assert.Equal(new byte[] { 1, 2 }, reg.GetValue("HKCU", "64", "K", "n").Bytes);
    }

    [Fact]
    public void UnknownHiveOrView_Throws()
    {
        var reg = new MemoryRegistry();
        Assert.Throws<ArgumentException>(() => reg.GetValue("HKXX", "64", "K", "n"));
        Assert.Throws<ArgumentException>(() => reg.GetValue("HKCU", "16", "K", "n"));
    }
}

public class FaultInjectionTests
{
    [Fact]
    public void FailNthWrite_FailsOnlyThatWrite_AndLeavesStateUnchanged()
    {
        var faults = new FaultInjector().FailNthWrite(2);
        var reg = new MemoryRegistry(faults);

        reg.SetValue("HKCU", "64", "K", "a", "REG_BINARY", [1]);
        var ex = Assert.Throws<InjectedFaultException>(() => reg.SetValue("HKCU", "64", "K", "b", "REG_BINARY", [2]));
        reg.SetValue("HKCU", "64", "K", "c", "REG_BINARY", [3]);

        Assert.Equal(2, ex.WriteNumber);
        Assert.False(reg.GetValue("HKCU", "64", "K", "b").Exists);
        Assert.True(reg.GetValue("HKCU", "64", "K", "c").Exists);
        Assert.Equal(3, faults.WriteCount);
        Assert.Equal(2, reg.WriteLog.Count);
    }

    [Fact]
    public void SharedInjector_CountsWritesAcrossFakes()
    {
        var faults = new FaultInjector().FailNthWrite(2);
        var reg = new MemoryRegistry(faults);
        var fs = new MemoryFileSystem(faults).AddFile("temp", "f", 1, DateTime.UnixEpoch);
        var entry = new FileEntry("f", 1, DateTime.UnixEpoch, FileAttributes.Normal, false, 1);

        reg.SetValue("HKCU", "64", "K", "a", "REG_BINARY", [1]);
        Assert.Throws<InjectedFaultException>(() => fs.DeleteUnderRoot("temp", entry, DateTime.UnixEpoch));
        Assert.True(fs.Exists("temp", "f"));
        Assert.Equal(DeleteResult.Deleted, fs.DeleteUnderRoot("temp", entry, DateTime.UnixEpoch));
    }

    [Fact]
    public void FailAllWrites_AndReset()
    {
        var faults = new FaultInjector { FailAllWrites = true };
        var reg = new MemoryRegistry(faults);
        Assert.Throws<InjectedFaultException>(() => reg.DeleteValue("HKCU", "64", "K", "a"));
        faults.Reset();
        reg.DeleteValue("HKCU", "64", "K", "a");
        Assert.Equal(1, faults.WriteCount);
    }

    [Fact]
    public void Seed_DoesNotCountAsWrite()
    {
        var faults = new FaultInjector();
        new MemoryRegistry(faults).Seed("HKCU", "64", "K", "a", "REG_BINARY", [1]);
        Assert.Equal(0, faults.WriteCount);
    }

    [Fact]
    public void FailNthWrite_RejectsNonPositive() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new FaultInjector().FailNthWrite(0));
}

public class FixedClockTests
{
    [Fact]
    public void TimeStandsStill_UntilAdvanced()
    {
        var clock = new FixedClock();
        Assert.Equal(clock.UtcNow, clock.UtcNow);
        var t0 = clock.UtcNow;
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(t0.AddHours(1), clock.UtcNow);
    }
}

public class ReferenceRuleTests
{
    [Fact]
    public void FakesProject_IsReferencedOnlyByTestProjects()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "Nimbus.slnx"))) root = Path.GetDirectoryName(root);
        Assert.NotNull(root);

        var offenders = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("Nimbus.Testing.Fakes", StringComparison.Ordinal))
            .ToArray();
        Assert.Empty(offenders);

        var nonTestRefs = Directory.EnumerateFiles(Path.Combine(root, "tests"), "*.csproj", SearchOption.AllDirectories)
            .Where(f => !Path.GetFileNameWithoutExtension(f).StartsWith("Nimbus.Testing.Fakes", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("Nimbus.Testing.Fakes", StringComparison.Ordinal))
            .Where(f => !File.ReadAllText(f).Contains("<IsTestProject>true</IsTestProject>", StringComparison.Ordinal))
            .ToArray();
        Assert.Empty(nonTestRefs);
    }
}
