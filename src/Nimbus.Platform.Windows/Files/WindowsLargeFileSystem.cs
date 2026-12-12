using System.Runtime.InteropServices;

using Nimbus.Core.Platform;

namespace Nimbus.Platform.Windows.Files;

/// <summary>
/// <see cref="ILargeFileSystem"/>의 Windows 구현(modules.md 3.6.1절). 폴더 하나를 FindFirstFileExW(FindExInfoBasic, LARGE_FETCH)로 읽는다.
/// 관리자 권한·MFT 직접 읽기는 쓰지 않는다. 재분석 지점은 속성만 알려 주고 따라가지 않는다.
/// </summary>
public sealed unsafe partial class WindowsLargeFileSystem : ILargeFileSystem
{
    private const int FindExInfoBasic = 1;
    private const int FindExSearchNameMatch = 0;
    private const int FindFirstExLargeFetch = 2;
    private const int ErrorFileNotFound = 2;
    private const int ErrorPathNotFound = 3;
    private const string BitBucketVolumeKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume";

    public string DefaultRoot { get; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public IReadOnlyList<string> SystemFolders { get; } = BuildSystemFolders();

    public LargeFileDirListing ListDirectory(string path)
    {
        var entries = new List<LargeFileDirEntry>();
        var pattern = (path.EndsWith('\\') ? path : path + "\\") + "*";
        pattern = ToExtended(pattern);
        WIN32_FIND_DATAW data;
        var handle = FindFirstFileExW(pattern, FindExInfoBasic, &data, FindExSearchNameMatch, 0, FindFirstExLargeFetch);
        if (handle == -1)
        {
            var error = Marshal.GetLastPInvokeError();
            return error is ErrorFileNotFound or ErrorPathNotFound ? new LargeFileDirListing([]) : new LargeFileDirListing([], true);
        }

        try
        {
            do
            {
                var entry = ToEntry(in data);
                if (entry is { } e)
                    entries.Add(e);
            }
            while (FindNextFileW(handle, &data));
        }
        finally
        {
            FindClose(handle);
        }

        return new LargeFileDirListing(entries);
    }

    public LargeFileDirEntry? Probe(string fullPath)
    {
        WIN32_FIND_DATAW data;
        var handle = FindFirstFileExW(ToExtended(fullPath), FindExInfoBasic, &data, FindExSearchNameMatch, 0, 0);
        if (handle == -1)
            return null;

        FindClose(handle);
        return ToEntry(in data);
    }

    public VolumeTrashInfo GetVolume(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath);
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal) && !root.StartsWith(@"\\?\", StringComparison.Ordinal))
            return new VolumeTrashInfo(VolumeKind.Network, false);

        var kind = GetDriveTypeW(root) switch
        {
            3 => VolumeKind.Fixed,
            2 => VolumeKind.Removable,
            4 => VolumeKind.Network,
            _ => VolumeKind.Other,
        };
        return new VolumeTrashInfo(kind, kind == VolumeKind.Fixed && IsNukeOnDelete(root));
    }

    /// <summary>HKCU\...\BitBucket\Volume\{GUID}\NukeOnDelete == 1이면 그 볼륨의 휴지통이 꺼져 있다.</summary>
    private static bool IsNukeOnDelete(string root)
    {
        var buffer = new char[64];
        fixed (char* name = buffer)
        {
            if (!GetVolumeNameForVolumeMountPointW(root, name, (uint)buffer.Length))
                return false;
        }

        // \?\Volume{GUID}\ → {GUID}
        var volume = new string(buffer).TrimEnd('\0');
        var open = volume.IndexOf('{');
        var close = volume.IndexOf('}');
        if (open < 0 || close < open)
            return false;

        using var key = global::Microsoft.Win32.Registry.CurrentUser.OpenSubKey(BitBucketVolumeKey + "\\" + volume[open..(close + 1)]);
        return key?.GetValue("NukeOnDelete") is int v && v == 1;
    }

    private static LargeFileDirEntry? ToEntry(in WIN32_FIND_DATAW d)
    {
        fixed (char* p = d.cFileName)
        {
            var name = new string(p);
            if (name is "." or "..")
                return null;

            var attributes = (FileAttributes)d.dwFileAttributes;
            var size = ((long)d.nFileSizeHigh << 32) | d.nFileSizeLow;
            var ticks = ((long)d.ftLastWriteHigh << 32) | d.ftLastWriteLow;
            var lastWrite = ticks == 0 ? DateTime.UnixEpoch : DateTime.FromFileTimeUtc(ticks);
            return new LargeFileDirEntry(name, (attributes & FileAttributes.Directory) != 0, size, lastWrite, attributes);
        }
    }

    private static string ToExtended(string path) =>
        path.Length >= 240 && !path.StartsWith(@"\\?\", StringComparison.Ordinal) ? @"\\?\" + path : path;

    private static string[] BuildSystemFolders()
    {
        var folders = new List<string>();
        void Add(string? path)
        {
            if (!string.IsNullOrEmpty(path))
                folders.Add(path.TrimEnd('\\'));
        }

        Add(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
        Add(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData));
        return [.. folders.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WIN32_FIND_DATAW
    {
        public uint dwFileAttributes;
        public uint ftCreationLow, ftCreationHigh;
        public uint ftLastAccessLow, ftLastAccessHigh;
        public uint ftLastWriteLow, ftLastWriteHigh;
        public uint nFileSizeHigh;
        public uint nFileSizeLow;
        public uint dwReserved0;
        public uint dwReserved1;
        public fixed char cFileName[260];
        public fixed char cAlternateFileName[14];
    }

    [LibraryImport("kernel32.dll", EntryPoint = "FindFirstFileExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint FindFirstFileExW(string fileName, int infoLevel, WIN32_FIND_DATAW* findData, int searchOp, nint searchFilter, int additionalFlags);

    [LibraryImport("kernel32.dll", EntryPoint = "FindNextFileW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FindNextFileW(nint handle, WIN32_FIND_DATAW* findData);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FindClose(nint handle);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetDriveTypeW(string rootPathName);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumeNameForVolumeMountPointW(string volumeMountPoint, char* volumeName, uint bufferLength);
}
