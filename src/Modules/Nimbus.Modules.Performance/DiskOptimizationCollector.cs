// 설계 근거: docs/design/modules.md 3.8절(F-23). 디스크 최적화 점검값 수집기. 일반 권한으로 읽기만 하며 홈 disk 타일과 공유할 수 있게 모듈과 분리했다.
using L1Rules = Nimbus.Core.Policy.L1Rules;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Modules.Performance;

/// <summary>볼륨 하나의 점검 결과. <see cref="Applicable"/>이 false면 '대상 아님'(Dev Drive 등 ReFS)이다.</summary>
/// <param name="LastOptimizedUtc">마지막 최적화 시각. 기록이 없거나 읽지 못하면 null('알 수 없음').</param>
public sealed record DiskVolumeStatus(
    string Volume, string FileSystem, VolumeMediaKind Media, bool? TrimSupported, DateTimeOffset? LastOptimizedUtc, bool Applicable);

/// <summary>예약 조각 모음 작업 상태. <see cref="Exists"/>가 false면 작업을 찾지 못한 것이다.</summary>
public sealed record ScheduledDefragStatus(bool Exists, bool Enabled);

/// <param name="TrimEnabled">OS 전체 TRIM(삭제 알림) 사용 여부. 읽지 못하면 null.</param>
/// <param name="OnBattery">배터리 전원 여부. 알 수 없으면 null.</param>
public sealed record DiskOptimizationSnapshot(
    IReadOnlyList<DiskVolumeStatus> Volumes, bool? TrimEnabled, ScheduledDefragStatus ScheduledDefrag, bool? OnBattery);

public static class DiskOptimizationCollector
{
    public const string Ntfs = "NTFS";

    private const string View64 = "64";

    // [가정] modules.md 3.8절: 값 이름이 볼륨("C:")이고 데이터가 FILETIME(REG_QWORD). 형식이 다르면 '알 수 없음'으로 본다.
    internal const string LastOptimizedKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Defrag\VolumeLastOptimized";
    internal const string FileSystemKey = @"SYSTEM\CurrentControlSet\Control\FileSystem";
    internal const string TrimValue = "DisableDeleteNotification";

    public static DiskOptimizationSnapshot Collect(ScanContext ctx)
    {
        var volumes = ctx.Volumes.Enumerate()
            .OrderBy(v => v.Volume, StringComparer.OrdinalIgnoreCase)
            .Select(v => new DiskVolumeStatus(v.Volume, v.FileSystem, v.Media, v.TrimSupported, ReadLastOptimized(ctx.Registry, v.Volume),
                IsApplicable(v.FileSystem)))
            .ToList();
        return new DiskOptimizationSnapshot(volumes, ReadTrimEnabled(ctx.Registry), ReadSchedule(ctx.Tasks), ctx.PowerStatus.IsOnBattery());
    }

    /// <summary>NTFS만 대상이다. ReFS(Dev Drive 포함)와 그 밖의 파일 시스템은 '대상 아님'.</summary>
    public static bool IsApplicable(string fileSystem) => string.Equals(fileSystem, Ntfs, StringComparison.OrdinalIgnoreCase);

    private static DateTimeOffset? ReadLastOptimized(IRegistryReader registry, string volume)
    {
        var value = registry.GetValue("HKLM", View64, LastOptimizedKey, volume);
        if (!value.Exists || value.Bytes is not { Length: 8 } bytes)
        {
            return null;
        }

        var fileTime = BitConverter.ToInt64(bytes);
        try
        {
            return fileTime > 0 ? DateTimeOffset.FromFileTime(fileTime).ToUniversalTime() : null;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>DisableDeleteNotification: 0이면 켜짐, 그 외면 꺼짐, 값이 없으면 기본(켜짐).</summary>
    private static bool? ReadTrimEnabled(IRegistryReader registry)
    {
        var value = registry.GetValue("HKLM", View64, FileSystemKey, TrimValue);
        if (!value.Exists)
        {
            return true;
        }

        return value.Bytes is { Length: >= 4 } bytes ? BitConverter.ToUInt32(bytes) == 0 : null;
    }

    private static ScheduledDefragStatus ReadSchedule(ITaskSchedulerReader tasks)
    {
        var task = tasks.Enumerate(true).FirstOrDefault(t => L1Rules.IsScheduledDefragTask(t.TaskPath));
        return task is null ? new ScheduledDefragStatus(false, false) : new ScheduledDefragStatus(true, task.Enabled);
    }
}
