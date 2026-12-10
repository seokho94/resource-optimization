using System.Globalization;
using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.System.SystemInformation;

namespace Nimbus.Platform.Windows.Info;

/// <summary>OS 빌드·에디션 조회. 버전은 .NET이 RtlGetVersion으로 얻은 값(매니페스트 영향 없음), 에디션은 GetProductInfo와 CurrentVersion 레지스트리.</summary>
public sealed unsafe class WindowsEnvironmentInfo(IRegistry registry) : IEnvironmentInfo
{
    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    public OsInfo GetOsInfo()
    {
        Version v = Environment.OSVersion.Version;

        uint productType = 0;
        PInvoke.GetProductInfo((uint)v.Major, (uint)v.Minor, 0, 0, out OS_PRODUCT_TYPE type);
        productType = (uint)type;


        return new OsInfo(
            v.Major,
            v.Minor,
            v.Build,
            ReadDword("UBR"),
            ReadString("EditionID"),
            ReadString("DisplayVersion"),
            productType,
            Environment.Is64BitOperatingSystem);
    }

    private string? ReadString(string name)
    {
        RegistryValue value = registry.GetValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, CurrentVersionKey, name);
        if (!value.Exists || value.Kind is not (RegistryValueType.String or RegistryValueType.ExpandString))
            return null;

        return System.Text.Encoding.Unicode.GetString(value.Bytes).TrimEnd('\0');
    }

    private int? ReadDword(string name)
    {
        RegistryValue value = registry.GetValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, CurrentVersionKey, name);
        if (!value.Exists || value.Kind != RegistryValueType.DWord || value.Bytes.Length != 4)
            return null;

        return BitConverter.ToInt32(value.Bytes, 0);
    }
}
