using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Nimbus.Definitions;

// ---- 읽기 모델 ----

/// <summary>cpu-support 정의 파일(스키마 v1, F-17). ProcessorNameString에 대한 규칙 목록이며 위에서부터 처음 일치하는 규칙이 판정한다.</summary>
public sealed record CpuSupportFile(
    int SchemaVersion,
    string Name,
    string Version,
    DateTimeOffset IssuedAt,
    string MinAppVersion,
    IReadOnlyList<CpuSupportSource> Sources,
    IReadOnlyList<CpuSupportRule> Rules,
    IReadOnlyList<string>? Notes = null);

public sealed record CpuSupportSource(string Vendor, string Url, string VerifiedAt, string PageUpdatedAt);

public sealed record CpuSupportRule(string Id, string Vendor, string Verdict, string Pattern, string? Note = null);

/// <summary>health-thresholds 정의 파일(스키마 v1): OS 지원 종료 일자, Windows 11 요건 수치, 저장소 등급 기준.</summary>
public sealed record HealthThresholdsFile(
    int SchemaVersion,
    string Name,
    string Version,
    DateTimeOffset IssuedAt,
    string MinAppVersion,
    OsSupportThresholds OsSupport,
    Win11RequirementThresholds Win11Requirements,
    StorageThresholds Storage,
    IReadOnlyList<string>? Notes = null);

public sealed record OsSupportThresholds(Windows10Support Windows10);

public sealed record Windows10Support(string EndOfSupport, string ConsumerEsuEnd, ThresholdSource Source);

public sealed record Win11RequirementThresholds(int MinRamGb, int MinStorageGb, ThresholdSource Source);

public sealed record StorageThresholds(int ActionNeededFreePercent);

public sealed record ThresholdSource(string Url, string VerifiedAt);

// ---- 판정 ----

public enum CpuSupportVerdict { Supported, Unsupported, NotListed }

/// <summary>cpu-support 규칙으로 CPU 이름을 판정한다. 일치하는 규칙이 없으면 <see cref="CpuSupportVerdict.NotListed"/>(목록 업데이트 필요).</summary>
public sealed class CpuSupportMatcher
{
    internal static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(200);

    private readonly (Regex Pattern, CpuSupportVerdict Verdict)[] _rules;

    public CpuSupportMatcher(CpuSupportFile file) =>
        _rules = [.. file.Rules.Select(r => (new Regex(r.Pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout),
            r.Verdict == "supported" ? CpuSupportVerdict.Supported : CpuSupportVerdict.Unsupported))];

    public CpuSupportVerdict Evaluate(string? processorName)
    {
        if (string.IsNullOrWhiteSpace(processorName))
            return CpuSupportVerdict.NotListed;

        foreach (var (pattern, verdict) in _rules)
        {
            try
            {
                if (pattern.IsMatch(processorName))
                    return verdict;
            }
            catch (RegexMatchTimeoutException)
            {
                // 시간 초과한 규칙은 일치하지 않은 것으로 보고 다음 규칙으로 간다.
            }
        }

        return CpuSupportVerdict.NotListed;
    }
}

// ---- 로더 ----

/// <summary>
/// cpu-support 로더. 검증 순서: JSON → schemaVersion·minAppVersion → 스키마 → 규칙 검사(id 중복, 정규식 컴파일).
/// 서명·최고 버전 확인은 호스트가 파일을 받을 때 <see cref="DefinitionKeyRing"/>으로 하며, 이 클래스는 내용 검증만 맡는다.
/// </summary>
public static class CpuSupportLoader
{
    public const string DefinitionName = "cpu-support";

    private static readonly Lazy<CpuSupportFile> Builtin = new(() => Parse(DefinitionResources.ReadBytes("cpu-support.json"), new Version(1, 0, 0)));

    public static CpuSupportFile BuiltinFile => Builtin.Value;

    public static CpuSupportFile Load(string path, Version appVersion) => Parse(DefinitionResources.ReadFile(path), appVersion);

    public static CpuSupportFile Parse(byte[] data, Version appVersion)
    {
        var file = DefinitionResources.ParseValidated(data, appVersion, "cpu-support.schema.json", DefinitionsJsonContext.Default.CpuSupportFile);
        var errors = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in file.Rules)
        {
            if (!ids.Add(rule.Id))
                errors.Add($"{rule.Id}: id 중복");
            try
            {
                _ = new Regex(rule.Pattern, RegexOptions.CultureInvariant, CpuSupportMatcher.RegexTimeout);
            }
            catch (ArgumentException ex)
            {
                errors.Add($"{rule.Id}: 정규식 오류: {ex.Message}");
            }
        }

        foreach (var source in file.Sources)
        {
            if (!DateOnly.TryParse(source.VerifiedAt, out _) || !DateOnly.TryParse(source.PageUpdatedAt, out _))
                errors.Add($"{source.Vendor}: 확인일 형식 오류");
        }

        if (errors.Count > 0)
            throw new DefinitionRejectedException(DefinitionRejection.PolicyViolation, string.Join("; ", errors.Take(5)));

        return file;
    }
}

/// <summary>health-thresholds 로더. cpu-support와 같은 검증 순서를 쓰며 일자 값은 실제 날짜여야 한다.</summary>
public static class HealthThresholdsLoader
{
    public const string DefinitionName = "health-thresholds";

    private static readonly Lazy<HealthThresholdsFile> Builtin = new(() => Parse(DefinitionResources.ReadBytes("health-thresholds.json"), new Version(1, 0, 0)));

    public static HealthThresholdsFile BuiltinFile => Builtin.Value;

    public static HealthThresholdsFile Load(string path, Version appVersion) => Parse(DefinitionResources.ReadFile(path), appVersion);

    public static HealthThresholdsFile Parse(byte[] data, Version appVersion)
    {
        var file = DefinitionResources.ParseValidated(data, appVersion, "health-thresholds.schema.json", DefinitionsJsonContext.Default.HealthThresholdsFile);
        var w10 = file.OsSupport.Windows10;
        var errors = new List<string>();
        if (!DateOnly.TryParse(w10.EndOfSupport, out var end) || !DateOnly.TryParse(w10.ConsumerEsuEnd, out var esu))
            errors.Add("osSupport.windows10: 일자 형식 오류");
        else if (esu < end)
            errors.Add("osSupport.windows10: consumerEsuEnd가 endOfSupport보다 빠름");

        if (!DateOnly.TryParse(w10.Source.VerifiedAt, out _) || !DateOnly.TryParse(file.Win11Requirements.Source.VerifiedAt, out _))
            errors.Add("source.verifiedAt 형식 오류");

        if (errors.Count > 0)
            throw new DefinitionRejectedException(DefinitionRejection.PolicyViolation, string.Join("; ", errors));

        return file;
    }
}

internal static class DefinitionResources
{
    private static readonly Dictionary<string, JsonSchemaValidator> Schemas = [];

    public static byte[] ReadFile(string path)
    {
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DefinitionRejectedException(DefinitionRejection.Unreadable, $"파일을 읽을 수 없습니다: {ex.Message}");
        }
    }

    public static byte[] ReadBytes(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"내장 리소스를 찾을 수 없습니다: {name}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>JSON → schemaVersion·minAppVersion → 스키마 → 읽기 모델 변환까지 한다. 거부는 <see cref="DefinitionRejectedException"/>.</summary>
    public static T ParseValidated<T>(byte[] data, Version appVersion, string schemaResource, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
        where T : class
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

            JsonSchemaValidator validator;
            lock (Schemas)
            {
                if (!Schemas.TryGetValue(schemaResource, out validator!))
                    Schemas[schemaResource] = validator = new JsonSchemaValidator(JsonDocument.Parse(ReadBytes(schemaResource)).RootElement.Clone());
            }

            var violations = validator.Validate(root);
            if (violations.Count > 0)
                throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, string.Join("; ", violations.Take(5)));

            try
            {
                return JsonSerializer.Deserialize(root.GetRawText(), typeInfo)
                    ?? throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, "정의 파일이 null입니다.");
            }
            catch (JsonException ex)
            {
                throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, $"읽기 모델 변환 실패: {ex.Message}");
            }
        }
    }
}
