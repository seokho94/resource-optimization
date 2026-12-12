using System.Runtime.InteropServices;
using Nimbus.Core.Platform;

namespace Nimbus.Platform.Windows.Info;

/// <summary>
/// powrprof.dll로 전원 구성표·오버레이를 읽고 바꾼다(modules.md 3.8절 F-24). 관리자 권한이 필요 없다.
/// 오버레이 함수(PowerGetEffectiveOverlayScheme·PowerSetActiveOverlayScheme)는 비공개라 없거나 실패하면 null/false를 돌려준다.
/// </summary>
public sealed unsafe partial class WindowsPowerSettings : IPowerSettings
{
    private const int SystemPowerCapabilitiesLevel = 4;
    private const int PowerCapabilitiesSize = 76;
    private const int AoAcOffset = 20; // SYSTEM_POWER_CAPABILITIES.AoAc(BOOLEAN)
    private const uint AccessScheme = 16;

    public bool IsModernStandby()
    {
        var buffer = new byte[PowerCapabilitiesSize];
        fixed (byte* p = buffer)
        {
            if (CallNtPowerInformation(SystemPowerCapabilitiesLevel, null, 0, p, PowerCapabilitiesSize) != 0)
                return false;
        }

        return buffer[AoAcOffset] != 0;
    }

    public Guid GetActiveScheme()
    {
        Check(PowerGetActiveScheme(0, out var ptr));
        try { return *(Guid*)ptr; }
        finally { LocalFree(ptr); }
    }

    public void SetActiveScheme(Guid scheme) => Check(PowerSetActiveScheme(0, in scheme));

    public IReadOnlyList<Guid> EnumerateSchemes()
    {
        var result = new List<Guid>();
        for (uint index = 0; ; index++)
        {
            Guid guid;
            uint size = (uint)sizeof(Guid);
            var rc = PowerEnumerate(0, null, null, AccessScheme, index, (byte*)&guid, ref size);
            if (rc != 0) break; // ERROR_NO_MORE_ITEMS 포함
            result.Add(guid);
        }

        return result;
    }

    public Guid? GetOverlay()
    {
        try
        {
            return PowerGetEffectiveOverlayScheme(out var overlay) == 0 ? overlay : null;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            return null;
        }
    }

    public bool TrySetOverlay(Guid overlay)
    {
        try
        {
            return PowerSetActiveOverlayScheme(in overlay) == 0;
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException)
        {
            return false;
        }
    }

    private static void Check(uint rc)
    {
        if (rc != 0) throw new System.ComponentModel.Win32Exception((int)rc);
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuid);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetActiveScheme(nint userRootPowerKey, in Guid schemeGuid);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerEnumerate(nint rootPowerKey, Guid* schemeGuid, Guid* subGroupOfPowerSettingsGuid,
        uint accessFlags, uint index, byte* buffer, ref uint bufferSize);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetEffectiveOverlayScheme(out Guid effectiveOverlayPolicyGuid);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetActiveOverlayScheme(in Guid overlaySchemeGuid);

    [LibraryImport("powrprof.dll")]
    private static partial int CallNtPowerInformation(int informationLevel, void* inputBuffer, uint inputBufferLength,
        byte* outputBuffer, uint outputBufferLength);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint hMem);
}
