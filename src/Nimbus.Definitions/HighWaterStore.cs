using System.Text.Json;

namespace Nimbus.Definitions;

/// <summary>정의 이름별로 지금까지 받아들인 최고 버전 기록(롤백 방지).</summary>
public interface IHighWaterStore
{
    string? Get(string name);

    void Set(string name, string version);
}

/// <summary>메모리 기록(테스트·임시용).</summary>
public sealed class InMemoryHighWaterStore : IHighWaterStore
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    public string? Get(string name) => _values.GetValueOrDefault(name);

    public void Set(string name, string version) => _values[name] = version;
}

/// <summary>JSON 파일 기록(<c>highwater.json</c>: 이름 → 버전). 쓸 때는 임시 파일로 쓴 뒤 교체한다. 읽을 수 없는 파일은 예외로 알린다(빈 기록으로 취급하면 롤백이 열린다).</summary>
public sealed class FileHighWaterStore(string path) : IHighWaterStore
{
    public string? Get(string name) => Read().GetValueOrDefault(name);

    public void Set(string name, string version)
    {
        var values = Read();
        values[name] = version;
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(values, DefinitionsJsonContext.Default.DictionaryStringString));
        File.Move(temp, path, overwrite: true);
    }

    private Dictionary<string, string> Read()
    {
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(path), DefinitionsJsonContext.Default.DictionaryStringString)
                ?? throw new InvalidDataException("최고 버전 기록이 null입니다.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("최고 버전 기록을 읽을 수 없습니다.", ex);
        }
    }
}
