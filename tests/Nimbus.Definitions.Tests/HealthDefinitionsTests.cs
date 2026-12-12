using System.Text;
using System.Text.Json.Nodes;
using Nimbus.Definitions;
using Xunit;

namespace Nimbus.Definitions.Tests;

/// <summary>F-17 정의 파일 cpu-support·health-thresholds: 스키마 검증, 서명 검증, 출처 URL·확인일, CPU 판정.</summary>
public sealed class HealthDefinitionsTests : IDisposable
{
    private static readonly Version App = new(1, 0, 0);
    private readonly DefinitionTestEnv _env = new();

    public void Dispose() => _env.Dispose();

    private static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", name));

    private static byte[] Edited(string file, Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(Read(file))!.AsObject();
        edit(root);
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    [Theory]
    [InlineData("cpu-support.json")]
    [InlineData("health-thresholds.json")]
    public void Shipped_file_passes_signature_and_schema_verification(string file)
    {
        var candidate = _env.WriteSigned(file.Replace(".json", ""), Read(file));
        var bytes = File.ReadAllBytes(candidate.JsonPath);

        _env.Keys.Verify(bytes, File.ReadAllText(candidate.SignaturePath)); // 서명 통과

        if (file.StartsWith("cpu", StringComparison.Ordinal))
            Assert.Equal("cpu-support", CpuSupportLoader.Parse(bytes, App).Name);
        else
            Assert.Equal("health-thresholds", HealthThresholdsLoader.Parse(bytes, App).Name);
    }

    [Fact]
    public void Tampered_file_fails_signature_verification()
    {
        var candidate = _env.WriteSigned("cpu-support", Read("cpu-support.json"));
        var tampered = File.ReadAllBytes(candidate.JsonPath).Concat(" "u8.ToArray()).ToArray();

        var ex = Assert.Throws<DefinitionRejectedException>(() => _env.Keys.Verify(tampered, File.ReadAllText(candidate.SignaturePath)));
        Assert.Equal(DefinitionRejection.SignatureInvalid, ex.Reason);
    }

    [Fact]
    public void Cpu_support_records_microsoft_learn_sources_with_verified_dates()
    {
        var file = CpuSupportLoader.BuiltinFile;
        Assert.Equal(["AMD", "Intel", "Qualcomm"], file.Sources.Select(s => s.Vendor).Order());
        Assert.All(file.Sources, s =>
        {
            Assert.StartsWith("https://learn.microsoft.com/en-us/windows-hardware/design/minimum/supported/", s.Url);
            Assert.Equal("2026-12-13", s.VerifiedAt);
        });
    }

    [Fact]
    public void Health_thresholds_has_os_support_dates_and_sources()
    {
        var w10 = HealthThresholdsLoader.BuiltinFile.OsSupport.Windows10;
        Assert.Equal("2025-10-14", w10.EndOfSupport);
        Assert.Equal("2026-10-13", w10.ConsumerEsuEnd);
        Assert.StartsWith("https://", w10.Source.Url);
        Assert.Equal("2026-12-13", w10.Source.VerifiedAt);
        Assert.Equal(4, HealthThresholdsLoader.BuiltinFile.Win11Requirements.MinRamGb);
        Assert.Equal(64, HealthThresholdsLoader.BuiltinFile.Win11Requirements.MinStorageGb);
    }

    [Theory]
    [InlineData("cpu-support.json")]
    [InlineData("health-thresholds.json")]
    public void Missing_required_field_is_rejected(string file)
    {
        var data = Edited(file, r => r.Remove("issuedAt"));
        var ex = Assert.Throws<DefinitionRejectedException>(() =>
            file.StartsWith("cpu", StringComparison.Ordinal) ? CpuSupportLoader.Parse(data, App) : HealthThresholdsLoader.Parse(data, App));
        Assert.Equal(DefinitionRejection.SchemaViolation, ex.Reason);
    }

    [Fact]
    public void Unknown_verdict_is_rejected_by_schema()
    {
        var data = Edited("cpu-support.json", r => r["rules"]![0]!["verdict"] = "maybe");
        Assert.Equal(DefinitionRejection.SchemaViolation, Assert.Throws<DefinitionRejectedException>(() => CpuSupportLoader.Parse(data, App)).Reason);
    }

    [Fact]
    public void Invalid_regex_and_duplicate_id_are_rejected()
    {
        var badRegex = Edited("cpu-support.json", r => r["rules"]![0]!["pattern"] = "([unclosed");
        Assert.Equal(DefinitionRejection.PolicyViolation, Assert.Throws<DefinitionRejectedException>(() => CpuSupportLoader.Parse(badRegex, App)).Reason);

        var dup = Edited("cpu-support.json", r => r["rules"]![1]!["id"] = (string)r["rules"]![0]!["id"]!);
        Assert.Equal(DefinitionRejection.PolicyViolation, Assert.Throws<DefinitionRejectedException>(() => CpuSupportLoader.Parse(dup, App)).Reason);
    }

    [Fact]
    public void Esu_end_before_support_end_is_rejected()
    {
        var data = Edited("health-thresholds.json", r => r["osSupport"]!["windows10"]!["consumerEsuEnd"] = "2024-01-01");
        Assert.Equal(DefinitionRejection.PolicyViolation, Assert.Throws<DefinitionRejectedException>(() => HealthThresholdsLoader.Parse(data, App)).Reason);
    }

    [Theory]
    [InlineData("Intel(R) Core(TM) i7-8700K CPU @ 3.70GHz", CpuSupportVerdict.Supported)]
    [InlineData("Intel(R) Core(TM) i5-1135G7 @ 2.40GHz", CpuSupportVerdict.Supported)]
    [InlineData("12th Gen Intel(R) Core(TM) i7-12700K", CpuSupportVerdict.Supported)]
    [InlineData("13th Gen Intel(R) Core(TM) i9-13900H", CpuSupportVerdict.Supported)]
    [InlineData("Intel(R) Core(TM) Ultra 7 155H", CpuSupportVerdict.Supported)]
    [InlineData("Intel(R) Core(TM) i7-7700K CPU @ 4.20GHz", CpuSupportVerdict.Unsupported)]
    [InlineData("Intel(R) Core(TM) i7-7800X CPU @ 3.50GHz", CpuSupportVerdict.Supported)]
    [InlineData("Intel(R) Core(TM) i5-4590 CPU @ 3.30GHz", CpuSupportVerdict.Unsupported)]
    [InlineData("Intel(R) Core(TM) i7 CPU 920 @ 2.67GHz", CpuSupportVerdict.NotListed)]
    [InlineData("AMD Ryzen 7 5800X 8-Core Processor", CpuSupportVerdict.Supported)]
    [InlineData("AMD Ryzen 5 PRO 4650U with Radeon Graphics", CpuSupportVerdict.Supported)]
    [InlineData("AMD Ryzen 7 1700 Eight-Core Processor", CpuSupportVerdict.Unsupported)]
    [InlineData("AMD Ryzen 5 2400G with Radeon Vega Graphics", CpuSupportVerdict.Unsupported)]
    [InlineData("AMD Ryzen 5 2600 Six-Core Processor", CpuSupportVerdict.Supported)]
    [InlineData("Snapdragon(R) 8cx Gen 3", CpuSupportVerdict.Supported)]
    [InlineData("Intel(R) Xeon(R) CPU E5-2680 v4 @ 2.40GHz", CpuSupportVerdict.NotListed)]
    [InlineData("", CpuSupportVerdict.NotListed)]
    public void Cpu_matcher_classifies_processor_names(string name, CpuSupportVerdict expected)
    {
        Assert.Equal(expected, new CpuSupportMatcher(CpuSupportLoader.BuiltinFile).Evaluate(name));
    }
}
