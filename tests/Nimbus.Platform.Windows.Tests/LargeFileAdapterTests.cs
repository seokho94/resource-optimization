using Nimbus.Core.Platform;
using Nimbus.Platform.Windows.Files;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

/// <summary>임시 폴더 통합 테스트: FindFirstFileExW 열거와 IFileOperation 휴지통 이동(PreDeleteItem 플래그·psiNewlyCreated 확인 PoC).</summary>
public sealed class LargeFileAdapterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-lf-" + Guid.NewGuid().ToString("N"));

    public LargeFileAdapterTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void ListDirectory_returns_files_and_folders_with_logical_size()
    {
        File.WriteAllBytes(Path.Combine(_dir, "a.bin"), new byte[1234]);
        Directory.CreateDirectory(Path.Combine(_dir, "sub"));
        var fs = new WindowsLargeFileSystem();

        var listing = fs.ListDirectory(_dir);

        Assert.False(listing.AccessDenied);
        Assert.Equal(1234, listing.Entries.Single(e => e.Name == "a.bin").Size);
        Assert.True(listing.Entries.Single(e => e.Name == "sub").IsDirectory);
        Assert.DoesNotContain(listing.Entries, e => e.Name is "." or "..");
        Assert.Equal(1234, fs.Probe(Path.Combine(_dir, "a.bin"))!.Value.Size);
        Assert.Null(fs.Probe(Path.Combine(_dir, "missing.bin")));
    }

    [Fact]
    public void GetVolume_reports_the_fixed_system_drive_as_recyclable_or_nuked_explicitly()
    {
        var info = new WindowsLargeFileSystem().GetVolume(_dir);

        Assert.Equal(VolumeKind.Fixed, info.Kind);
    }

    [Fact]
    public void System_folders_include_the_windows_directory()
    {
        var folders = new WindowsLargeFileSystem().SystemFolders;

        Assert.Contains(folders, f => string.Equals(f, Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MoveToRecycleBin_moves_the_file_and_reports_the_recycle_item()
    {
        var path = Path.Combine(_dir, "to-recycle.bin");
        File.WriteAllBytes(path, new byte[10]);
        var bin = new WindowsRecycleBin();

        var result = bin.MoveToRecycleBin(path);

        Assert.True(result.Succeeded, $"HRESULT 0x{result.HResult:X8}, PreDeleteItem flags {bin.LastPreDeleteFlags:X}");
        Assert.False(File.Exists(path));
        Assert.False(result.AbortedPermanentDelete);
        Assert.Contains("$Recycle.Bin", result.RecycledPath, StringComparison.OrdinalIgnoreCase);
        // PoC: 휴지통으로 가는 삭제는 PreDeleteItem에 TSF_DELETE_RECYCLE_IF_POSSIBLE(0x80)이 실려 온다.
        Assert.True((bin.LastPreDeleteFlags & 0x80) != 0, $"PreDeleteItem flags {bin.LastPreDeleteFlags:X}");
    }
}
