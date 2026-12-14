using System.Runtime.InteropServices;
using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.SecurityCenter;
using Windows.Win32.System.Com;
using Windows.Win32.System.SystemInformation;

namespace Nimbus.Platform.Windows.Info;

/// <summary>
/// Windows 11 요건·백신 조회(modules.md 3.7.2절). TPM은 tbs.dll의 <c>Tbsi_GetDeviceInfo</c>(권한 불필요), 펌웨어 종류는 <c>GetFirmwareType</c>,
/// 메모리는 <c>GetPhysicallyInstalledSystemMemory</c>, 백신은 WSC(<c>IWSCProductList</c>)로 읽는다. 모두 읽기 전용이다.
/// </summary>
public sealed unsafe partial class WindowsReadinessProbe : ISystemReadinessProbe
{
    private const uint TbsETpmNotFound = 0x8028400F;
    private static readonly Guid WscProductListClsid = new("17072F7B-9ABE-4A74-A261-1EB76B55107A");

    public TpmInfo? QueryTpm()
    {
        try
        {
            uint* info = stackalloc uint[4]; // TPM_DEVICE_INFO: structVersion, tpmVersion, tpmInterfaceType, tpmImpRevision
            uint rc = Tbsi_GetDeviceInfo(16, info);
            if (rc == 0)
                return new TpmInfo(true, (int)info[1]);
            return rc == TbsETpmNotFound ? new TpmInfo(false, 0) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    public FirmwareKind GetFirmwareType()
    {
        FIRMWARE_TYPE type = default;
        if (!PInvoke.GetFirmwareType(ref type))
            return FirmwareKind.Unknown;

        return type switch
        {
            FIRMWARE_TYPE.FirmwareTypeBios => FirmwareKind.Bios,
            FIRMWARE_TYPE.FirmwareTypeUefi => FirmwareKind.Uefi,
            _ => FirmwareKind.Unknown,
        };
    }

    public long? GetInstalledMemoryBytes() =>
        PInvoke.GetPhysicallyInstalledSystemMemory(out ulong kilobytes) && kilobytes > 0 ? (long)(kilobytes * 1024UL) : null;

    public long? GetSystemVolumeBytes()
    {
        try
        {
            string? root = Path.GetPathRoot(Environment.SystemDirectory);
            return root is null ? null : new DriveInfo(root).TotalSize;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public IReadOnlyList<AntivirusProduct>? QueryAntivirusProducts()
    {
        IWSCProductList* list = null;
        try
        {
            HRESULT hr = PInvoke.CoCreateInstance(in WscProductListClsid, null, CLSCTX.CLSCTX_INPROC_SERVER, out list);
            if (hr.Failed || list is null)
                return null;

            list->Initialize((uint)WSC_SECURITY_PROVIDER.WSC_SECURITY_PROVIDER_ANTIVIRUS);
            int count = list->Count;

            var result = new List<AntivirusProduct>();
            for (uint i = 0; i < (uint)count; i++)
            {
                IWscProduct* product = null;
                list->get_Item(i, &product);
                if (product is null)
                    return null;
                try
                {
                    BSTR name = product->ProductName;
                    WSC_SECURITY_PRODUCT_STATE state = product->ProductState;
                    string text = name.ToString() ?? "";
                    PInvoke.SysFreeString(name);
                    bool defender = text.Contains("Defender", StringComparison.OrdinalIgnoreCase);
                    result.Add(new AntivirusProduct(text, defender, state == WSC_SECURITY_PRODUCT_STATE.WSC_SECURITY_PRODUCT_STATE_ON));
                }
                finally
                {
                    product->Release();
                }
            }

            return result;
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException)
        {
            return null;
        }
        finally
        {
            if (list is not null)
                list->Release();
        }
    }

    [LibraryImport("tbs.dll")]
    private static partial uint Tbsi_GetDeviceInfo(uint size, uint* info);
}
