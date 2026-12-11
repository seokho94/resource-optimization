using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Registry;

namespace Nimbus.Platform.Windows.Registry;

/// <summary><see cref="IRegistry"/>의 CsWin32 구현. 64/32비트 뷰는 KEY_WOW64_*로 명시하고 값 종류를 보존한다.</summary>
public sealed unsafe class WindowsRegistry : IRegistry
{
    public RegistryValue GetValue(RegistryHiveId hive, RegistryViewId view, string subKey, string valueName)
    {
        WIN32_ERROR open = Native.Open(Root(hive), subKey, 0, REG_SAM_FLAGS.KEY_QUERY_VALUE | ViewFlag(view), out HKEY key);
        if (open == WIN32_ERROR.ERROR_FILE_NOT_FOUND || open == WIN32_ERROR.ERROR_PATH_NOT_FOUND)
            return new RegistryValue(RegistryReadStatus.KeyNotFound, RegistryValueType.None, []);
        ThrowIfError(open, "RegOpenKeyEx");

        try
        {
            uint size = 0;
            REG_VALUE_TYPE type;
            WIN32_ERROR rc = Native.Query(key, valueName, &type, null, &size);
            // 크기 조회와 읽기 사이에 값이 커질 수 있으므로 ERROR_MORE_DATA면 재시도한다.
            for (int attempt = 0; attempt < 8; attempt++)
            {
                if (rc == WIN32_ERROR.ERROR_FILE_NOT_FOUND)
                    return new RegistryValue(RegistryReadStatus.ValueNotFound, RegistryValueType.None, []);
                if (rc != WIN32_ERROR.ERROR_SUCCESS && rc != WIN32_ERROR.ERROR_MORE_DATA)
                    ThrowIfError(rc, "RegQueryValueEx");

                byte[] buffer = new byte[size];
                fixed (byte* p = buffer)
                {
                    uint cb = size;
                    rc = Native.Query(key, valueName, &type, p, &cb);
                    if (rc == WIN32_ERROR.ERROR_SUCCESS)
                    {
                        if (cb != buffer.Length)
                            Array.Resize(ref buffer, (int)cb);
                        return new RegistryValue(RegistryReadStatus.Found, (RegistryValueType)(uint)type, buffer);
                    }
                    if (rc == WIN32_ERROR.ERROR_FILE_NOT_FOUND)
                        return new RegistryValue(RegistryReadStatus.ValueNotFound, RegistryValueType.None, []);
                    if (rc == WIN32_ERROR.ERROR_MORE_DATA)
                        size = cb;
                }
            }
            throw new InvalidOperationException("RegQueryValueEx: 값 크기가 계속 바뀌어 읽지 못했다.");
        }
        finally
        {
            PInvoke.RegCloseKey(key);
        }
    }

    public void SetValue(RegistryHiveId hive, RegistryViewId view, string subKey, string valueName, RegistryValueType kind, ReadOnlySpan<byte> data)
    {
        WIN32_ERROR create = Native.Create(
            Root(hive), subKey, 0, REG_OPEN_CREATE_OPTIONS.REG_OPTION_NON_VOLATILE,
            REG_SAM_FLAGS.KEY_SET_VALUE | ViewFlag(view), out HKEY key);
        ThrowIfError(create, "RegCreateKeyEx");

        try
        {
            fixed (byte* p = data)
            {
                ThrowIfError(Native.SetValue(key, valueName, (REG_VALUE_TYPE)(uint)kind, p, (uint)data.Length), "RegSetValueEx");
            }
        }
        finally
        {
            PInvoke.RegCloseKey(key);
        }
    }

    public bool DeleteValue(RegistryHiveId hive, RegistryViewId view, string subKey, string valueName)
    {
        WIN32_ERROR open = Native.Open(Root(hive), subKey, 0, REG_SAM_FLAGS.KEY_SET_VALUE | ViewFlag(view), out HKEY key);
        if (open == WIN32_ERROR.ERROR_FILE_NOT_FOUND || open == WIN32_ERROR.ERROR_PATH_NOT_FOUND)
            return false;
        ThrowIfError(open, "RegOpenKeyEx");

        try
        {
            WIN32_ERROR rc = Native.DeleteValue(key, valueName);
            if (rc == WIN32_ERROR.ERROR_FILE_NOT_FOUND)
                return false;
            ThrowIfError(rc, "RegDeleteValue");
            return true;
        }
        finally
        {
            PInvoke.RegCloseKey(key);
        }
    }

    public IReadOnlyList<string> GetValueNames(RegistryHiveId hive, RegistryViewId view, string subKey)
    {
        WIN32_ERROR open = Native.Open(Root(hive), subKey, 0, REG_SAM_FLAGS.KEY_QUERY_VALUE | ViewFlag(view), out HKEY key);
        if (open == WIN32_ERROR.ERROR_FILE_NOT_FOUND || open == WIN32_ERROR.ERROR_PATH_NOT_FOUND)
            return [];
        ThrowIfError(open, "RegOpenKeyEx");

        try
        {
            var names = new List<string>();
            char* buffer = stackalloc char[16384]; // 값 이름 최대 길이 16,383자 + NUL
            for (uint index = 0; ; index++)
            {
                uint cch = 16384;
                WIN32_ERROR rc = Native.EnumValue(key, index, buffer, ref cch);
                if (rc == WIN32_ERROR.ERROR_NO_MORE_ITEMS)
                    break;
                ThrowIfError(rc, "RegEnumValue");
                if (cch > 0) // 기본값(이름 없음)은 제외한다.
                    names.Add(new string(buffer, 0, (int)cch));
            }
            return names;
        }
        finally
        {
            PInvoke.RegCloseKey(key);
        }
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryHiveId hive, RegistryViewId view, string subKey)
    {
        WIN32_ERROR open = Native.Open(Root(hive), subKey, 0, REG_SAM_FLAGS.KEY_ENUMERATE_SUB_KEYS | ViewFlag(view), out HKEY key);
        if (open == WIN32_ERROR.ERROR_FILE_NOT_FOUND || open == WIN32_ERROR.ERROR_PATH_NOT_FOUND)
            return [];
        ThrowIfError(open, "RegOpenKeyEx");

        try
        {
            var names = new List<string>();
            char* buffer = stackalloc char[256]; // 키 이름 최대 255자 + NUL
            for (uint index = 0; ; index++)
            {
                uint cch = 256;
                WIN32_ERROR rc = Native.EnumKey(key, index, buffer, ref cch);
                if (rc == WIN32_ERROR.ERROR_NO_MORE_ITEMS)
                    break;
                ThrowIfError(rc, "RegEnumKeyEx");
                names.Add(new string(buffer, 0, (int)cch));
            }
            return names;
        }
        finally
        {
            PInvoke.RegCloseKey(key);
        }
    }

    public bool KeyExists(RegistryHiveId hive, RegistryViewId view, string subKey)
    {
        WIN32_ERROR open = Native.Open(Root(hive), subKey, 0, REG_SAM_FLAGS.KEY_QUERY_VALUE | ViewFlag(view), out HKEY key);
        if (open == WIN32_ERROR.ERROR_FILE_NOT_FOUND || open == WIN32_ERROR.ERROR_PATH_NOT_FOUND)
            return false;
        ThrowIfError(open, "RegOpenKeyEx");
        PInvoke.RegCloseKey(key);
        return true;
    }

    public bool DeleteKeyTree(RegistryHiveId hive, RegistryViewId view, string subKey)
    {
        // RegDeleteTree는 열린 키 아래만 지우므로 부모 키를 열고, 마지막 세그먼트를 지운다.
        // 최상위 키 자체를 지우는 요청(빈 subKey)은 거부한다.
        string trimmed = subKey.Trim('\\');
        if (trimmed.Length == 0)
            throw new ArgumentException("루트 키는 지울 수 없다.", nameof(subKey));

        int slash = trimmed.LastIndexOf('\\');
        string parent = slash < 0 ? string.Empty : trimmed[..slash];
        string leaf = slash < 0 ? trimmed : trimmed[(slash + 1)..];

        WIN32_ERROR open = Native.Open(Root(hive), parent, 0, REG_SAM_FLAGS.KEY_READ | REG_SAM_FLAGS.KEY_WRITE | (REG_SAM_FLAGS)0x10000 /* DELETE */ | ViewFlag(view), out HKEY key);
        if (open == WIN32_ERROR.ERROR_FILE_NOT_FOUND || open == WIN32_ERROR.ERROR_PATH_NOT_FOUND)
            return false;
        ThrowIfError(open, "RegOpenKeyEx");

        try
        {
            WIN32_ERROR rc = Native.DeleteTree(key, leaf);
            if (rc == WIN32_ERROR.ERROR_FILE_NOT_FOUND)
                return false;
            ThrowIfError(rc, "RegDeleteTree");
            return true;
        }
        finally
        {
            PInvoke.RegCloseKey(key);
        }
    }

    private static HKEY Root(RegistryHiveId hive) => hive switch
    {
        RegistryHiveId.ClassesRoot => HKEY.HKEY_CLASSES_ROOT,
        RegistryHiveId.CurrentUser => HKEY.HKEY_CURRENT_USER,
        RegistryHiveId.LocalMachine => HKEY.HKEY_LOCAL_MACHINE,
        RegistryHiveId.Users => HKEY.HKEY_USERS,
        _ => throw new ArgumentOutOfRangeException(nameof(hive)),
    };

    private static REG_SAM_FLAGS ViewFlag(RegistryViewId view) => view switch
    {
        RegistryViewId.Registry64 => REG_SAM_FLAGS.KEY_WOW64_64KEY,
        RegistryViewId.Registry32 => REG_SAM_FLAGS.KEY_WOW64_32KEY,
        _ => throw new ArgumentOutOfRangeException(nameof(view)),
    };

    private static void ThrowIfError(WIN32_ERROR error, string api)
    {
        if (error != WIN32_ERROR.ERROR_SUCCESS)
            throw new System.ComponentModel.Win32Exception((int)error, $"{api} 실패(Win32 오류 {(uint)error}).");
    }
}
