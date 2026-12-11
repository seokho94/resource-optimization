using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Nimbus.Definitions;

namespace Nimbus.Definitions.Tests;

/// <summary>테스트 전용 키(운영 키와 무관)로 정의 파일을 서명하고 로더를 만드는 도우미.</summary>
internal sealed class DefinitionTestEnv : IDisposable
{
    public const string KeyId = "test-key";

    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public DefinitionTestEnv()
    {
        Directory = Path.Combine(Path.GetTempPath(), "nimbus-defs-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(Directory);
        Keys = new DefinitionKeyRing(new Dictionary<string, byte[]> { [KeyId] = _key.ExportSubjectPublicKeyInfo() });
        HighWater = new InMemoryHighWaterStore();
    }

    public string Directory { get; }

    public DefinitionKeyRing Keys { get; }

    public IHighWaterStore HighWater { get; set; }

    public static string SampleJson => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "cleanup-rules.json"));

    public DefinitionLoader CreateLoader(string appVersion = "1.0.0") => new(Keys, HighWater, Version.Parse(appVersion));

    /// <summary>샘플을 JsonNode로 고쳐 문자열로 돌려준다.</summary>
    public static string Edit(Action<JsonObject> edit, string? json = null)
    {
        var root = JsonNode.Parse(json ?? SampleJson)!.AsObject();
        edit(root);
        return root.ToJsonString();
    }

    public static JsonObject Rule(JsonObject root, string id) =>
        root["rules"]!.AsArray().Select(n => n!.AsObject()).Single(r => (string)r["id"]! == id);

    /// <summary>파일과 .sig를 쓰고 후보를 돌려준다. <paramref name="sha256"/>가 null이면 해시 단계를 건너뛴다.</summary>
    public DefinitionCandidate WriteSigned(string label, string json, string? sha256 = null)
    {
        var path = Path.Combine(Directory, label + ".json");
        var bytes = new UTF8Encoding(false).GetBytes(json);
        File.WriteAllBytes(path, bytes);
        var signature = _key.SignData(bytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        File.WriteAllText(path + ".sig", $"{KeyId}\n{Convert.ToBase64String(signature)}\n");
        return new DefinitionCandidate(label, path, path + ".sig", sha256);
    }

    public void Dispose()
    {
        _key.Dispose();
        try
        {
            System.IO.Directory.Delete(Directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
