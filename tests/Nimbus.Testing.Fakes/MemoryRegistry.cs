using Nimbus.Engine.Abstractions;

namespace Nimbus.Testing.Fakes;

/// <summary>
/// 메모리 레지스트리. hive는 "HKCU"/"HKLM", view는 "64"/"32"를 구분해 저장한다
/// (WOW6432Node 자동 리다이렉션은 흉내 내지 않는다: 모듈이 뷰를 명시해 읽고 쓰는지 확인하는 용도).
/// 키·값 이름은 대소문자를 구분하지 않는다.
/// </summary>
public sealed class MemoryRegistry : IRegistryReader, IRegistryWriter
{
    private static readonly string[] Hives = ["HKCU", "HKLM"];
    private static readonly string[] Views = ["64", "32"];

    private readonly Dictionary<string, (string Kind, byte[] Data)> _values = [];
    private readonly Dictionary<string, string> _names = [];
    private readonly Dictionary<string, string> _keyPaths = [];
    private readonly FaultInjector _faults;

    public MemoryRegistry(FaultInjector? faults = null) => _faults = faults ?? new FaultInjector();

    /// <summary>성공한 쓰기 기록. 형식 "set:HKCU|64|KEY|NAME" / "del:...".</summary>
    public List<string> WriteLog { get; } = [];

    private static string K(string hive, string view, string key, string name)
    {
        if (Array.IndexOf(Hives, hive) < 0) throw new ArgumentException($"알 수 없는 hive: {hive}", nameof(hive));
        if (Array.IndexOf(Views, view) < 0) throw new ArgumentException($"알 수 없는 view: {view}", nameof(view));
        return $"{hive}|{view}|{key.Trim('\\').ToUpperInvariant()}|{name.ToUpperInvariant()}";
    }

    public RegValue GetValue(string hive, string view, string key, string name) =>
        _values.TryGetValue(K(hive, view, key, name), out var v) ? new RegValue(true, v.Kind, v.Data.ToArray()) : new RegValue(false, null, null);

    public IReadOnlyList<string> GetValueNames(string hive, string view, string key)
    {
        var prefix = K(hive, view, key, "");
        return _values.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).Select(k => _names[k]).ToArray();
    }

    public IReadOnlyList<string> GetSubKeyNames(string hive, string view, string key)
    {
        var prefix = $"{hive}|{view}|{key.Trim('\\').ToUpperInvariant()}\\";
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (norm, original) in _keyPaths.Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal)))
        {
            var rest = original.Trim('\\')[(key.Trim('\\').Length + 1)..];
            var first = rest.Split('\\')[0];
            found.TryAdd(first, first);
        }
        return [.. found.Keys];
    }

    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    public bool KeyExists(string hive, string view, string key)
    {
        var prefix = K(hive, view, key, "");
        return _keys.Contains(prefix) || _values.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>값이 없는 표지 키를 만든다(RebootPending 등). 시드용이라 쓰기 기록에 남지 않는다.</summary>
    public MemoryRegistry SeedKey(string hive, string view, string key)
    {
        _keys.Add(K(hive, view, key, ""));
        _keyPaths[$"{hive}|{view}|{key.Trim('\\').ToUpperInvariant()}\\"] = key;
        return this;
    }

    public void SetValue(string hive, string view, string key, string name, string kind, byte[] data)
    {
        var k = K(hive, view, key, name);
        _faults.BeforeWrite();
        _values[k] = (kind, data.ToArray());
        _names[k] = name;
        _keyPaths[$"{hive}|{view}|{key.Trim('\\').ToUpperInvariant()}\\"] = key;
        WriteLog.Add($"set:{k}");
    }

    public void DeleteValue(string hive, string view, string key, string name)
    {
        var k = K(hive, view, key, name);
        _faults.BeforeWrite();
        _values.Remove(k);
        WriteLog.Add($"del:{k}");
    }

    /// <summary>시드용 설정. 장애 주입·쓰기 기록의 대상이 아니다.</summary>
    public MemoryRegistry Seed(string hive, string view, string key, string name, string kind, byte[] data)
    {
        var k = K(hive, view, key, name);
        _values[k] = (kind, data.ToArray());
        _names[k] = name;
        _keyPaths[$"{hive}|{view}|{key.Trim('\\').ToUpperInvariant()}\\"] = key;
        return this;
    }

    /// <summary>상태 비교용 정렬된 텍스트 스냅숏.</summary>
    public IReadOnlyList<string> Snapshot() =>
        _values.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value.Kind}:{Convert.ToHexString(p.Value.Data)}").ToArray();
}
