using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Platform.Windows.Info;

/// <summary>
/// 고정 볼륨 목록과 매체 종류. 접근 권한 0으로 볼륨 핸들을 열어(관리자 권한 불필요) IOCTL_STORAGE_QUERY_PROPERTY로
/// SeekPenalty(없으면 SSD)와 Trim을 묻는다. 어느 하나라도 실패하면 해당 값은 알 수 없음으로 둔다.
/// </summary>
public sealed partial class WindowsVolumeInspector : IVolumeInspector
{
    private const uint IoctlStorageQueryProperty = 0x002D1400;
    private const int StorageDeviceSeekPenaltyProperty = 7;
    private const int StorageDeviceTrimProperty = 8;
    private const uint FileShareReadWrite = 3;
    private const uint OpenExisting = 3;

    public IReadOnlyList<VolumeInfo> Enumerate()
    {
        var volumes = new List<VolumeInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed)
            {
                continue;
            }

            string fileSystem;
            try
            {
                fileSystem = drive.IsReady ? drive.DriveFormat : "";
            }
            catch (IOException)
            {
                fileSystem = "";
            }

            var volume = drive.Name.TrimEnd('\\');
            volumes.Add(new VolumeInfo(volume, fileSystem, ReadMedia(volume), ReadTrim(volume)));
        }

        return volumes;
    }

    private static VolumeMediaKind ReadMedia(string volume)
    {
        var penalty = Query(volume, StorageDeviceSeekPenaltyProperty);
        return penalty is null ? VolumeMediaKind.Unknown : penalty.Value ? VolumeMediaKind.Hdd : VolumeMediaKind.Ssd;
    }

    private static bool? ReadTrim(string volume) => Query(volume, StorageDeviceTrimProperty);

    /// <summary>12바이트 설명자(Version, Size, BOOLEAN)의 마지막 불리언 값. 열거나 묻지 못하면 null.</summary>
    private static unsafe bool? Query(string volume, int propertyId)
    {
        using var handle = CreateFileW(@"\\.\" + volume, 0, FileShareReadWrite, 0, OpenExisting, 0, 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        // STORAGE_PROPERTY_QUERY: PropertyId, QueryType(0=표준), AdditionalParameters[1](패딩 포함 12바이트)
        Span<int> query = [propertyId, 0, 0];
        Span<byte> output = stackalloc byte[12];
        fixed (int* q = query)
        fixed (byte* o = output)
        {
            if (!DeviceIoControl(handle, IoctlStorageQueryProperty, q, 12, o, 12, out var returned, 0) || returned < 9)
            {
                return null;
            }
        }

        return output[8] != 0;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode, nint securityAttributes,
        uint creationDisposition, uint flagsAndAttributes, nint templateFile);

    [LibraryImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool DeviceIoControl(SafeFileHandle device, uint ioControlCode, void* inBuffer, uint inBufferSize,
        void* outBuffer, uint outBufferSize, out uint bytesReturned, nint overlapped);
}
