using System.Reflection;
using System.Text.Json;

namespace Nimbus.Definitions;

/// <summary>
/// descriptions 로더. 검증 순서: JSON → schemaVersion·minAppVersion → 스키마 → 매칭 키 검사.
/// 서명·최고 버전 확인은 호스트가 파일을 받을 때 하며, 이 클래스는 내용 검증만 맡는다. 하나라도 어기면 파일 전체를 거부한다.
/// </summary>
public static class DescriptionsLoader
{
    public const string DefinitionName = "descriptions";

    private static readonly Lazy<JsonSchemaValidator> Schema = new(() => new JsonSchemaValidator(JsonDocument.Parse(ReadBytes("descriptions.schema.json")).RootElement.Clone()));
    private static readonly Lazy<DescriptionsFile> Builtin = new(() => Parse(ReadBytes("descriptions.json"), new Version(1, 0, 0)));

    /// <summary>앱에 내장된 설명 DB(data/definitions/descriptions.json).</summary>
    public static DescriptionsFile BuiltinFile => Builtin.Value;

    public static DescriptionsFile Load(string path, Version appVersion)
    {
        byte[] data;
        try
        {
            data = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DefinitionRejectedException(DefinitionRejection.Unreadable, $"파일을 읽을 수 없습니다: {ex.Message}");
        }

        return Parse(data, appVersion);
    }

    /// <summary>바이트를 검증해 읽기 모델로 바꾼다. 거부는 <see cref="DefinitionRejectedException"/>.</summary>
    public static DescriptionsFile Parse(byte[] data, Version appVersion)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(data);
        }
        catch (JsonException ex)
        {
            throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, $"JSON이 올바르지 않습니다: {ex.Message}");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out var schemaVersion)
                || !schemaVersion.TryGetInt32(out var schema)
                || schema != DefinitionLoader.SupportedSchemaVersion)
            {
                throw new DefinitionRejectedException(DefinitionRejection.UnsupportedSchemaVersion, $"지원하지 않는 schemaVersion (지원: {DefinitionLoader.SupportedSchemaVersion})");
            }

            if (root.TryGetProperty("minAppVersion", out var min)
                && min.ValueKind == JsonValueKind.String
                && Version.TryParse(min.GetString(), out var minVersion)
                && appVersion < minVersion)
            {
                throw new DefinitionRejectedException(DefinitionRejection.AppTooOld, $"앱 버전 {appVersion}이(가) minAppVersion {minVersion}보다 낮습니다.");
            }

            var violations = Schema.Value.Validate(root);
            if (violations.Count > 0)
            {
                throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, string.Join("; ", violations.Take(5)));
            }

            DescriptionsFile file;
            try
            {
                file = JsonSerializer.Deserialize(root.GetRawText(), DefinitionsJsonContext.Default.DescriptionsFile)
                    ?? throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, "정의 파일이 null입니다.");
            }
            catch (JsonException ex)
            {
                throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, $"읽기 모델 변환 실패: {ex.Message}");
            }

            var errors = Check(file);
            if (errors.Count > 0)
            {
                throw new DefinitionRejectedException(DefinitionRejection.PolicyViolation, string.Join("; ", errors.Take(5)));
            }

            return file;
        }
    }

    /// <summary>스키마로 표현하지 못하는 검사: id 중복, 실행 파일명·경로 패턴 중 하나는 필수.</summary>
    private static List<string> Check(DescriptionsFile file)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in file.Entries)
        {
            if (!ids.Add(entry.Id))
            {
                errors.Add($"{entry.Id}: id 중복");
            }

            if (entry.Match.ExecutableNames is not { Count: > 0 } && entry.Match.PathPatterns is not { Count: > 0 })
            {
                errors.Add($"{entry.Id}: executableNames 또는 pathPatterns가 필요함");
            }
        }

        return errors;
    }

    private static byte[] ReadBytes(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"내장 리소스를 찾을 수 없습니다: {name}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
