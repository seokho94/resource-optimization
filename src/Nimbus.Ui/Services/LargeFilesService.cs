using System.IO;
using System.Diagnostics;
using Nimbus.Core.Paths;
using Nimbus.Core.Platform;
using Nimbus.Core.Policy;
using Nimbus.Engine.Abstractions;
using Nimbus.Modules.LargeFiles;

namespace Nimbus.Ui.Services;

public enum RecycleStatus
{
    Moved,

    /// <summary>스캔 뒤에 파일이 없어졌다.</summary>
    Gone,

    /// <summary>스캔 뒤에 크기·수정 시각이 바뀌었다.</summary>
    Changed,

    /// <summary>온라인 전용·재분석 지점·보호 경로·휴지통 꺼진 볼륨 등 옮기지 않는다.</summary>
    Skipped,

    Failed,
}

/// <param name="RecycledPath">휴지통 항목 경로(되돌리기에 쓴다). 옮기지 못했으면 null.</param>
public sealed record RecycleOutcome(string Path, RecycleStatus Status, string? RecycledPath = null);

/// <summary>S-15가 쓰는 대용량 파일 통로. 쓰기 동작은 '휴지통 이동'과 '방금 옮긴 것 되돌리기'뿐이고 영구 삭제는 없다.</summary>
public interface ILargeFilesService
{
    string DefaultRoot { get; }

    Task<LargeFileSnapshot> ScanAsync(LargeFileScanOptions options, IProgress<LargeFileSnapshot>? partial, CancellationToken ct);

    /// <summary>담을 수 없는 보호 경로면 true(사유는 화면 문구가 정한다).</summary>
    bool IsProtected(string path);

    /// <summary>파일이 있는 볼륨의 휴지통 상태.</summary>
    VolumeTrashInfo GetVolume(string path);

    Task<IReadOnlyList<RecycleOutcome>> MoveToRecycleBinAsync(IReadOnlyList<LargeFileInfo> files, CancellationToken ct);

    /// <summary>방금 옮긴 파일을 원래 경로로 되돌린다. 되돌린 파일의 원래 경로를 돌려준다.</summary>
    Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<RecycleOutcome> moved, CancellationToken ct);

    void OpenInExplorer(string path);

    void OpenRecycleBin();
}

/// <summary>실제 구현. 스캔은 F-14 스캐너, 이동은 IFileOperation 기반 <see cref="IRecycleBin"/>(영구 삭제로 바뀌는 상황이면 취소)을 쓴다.</summary>
public sealed class LargeFilesService(ILargeFileSystem fs, IRecycleBin recycleBin, IClock clock) : ILargeFilesService
{
    public string DefaultRoot => fs.DefaultRoot;

    public Task<LargeFileSnapshot> ScanAsync(LargeFileScanOptions options, IProgress<LargeFileSnapshot>? partial, CancellationToken ct) =>
        Task.Run(() => new LargeFileScanner(fs, clock).Scan(options, partial, ct), CancellationToken.None);

    public bool IsProtected(string path)
    {
        var normalized = PathNormalizer.Normalize(path);
        if (!normalized.IsValid || L1Rules.IsDeniedPath(normalized.Path!))
            return true;
        if (fs.SystemFolders.Any(f => IsUnder(path, f)))
            return true;
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return appData.Length > 0 && IsUnder(path, System.IO.Path.Combine(appData, "Nimbus"));
    }

    public VolumeTrashInfo GetVolume(string path) => fs.GetVolume(path);

    public Task<IReadOnlyList<RecycleOutcome>> MoveToRecycleBinAsync(IReadOnlyList<LargeFileInfo> files, CancellationToken ct) =>
        Task.Run<IReadOnlyList<RecycleOutcome>>(() =>
        {
            var outcomes = new List<RecycleOutcome>(files.Count);
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                outcomes.Add(Move(file));
            }

            return outcomes;
        }, CancellationToken.None);

    private RecycleOutcome Move(LargeFileInfo file)
    {
        // 스캔 뒤에 바뀐 파일은 옮기지 않는다(M-3 지문 검사와 같은 규칙).
        var now = fs.Probe(file.FullPath);
        if (now is null)
            return new RecycleOutcome(file.FullPath, RecycleStatus.Gone);
        if (now.Value.IsDirectory || now.Value.Size != file.Size || now.Value.LastWriteUtc != file.LastWriteUtc)
            return new RecycleOutcome(file.FullPath, RecycleStatus.Changed);
        if (LargeFileScanner.IsCloudOnly(now.Value.Attributes) || (now.Value.Attributes & FileAttributes.ReparsePoint) != 0
            || IsProtected(file.FullPath) || !fs.GetVolume(file.FullPath).CanRecycle)
            return new RecycleOutcome(file.FullPath, RecycleStatus.Skipped);

        var result = recycleBin.MoveToRecycleBin(file.FullPath);
        return result.Succeeded
            ? new RecycleOutcome(file.FullPath, RecycleStatus.Moved, result.RecycledPath)
            : new RecycleOutcome(file.FullPath, result.AbortedPermanentDelete ? RecycleStatus.Skipped : RecycleStatus.Failed);
    }

    public Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<RecycleOutcome> moved, CancellationToken ct) =>
        Task.Run<IReadOnlyList<string>>(() =>
        {
            var restored = new List<string>();
            foreach (var item in moved.Where(m => m.Status == RecycleStatus.Moved && m.RecycledPath is not null))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    // 휴지통 항목($R…)을 원래 경로로 이동한다. 원래 자리에 같은 이름이 생겼으면 덮어쓰지 않는다.
                    if (File.Exists(item.RecycledPath) && !File.Exists(item.Path))
                    {
                        File.Move(item.RecycledPath!, item.Path);
                        restored.Add(item.Path);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 못 되돌린 항목은 휴지통에 그대로 있다. 휴지통 열기로 직접 복원할 수 있다.
                }
            }

            return restored;
        }, CancellationToken.None);

    public void OpenInExplorer(string path)
    {
        var full = System.IO.Path.GetFullPath(path);
#pragma warning disable RS0030 // 고정된 실행 파일(explorer.exe)과 /select 인자만 쓰고, 경로는 따옴표로 감싼 한 인자다.
        Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
        {
            Arguments = $"/select,\"{full}\"",
        })?.Dispose();
#pragma warning restore RS0030
    }

    public void OpenRecycleBin()
    {
#pragma warning disable RS0030 // 고정된 셸 폴더 URI만 연다.
        Process.Start(new ProcessStartInfo("shell:RecycleBinFolder") { UseShellExecute = true })?.Dispose();
#pragma warning restore RS0030
    }

    private static bool IsUnder(string path, string folder)
    {
        var f = folder.TrimEnd('\\', '/');
        return path.Equals(f, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(f + "\\", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>모듈이 연결되지 않은 구성(초기·테스트)에서 쓰는 빈 구현. 스캔 결과가 비어 있다.</summary>
public sealed class EmptyLargeFilesService : ILargeFilesService
{
    public string DefaultRoot => @"C:\";

    public Task<LargeFileSnapshot> ScanAsync(LargeFileScanOptions options, IProgress<LargeFileSnapshot>? partial, CancellationToken ct) =>
        Task.FromResult(new LargeFileSnapshot(DefaultRoot, new FolderNode(DefaultRoot, DefaultRoot, 0, 0, []), [], new SystemFolderGroup(0, 0), 0, 0, 0, 0, 0, 0, true, false));

    public bool IsProtected(string path) => false;

    public VolumeTrashInfo GetVolume(string path) => new(VolumeKind.Fixed, false);

    public Task<IReadOnlyList<RecycleOutcome>> MoveToRecycleBinAsync(IReadOnlyList<LargeFileInfo> files, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<RecycleOutcome>>([]);

    public Task<IReadOnlyList<string>> RestoreAsync(IReadOnlyList<RecycleOutcome> moved, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>([]);

    public void OpenInExplorer(string path)
    {
    }

    public void OpenRecycleBin()
    {
    }
}
