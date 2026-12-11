using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Nimbus.Definitions;

/// <summary>검증할 정의 파일 한 벌. <paramref name="ExpectedSha256"/>는 매니페스트의 <c>definitions[].sha256</c>(없으면 해시 단계를 건너뛴다).</summary>
public sealed record DefinitionCandidate(string Label, string JsonPath, string SignaturePath, string? ExpectedSha256 = null);

public enum DefinitionSource
{
    /// <summary>후보 목록 중 하나(<see cref="DefinitionLoadResult.CandidateIndex"/>).</summary>
    Candidate,

    /// <summary>모든 후보가 거부돼 코드에 내장된 기본값을 썼다.</summary>
    Builtin,
}

public sealed record DefinitionLoadResult(
    CleanupRulesFile Rules,
    DefinitionSource Source,
    int CandidateIndex,
    IReadOnlyList<DefinitionRejectionRecord> Rejections);

/// <summary>
/// cleanup-rules 로더(architecture 7.3·7.4). 검증 순서: 서명 → SHA-256 → schemaVersion·minAppVersion → 스키마 → L1·L2 → 최고 버전(롤백 방지).
/// 후보를 새 것부터 차례로 시도하고 모두 거부되면 내장 기본값을 쓴다. 받아들인 버전은 최고 기록에 올린다.
/// </summary>
public sealed class DefinitionLoader(DefinitionKeyRing keys, IHighWaterStore highWater, Version appVersion)
{
    public const string DefinitionName = "cleanup-rules";
    public const int SupportedSchemaVersion = 1;

    private static readonly Lazy<JsonSchemaValidator> Schema = new(LoadSchema);

    /// <summary>후보를 순서대로 검증해 처음 통과한 것을 돌려준다. 모두 거부되면 <see cref="BuiltinDefaults.CleanupRules"/>.</summary>
    public DefinitionLoadResult Load(IReadOnlyList<DefinitionCandidate> candidates)
    {
        var rejections = new List<DefinitionRejectionRecord>();
        for (var i = 0; i < candidates.Count; i++)
        {
            try
            {
                var rules = Verify(candidates[i]);
                return new DefinitionLoadResult(rules, DefinitionSource.Candidate, i, rejections);
            }
            catch (DefinitionRejectedException ex)
            {
                rejections.Add(new DefinitionRejectionRecord(candidates[i].Label, ex.Reason, ex.Message));
            }
        }

        return new DefinitionLoadResult(BuiltinDefaults.CleanupRules, DefinitionSource.Builtin, -1, rejections);
    }

    /// <summary>후보 하나를 검증하고 통과하면 최고 버전을 갱신한다. 거부는 <see cref="DefinitionRejectedException"/>.</summary>
    public CleanupRulesFile Verify(DefinitionCandidate candidate)
    {
        byte[] data;
        string signatureText;
        try
        {
            data = File.ReadAllBytes(candidate.JsonPath);
            signatureText = Encoding.UTF8.GetString(File.ReadAllBytes(candidate.SignaturePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new DefinitionRejectedException(DefinitionRejection.Unreadable, $"파일을 읽을 수 없습니다: {ex.Message}");
        }

        // 1. 서명
        keys.Verify(data, signatureText);

        // 2. SHA-256
        if (candidate.ExpectedSha256 is { } expected
            && !string.Equals(Convert.ToHexString(SHA256.HashData(data)), expected.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new DefinitionRejectedException(DefinitionRejection.HashMismatch, "SHA-256이 매니페스트 값과 다릅니다.");
        }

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

            // 3. schemaVersion · minAppVersion (스키마 검증 전에 호환 여부만 먼저 본다)
            CheckCompatibility(root);

            // 4. 스키마
            var violations = Schema.Value.Validate(root);
            if (violations.Count > 0)
            {
                throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, string.Join("; ", violations.Take(5)));
            }

            CleanupRulesFile file;
            try
            {
                file = JsonSerializer.Deserialize(root.GetRawText(), DefinitionsJsonContext.Default.CleanupRulesFile)
                    ?? throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, "정의 파일이 null입니다.");
            }
            catch (JsonException ex)
            {
                throw new DefinitionRejectedException(DefinitionRejection.SchemaViolation, $"읽기 모델 변환 실패: {ex.Message}");
            }

            // 5. L1·L2 완화 항목 거부
            var policyErrors = CleanupRulesPolicyChecker.Check(file);
            if (policyErrors.Count > 0)
            {
                throw new DefinitionRejectedException(DefinitionRejection.PolicyViolation, string.Join("; ", policyErrors.Take(5)));
            }

            // 6. 버전 최고 기록(롤백 방지)
            AcceptVersion(file.Version);
            return file;
        }
    }

    private void CheckCompatibility(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("schemaVersion", out var schemaVersion)
            || !schemaVersion.TryGetInt32(out var schema)
            || schema != SupportedSchemaVersion)
        {
            throw new DefinitionRejectedException(DefinitionRejection.UnsupportedSchemaVersion, $"지원하지 않는 schemaVersion (지원: {SupportedSchemaVersion})");
        }

        if (root.TryGetProperty("minAppVersion", out var min)
            && min.ValueKind == JsonValueKind.String
            && Version.TryParse(min.GetString(), out var minVersion)
            && appVersion < minVersion)
        {
            throw new DefinitionRejectedException(DefinitionRejection.AppTooOld, $"앱 버전 {appVersion}이(가) minAppVersion {minVersion}보다 낮습니다.");
        }
    }

    private void AcceptVersion(string version)
    {
        string? recorded;
        try
        {
            recorded = highWater.Get(DefinitionName);
        }
        catch (InvalidDataException ex)
        {
            throw new DefinitionRejectedException(DefinitionRejection.Unreadable, ex.Message);
        }

        if (recorded is not null && DefinitionVersion.Compare(version, recorded) < 0)
        {
            throw new DefinitionRejectedException(DefinitionRejection.VersionRollback, $"버전 {version}이(가) 최고 기록 {recorded}보다 낮습니다.");
        }

        if (recorded is null || DefinitionVersion.Compare(version, recorded) > 0)
        {
            highWater.Set(DefinitionName, version);
        }
    }

    private static JsonSchemaValidator LoadSchema()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("cleanup-rules.schema.json")
            ?? throw new InvalidOperationException("내장 스키마 리소스를 찾을 수 없습니다.");
        return new JsonSchemaValidator(JsonDocument.Parse(stream).RootElement.Clone());
    }
}
