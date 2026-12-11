using System.Reflection;
using System.Text.Json;
using Nimbus.Core.Paths;
using Nimbus.Core.Policy;

namespace Nimbus.Definitions;

/// <summary>
/// registry-map 로더. 검증 순서: JSON → schemaVersion·minAppVersion → 스키마 → L1·L2.
/// 서명·최고 버전 확인은 cleanup-rules 로더와 같은 방식으로 호스트가 파일을 받을 때 하며, 이 클래스는 내용 검증만 맡는다.
/// 하나라도 어기면 파일 전체를 거부한다.
/// </summary>
public static class RegistryMapLoader
{
    public const string DefinitionName = "registry-map";

    private static readonly Lazy<JsonSchemaValidator> Schema = new(() => new JsonSchemaValidator(JsonDocument.Parse(ReadBytes("registry-map.schema.json")).RootElement.Clone()));
    private static readonly Lazy<RegistryMapFile> Builtin = new(() => Parse(ReadBytes("registry-map.json"), new Version(1, 0, 0)));

    /// <summary>앱에 내장된 매핑 표(data/definitions/registry-map.json).</summary>
    public static RegistryMapFile BuiltinMap => Builtin.Value;

    public static RegistryMapFile Load(string path, Version appVersion)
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
    public static RegistryMapFile Parse(byte[] data, Version appVersion)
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

            RegistryMapFile file;
            try
            {
                file = JsonSerializer.Deserialize(root.GetRawText(), DefinitionsJsonContext.Default.RegistryMapFile)
                    ?? throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, "정의 파일이 null입니다.");
            }
            catch (JsonException ex)
            {
                throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, $"읽기 모델 변환 실패: {ex.Message}");
            }

            var errors = RegistryMapPolicyChecker.Check(file);
            if (errors.Count > 0)
            {
                throw new DefinitionRejectedException(DefinitionRejection.PolicyViolation, string.Join("; ", errors.Take(5)));
            }

            return file;
        }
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

/// <summary>스키마로 표현하지 못하는 L1·L2 검사. 변경 대상 키는 L2 허용 접두어 안이어야 하고 L1 거부 대상이면 안 된다.</summary>
public static class RegistryMapPolicyChecker
{
    public static IReadOnlyList<string> Check(RegistryMapFile file)
    {
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var setting in file.Settings)
        {
            if (!ids.Add(setting.Id))
            {
                errors.Add($"{setting.Id}: id 중복");
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in setting.Entries)
            {
                var full = entry.Hive + "\\" + entry.Key;
                if (entry.MaxBuild is { } max && max < entry.MinBuild)
                {
                    errors.Add($"{setting.Id}: maxBuild가 minBuild보다 작음");
                }

                if (L1Rules.IsDeniedRegistryKey(full))
                {
                    errors.Add($"{setting.Id}: L1 거부 대상 키: {full}");
                }
                else if (!L2Rules.IsAllowedRegistryKey(full))
                {
                    errors.Add($"{setting.Id}: L2 허용 키 접두어 밖: {full}");
                }

                if (!seen.Add($"{entry.Key}|{entry.Value}|{entry.MinBuild}|{entry.MaxBuild}"))
                {
                    errors.Add($"{setting.Id}: 같은 값이 중복 정의됨: {entry.Value}");
                }
            }

            // 정책 키는 읽기 전용이라 L2 허용 목록은 보지 않지만 형식이 올바른 키여야 한다.
            foreach (var policy in setting.PolicyKeys ?? [])
            {
                if (!RegistryKeyNormalizer.Normalize(policy.Hive + "\\" + policy.Key).IsValid)
                {
                    errors.Add($"{setting.Id}: 정책 키 형식 오류: {policy.Key}");
                }
            }
        }

        return errors;
    }
}
