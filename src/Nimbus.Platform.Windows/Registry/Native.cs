using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;

namespace Nimbus.Platform.Windows.Registry;

/// <summary>CsWin32 레지스트리 API를 문자열 인수로 쓰기 위한 얇은 래퍼(문자열 → PCWSTR 고정).</summary>
internal static unsafe class Native
{
    public static WIN32_ERROR Open(HKEY root, string subKey, uint options, REG_SAM_FLAGS sam, out HKEY key)
    {
        fixed (char* p = subKey)
        fixed (HKEY* k = &key)
        {
            return PInvoke.RegOpenKeyEx(root, new PCWSTR(p), options, sam, k);
        }
    }

    public static WIN32_ERROR Create(HKEY root, string subKey, uint reserved, REG_OPEN_CREATE_OPTIONS options, REG_SAM_FLAGS sam, out HKEY key)
    {
        fixed (char* p = subKey)
        fixed (HKEY* k = &key)
        {
            return PInvoke.RegCreateKeyEx(root, new PCWSTR(p), reserved, default, options, sam, null, k, null);
        }
    }

    public static WIN32_ERROR Query(HKEY key, string valueName, REG_VALUE_TYPE* type, byte* data, uint* cb)
    {
        fixed (char* p = valueName)
        {
            return PInvoke.RegQueryValueEx(key, new PCWSTR(p), null, type, data, cb);
        }
    }

    public static WIN32_ERROR SetValue(HKEY key, string valueName, REG_VALUE_TYPE type, byte* data, uint cb)
    {
        fixed (char* p = valueName)
        {
            return PInvoke.RegSetValueEx(key, new PCWSTR(p), 0, type, data, cb);
        }
    }

    public static WIN32_ERROR EnumValue(HKEY key, uint index, char* name, ref uint cchName)
    {
        fixed (uint* c = &cchName)
        {
            return PInvoke.RegEnumValue(key, index, new PWSTR(name), c, null, null, null);
        }
    }

    public static WIN32_ERROR EnumKey(HKEY key, uint index, char* name, ref uint cchName)
    {
        fixed (uint* c = &cchName)
        {
            return PInvoke.RegEnumKeyEx(key, index, new PWSTR(name), c, null, default, null, null);
        }
    }

    public static WIN32_ERROR DeleteValue(HKEY key, string valueName)
    {
        fixed (char* p = valueName)
        {
            return PInvoke.RegDeleteValue(key, new PCWSTR(p));
        }
    }

    public static WIN32_ERROR DeleteTree(HKEY key, string subKey)
    {
        fixed (char* p = subKey)
        {
            return PInvoke.RegDeleteTree(key, new PCWSTR(p));
        }
    }
}
