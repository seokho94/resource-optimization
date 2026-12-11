using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Platform.Windows.Registry;

/// <summary>
/// 엔진의 문자열 기반 레지스트리 인터페이스(hive "HKCU"/"HKLM", view "64"/"32", kind "REG_*")를
/// <see cref="IRegistry"/>에 연결한다. 모듈은 이 어댑터로만 레지스트리에 닿는다.
/// </summary>
public sealed class EngineRegistryAdapter(IRegistry registry) : IRegistryReader, IRegistryWriter
{
    public RegValue GetValue(string hive, string view, string key, string name)
    {
        RegistryValue v = registry.GetValue(Hive(hive), View(view), key, name);
        return v.Exists ? new RegValue(true, KindName(v.Kind), v.Bytes) : new RegValue(false, null, null);
    }

    public IReadOnlyList<string> GetValueNames(string hive, string view, string key) =>
        registry.GetValueNames(Hive(hive), View(view), key);

    public IReadOnlyList<string> GetSubKeyNames(string hive, string view, string key) =>
        registry.GetSubKeyNames(Hive(hive), View(view), key);

    public bool KeyExists(string hive, string view, string key) => registry.KeyExists(Hive(hive), View(view), key);

    public void SetValue(string hive, string view, string key, string name, string kind, byte[] data) =>
        registry.SetValue(Hive(hive), View(view), key, name, Kind(kind), data);

    public void DeleteValue(string hive, string view, string key, string name) =>
        registry.DeleteValue(Hive(hive), View(view), key, name);

    private static RegistryHiveId Hive(string hive) => hive switch
    {
        "HKCU" => RegistryHiveId.CurrentUser,
        "HKLM" => RegistryHiveId.LocalMachine,
        _ => throw new ArgumentException($"지원하지 않는 hive: {hive}", nameof(hive)),
    };

    private static RegistryViewId View(string view) => view switch
    {
        "64" => RegistryViewId.Registry64,
        "32" => RegistryViewId.Registry32,
        _ => throw new ArgumentException($"지원하지 않는 view: {view}", nameof(view)),
    };

    private static string KindName(RegistryValueType kind) => kind switch
    {
        RegistryValueType.String => "REG_SZ",
        RegistryValueType.ExpandString => "REG_EXPAND_SZ",
        RegistryValueType.Binary => "REG_BINARY",
        RegistryValueType.DWord => "REG_DWORD",
        RegistryValueType.MultiString => "REG_MULTI_SZ",
        RegistryValueType.QWord => "REG_QWORD",
        _ => "REG_" + kind.ToString().ToUpperInvariant(),
    };

    private static RegistryValueType Kind(string kind) => kind switch
    {
        "REG_SZ" => RegistryValueType.String,
        "REG_EXPAND_SZ" => RegistryValueType.ExpandString,
        "REG_BINARY" => RegistryValueType.Binary,
        "REG_DWORD" => RegistryValueType.DWord,
        "REG_MULTI_SZ" => RegistryValueType.MultiString,
        "REG_QWORD" => RegistryValueType.QWord,
        _ => throw new ArgumentException($"지원하지 않는 값 종류: {kind}", nameof(kind)),
    };
}
