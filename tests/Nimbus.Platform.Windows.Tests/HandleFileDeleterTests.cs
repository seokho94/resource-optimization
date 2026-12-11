using System.Diagnostics;
using System.Runtime.InteropServices;
using Nimbus.Core.Paths;
using Nimbus.Platform.Windows.Files;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

/// <summary>임시 폴더 통합 테스트: 핸들 기반 삭제의 허용 루트·재분석 지점·하드 링크 차단과 정상·잠금 결과.</summary>
public sealed class HandleFileDeleterTests : IDisposable
{
    private const AllowedRootId RootId = AllowedRootId.UserTemp;

    private readonly string _sandbox;
    private readonly string _root;
    private readonly string _outside;
    private readonly HandleFileDeleter _deleter;

    public HandleFileDeleterTests()
    {
        _sandbox = Path.Combine(Path.GetTempPath(), "nimbus-hfd-" + Guid.NewGuid().ToString("N"));
        _root = Path.Combine(_sandbox, "root");
        _outside = Path.Combine(_sandbox, "outside");
        Directory.CreateDirectory(_root);
        Directory.CreateDirectory(_outside);

        var roots = AllowedRootSet.Create(new Dictionary<AllowedRootId, IReadOnlyList<string>>
        {
            [RootId] = [_root],
        });
        _deleter = new HandleFileDeleter(roots);
    }

    public void Dispose()
    {
        // 정션·링크를 따라가 삭제하지 않도록 링크부터 제거한다.
        foreach (var entry in new DirectoryInfo(_sandbox).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                try { entry.Delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        try { Directory.Delete(_sandbox, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Delete_regular_file_removes_it()
    {
        string file = WriteFile(_root, "plain.tmp");

        var result = _deleter.Delete(RootId, file);

        Assert.Equal(HandleDeleteOutcome.Deleted, result.Outcome);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Delete_missing_file_reports_gone()
    {
        var result = _deleter.Delete(RootId, Path.Combine(_root, "nothing.tmp"));

        Assert.Equal(HandleDeleteOutcome.Gone, result.Outcome);
    }

    [Fact]
    public void Delete_locked_file_returns_failure_without_deleting()
    {
        string file = WriteFile(_root, "locked.tmp");
        using var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var result = _deleter.Delete(RootId, file);

        Assert.Equal(HandleDeleteOutcome.Locked, result.Outcome);
        Assert.False(result.IsDeleted);
        held.Dispose();
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Delete_file_in_use_with_delete_sharing_is_still_removed_from_namespace()
    {
        // FILE_SHARE_DELETE로 열린 파일은 POSIX 의미론으로 이름이 즉시 사라진다(잠금이 아니다).
        string file = WriteFile(_root, "shared.tmp");
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        var result = _deleter.Delete(RootId, file);

        Assert.Equal(HandleDeleteOutcome.Deleted, result.Outcome);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Delete_outside_root_is_rejected()
    {
        string file = WriteFile(_outside, "victim.tmp");

        var result = _deleter.Delete(RootId, file);

        Assert.Equal(HandleDeleteOutcome.OutsideAllowedRoot, result.Outcome);
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Delete_directory_is_rejected()
    {
        string dir = Path.Combine(_root, "sub");
        Directory.CreateDirectory(dir);

        var result = _deleter.Delete(RootId, dir);

        Assert.Equal(HandleDeleteOutcome.NotAFile, result.Outcome);
        Assert.True(Directory.Exists(dir));
    }

    [Fact]
    public void Delete_through_junction_to_outside_is_rejected()
    {
        string victim = WriteFile(_outside, "victim.tmp");
        string junction = Path.Combine(_root, "jn");
        CreateJunction(junction, _outside);

        var result = _deleter.Delete(RootId, Path.Combine(junction, "victim.tmp"));

        Assert.Equal(HandleDeleteOutcome.OutsideAllowedRoot, result.Outcome);
        Assert.True(File.Exists(victim));
    }

    [Fact]
    public void Delete_junction_itself_is_rejected_and_target_survives()
    {
        string victim = WriteFile(_outside, "victim.tmp");
        string junction = Path.Combine(_root, "jn");
        CreateJunction(junction, _outside);

        var result = _deleter.Delete(RootId, junction);

        Assert.True(result.Outcome is HandleDeleteOutcome.ReparsePoint or HandleDeleteOutcome.NotAFile);
        Assert.True(File.Exists(victim));
    }

    [Fact]
    public void Delete_file_symlink_to_outside_is_rejected()
    {
        string victim = WriteFile(_outside, "victim.tmp");
        string link = Path.Combine(_root, "link.tmp");
        if (!TryCreateSymlink(link, victim, directory: false))
        {
            Assert.Skip("심볼릭 링크 만들 권한이 없어 건너뜀(개발자 모드 또는 관리자 권한 필요).");
        }

        var result = _deleter.Delete(RootId, link);

        Assert.Equal(HandleDeleteOutcome.ReparsePoint, result.Outcome);
        Assert.True(File.Exists(victim));
    }

    [Fact]
    public void Delete_through_directory_symlink_to_outside_is_rejected()
    {
        string victim = WriteFile(_outside, "victim.tmp");
        string link = Path.Combine(_root, "dirlink");
        if (!TryCreateSymlink(link, _outside, directory: true))
        {
            Assert.Skip("심볼릭 링크 만들 권한이 없어 건너뜀(개발자 모드 또는 관리자 권한 필요).");
        }

        var result = _deleter.Delete(RootId, Path.Combine(link, "victim.tmp"));

        Assert.Equal(HandleDeleteOutcome.OutsideAllowedRoot, result.Outcome);
        Assert.True(File.Exists(victim));
    }

    [Fact]
    public void Delete_hard_linked_file_is_rejected()
    {
        string original = WriteFile(_outside, "original.tmp");
        string link = Path.Combine(_root, "hard.tmp");
        Assert.True(CreateHardLinkW(link, original, IntPtr.Zero), "하드 링크 생성 실패: " + Marshal.GetLastWin32Error());

        var result = _deleter.Delete(RootId, link);

        Assert.Equal(HandleDeleteOutcome.HardLink, result.Outcome);
        Assert.True(File.Exists(link));
        Assert.True(File.Exists(original));
    }

    [Fact]
    public void Delete_to_recycle_bin_removes_file_from_original_location()
    {
        string file = WriteFile(_root, "recycle-me.tmp");

        var result = _deleter.Delete(RootId, file, DeleteMode.RecycleBin);

        if (!result.IsDeleted)
        {
            // 휴지통을 쓸 수 없는 환경(서비스 세션·휴지통 비활성)에서는 실패 결과만 확인한다.
            Assert.Equal(HandleDeleteOutcome.Failed, result.Outcome);
            Assert.True(File.Exists(file));
            return;
        }

        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Recycle_mode_still_rejects_hard_link()
    {
        string original = WriteFile(_outside, "original.tmp");
        string link = Path.Combine(_root, "hard.tmp");
        Assert.True(CreateHardLinkW(link, original, IntPtr.Zero));

        var result = _deleter.Delete(RootId, link, DeleteMode.RecycleBin);

        Assert.Equal(HandleDeleteOutcome.HardLink, result.Outcome);
        Assert.True(File.Exists(link));
    }

    private static string WriteFile(string dir, string name)
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path, "x");
        return path;
    }

    private static void CreateJunction(string junction, string target)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{target}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            },
        };
        process.Start();
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0 && Directory.Exists(junction), "정션 생성 실패");
    }

    private static bool TryCreateSymlink(string link, string target, bool directory)
    {
        try
        {
            if (directory)
                Directory.CreateSymbolicLink(link, target);
            else
                File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string fileName, string existingFileName, IntPtr securityAttributes);
}
