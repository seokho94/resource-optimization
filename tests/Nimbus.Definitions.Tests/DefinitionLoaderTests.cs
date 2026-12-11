using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Xunit;

namespace Nimbus.Definitions.Tests;

public sealed class DefinitionLoaderTests : IDisposable
{
    private readonly DefinitionTestEnv _env = new();

    public void Dispose() => _env.Dispose();

    private DefinitionRejection Rejected(DefinitionCandidate candidate, string appVersion = "1.0.0") =>
        Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader(appVersion).Verify(candidate)).Reason;

    [Fact]
    public void 정상_샘플은_받아들이고_최고_버전을_기록한다()
    {
        var sha = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(DefinitionTestEnv.SampleJson)));
        var candidate = _env.WriteSigned("ok", DefinitionTestEnv.SampleJson, sha);

        var rules = _env.CreateLoader().Verify(candidate);

        Assert.Equal("2026.12.01", rules.Version);
        Assert.Equal(9, rules.Rules.Count);
        Assert.Equal("2026.12.01", _env.HighWater.Get(DefinitionLoader.DefinitionName));
    }

    [Fact]
    public void 내용을_바꾸면_서명_검증에서_거부한다()
    {
        var candidate = _env.WriteSigned("tamper", DefinitionTestEnv.SampleJson);
        File.WriteAllText(candidate.JsonPath, DefinitionTestEnv.SampleJson.Replace("\"minAgeHours\": 24", "\"minAgeHours\": 0", StringComparison.Ordinal));

        Assert.Equal(DefinitionRejection.SignatureInvalid, Rejected(candidate));
    }

    [Fact]
    public void 서명을_바꾸거나_모르는_keyId면_거부한다()
    {
        var candidate = _env.WriteSigned("badsig", DefinitionTestEnv.SampleJson);
        var lines = File.ReadAllLines(candidate.SignaturePath);
        var forged = Convert.FromBase64String(lines[1]);
        forged[0] ^= 0xFF;
        File.WriteAllText(candidate.SignaturePath, $"{lines[0]}\n{Convert.ToBase64String(forged)}\n");
        Assert.Equal(DefinitionRejection.SignatureInvalid, Rejected(candidate));

        File.WriteAllText(candidate.SignaturePath, $"other-key\n{lines[1]}\n");
        Assert.Equal(DefinitionRejection.UnknownKey, Rejected(candidate));

        File.WriteAllText(candidate.SignaturePath, "형식이 틀림");
        Assert.Equal(DefinitionRejection.SignatureInvalid, Rejected(candidate));
    }

    [Fact]
    public void 서명이_없는_파일과_빈_키_목록은_거부한다()
    {
        var candidate = _env.WriteSigned("nosig", DefinitionTestEnv.SampleJson);
        File.Delete(candidate.SignaturePath);
        Assert.Equal(DefinitionRejection.Unreadable, Rejected(candidate));

        var signed = _env.WriteSigned("emptyring", DefinitionTestEnv.SampleJson);
        var loader = new DefinitionLoader(DefinitionKeyRing.Production, _env.HighWater, new Version(1, 0, 0));
        Assert.Equal(DefinitionRejection.UnknownKey, Assert.Throws<DefinitionRejectedException>(() => loader.Verify(signed)).Reason);
    }

    [Fact]
    public void 해시가_매니페스트와_다르면_거부한다()
    {
        var candidate = _env.WriteSigned("hash", DefinitionTestEnv.SampleJson, new string('0', 64));

        Assert.Equal(DefinitionRejection.HashMismatch, Rejected(candidate));
    }

    [Fact]
    public void 스키마_위반은_거부한다()
    {
        var unknownField = DefinitionTestEnv.Edit(r => r["extra"] = 1);
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(_env.WriteSigned("extra", unknownField)));

        var badRisk = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "temp.user")["risk"] = "high");
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(_env.WriteSigned("risk", badRisk)));

        var dotDot = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "app.discord.cache")["paths"] = new JsonArray("discord\\..\\..\\Cache"));
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(_env.WriteSigned("dotdot", dotDot)));

        var mediumDefault = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "temp.user")["risk"] = "medium");
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(_env.WriteSigned("medium", mediumDefault)));

        var machineUserRoot = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "temp.system")["root"] = "UserTemp");
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(_env.WriteSigned("scoperoot", machineUserRoot)));

        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(_env.WriteSigned("notjson", "{ 깨진")));
    }

    [Fact]
    public void 지원하지_않는_schemaVersion과_높은_minAppVersion은_거부한다()
    {
        var v2 = DefinitionTestEnv.Edit(r => r["schemaVersion"] = 2);
        Assert.Equal(DefinitionRejection.UnsupportedSchemaVersion, Rejected(_env.WriteSigned("v2", v2)));

        var newer = DefinitionTestEnv.Edit(r => r["minAppVersion"] = "2.0.0");
        var candidate = _env.WriteSigned("newer", newer);
        Assert.Equal(DefinitionRejection.AppTooOld, Rejected(candidate));
        Assert.Equal("2026.12.01", _env.CreateLoader("2.0.0").Verify(candidate).Version);
    }

    [Theory]
    [InlineData("L1: Windows\\Prefetch 하위", "LocalAppData", "Windows\\Prefetch\\Cache", 24, "L1")]
    [InlineData("V-2: 허용 목록 밖의 리프", "LocalAppData", "Vendor\\Data", 24, "V-2")]
    [InlineData("V-3: 개인 데이터 세그먼트", "RoamingAppData", "Vendor\\Cookies\\Cache", 24, "V-3")]
    [InlineData("V-4: AppData 바로 아래", "LocalAppData", "Cache", 24, "V-4")]
    [InlineData("V-1: 점 세그먼트", "RoamingAppData", "Vendor\\.\\Cache", 24, "V-1")]
    [InlineData("V-1: 슬래시 구분자", "RoamingAppData", "Vendor/Cache", 24, "V-1")]
    [InlineData("V-1: 첫 세그먼트 별표", "RoamingAppData", "*\\Cache", 24, "V-1")]
    [InlineData("V-1: 부분 별표", "RoamingAppData", "Ven*dor\\Cache", 24, "V-1")]
    [InlineData("V-1: profile 자리표시자(profiles 없음)", "LocalAppData", "{profile}\\Cache", 24, "V-1")]
    public void L1과_L2_완화_시도는_파일_전체를_거부한다(string 설명, string root, string path, int minAge, string code)
    {
        _ = 설명;
        var json = DefinitionTestEnv.Edit(r =>
        {
            var rule = DefinitionTestEnv.Rule(r, "app.discord.cache");
            rule["root"] = root;
            rule["paths"] = new JsonArray(path);
            rule["filters"]!["minAgeHours"] = minAge;
        });
        var candidate = _env.WriteSigned("policy", json);

        var ex = Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader().Verify(candidate));

        Assert.Equal(DefinitionRejection.PolicyViolation, ex.Reason);
        Assert.Contains(code, ex.Message, StringComparison.Ordinal);
        Assert.Null(_env.HighWater.Get(DefinitionLoader.DefinitionName));
    }

    [Fact]
    public void 시스템_범위_규칙은_24시간_미만_경과일을_거부한다()
    {
        var json = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "temp.system")["filters"]!["minAgeHours"] = 12);

        var ex = Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader().Verify(_env.WriteSigned("v6", json)));

        Assert.Equal(DefinitionRejection.PolicyViolation, ex.Reason);
        Assert.Contains("V-6", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void id_중복과_필터_패턴의_경로_문자와_탐지_경로의_탈출은_거부한다()
    {
        var duplicate = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "explorer.thumbcache")["id"] = "temp.user");
        Assert.Contains("V-7", Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader().Verify(_env.WriteSigned("dup", duplicate))).Message, StringComparison.Ordinal);

        var pattern = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "explorer.thumbcache")["filters"]!["include"] = new JsonArray("sub\\thumbcache_*.db"));
        Assert.Contains("V-5", Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader().Verify(_env.WriteSigned("pattern", pattern))).Message, StringComparison.Ordinal);

        var detect = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "app.discord.cache")["app"]!["detect"]!["anyPathExists"] = new JsonArray("..\\Secret"));
        Assert.Contains("V-1", Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader().Verify(_env.WriteSigned("detect", detect))).Message, StringComparison.Ordinal);

        var detectDot = DefinitionTestEnv.Edit(r => DefinitionTestEnv.Rule(r, "app.discord.cache")["app"]!["detect"]!["anyPathExists"] = new JsonArray("a\\.\\b"));
        Assert.Contains("V-1", Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader().Verify(_env.WriteSigned("detectdot", detectDot))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void 최고_기록보다_낮은_버전은_거부하고_같은_버전은_받아들인다()
    {
        var loader = _env.CreateLoader();
        loader.Verify(_env.WriteSigned("new", DefinitionTestEnv.Edit(r => r["version"] = "2026.12.05")));

        var old = _env.WriteSigned("old", DefinitionTestEnv.Edit(r => r["version"] = "2026.12.01"));
        Assert.Equal(DefinitionRejection.VersionRollback, Assert.Throws<DefinitionRejectedException>(() => loader.Verify(old)).Reason);

        var sameVersion = _env.WriteSigned("same", DefinitionTestEnv.Edit(r => r["version"] = "2026.12.05"));
        Assert.Equal("2026.12.05", loader.Verify(sameVersion).Version);
        Assert.Equal("2026.12.05", _env.HighWater.Get(DefinitionLoader.DefinitionName));
    }

    [Theory]
    [InlineData("2026.12.01", "2026.12.01", 0)]
    [InlineData("2026.12.01", "2026.12.01.0", 0)]
    [InlineData("2026.12.01.2", "2026.12.01.10", -1)]
    [InlineData("2027.01.01", "2026.12.31.9", 1)]
    public void 버전은_숫자_구간별로_비교한다(string a, string b, int expected) =>
        Assert.Equal(expected, Math.Sign(DefinitionVersion.Compare(a, b)));

    [Fact]
    public void 새_버전이_거부되면_이전_버전을_돌려준다()
    {
        var bad = _env.WriteSigned("new-bad", DefinitionTestEnv.Edit(r =>
        {
            r["version"] = "2026.12.10";
            DefinitionTestEnv.Rule(r, "app.discord.cache")["paths"] = new JsonArray("Windows\\Prefetch\\Cache");
            DefinitionTestEnv.Rule(r, "app.discord.cache")["root"] = "LocalAppData";
        }));
        var previous = _env.WriteSigned("previous", DefinitionTestEnv.SampleJson);

        var result = _env.CreateLoader().Load([bad, previous]);

        Assert.Equal(DefinitionSource.Candidate, result.Source);
        Assert.Equal(1, result.CandidateIndex);
        Assert.Equal("2026.12.01", result.Rules.Version);
        var rejection = Assert.Single(result.Rejections);
        Assert.Equal(("new-bad", DefinitionRejection.PolicyViolation), (rejection.Label, rejection.Reason));
    }

    [Fact]
    public void 서명이_깨진_새_버전은_이전_버전으로_대체된다()
    {
        var tampered = _env.WriteSigned("tampered", DefinitionTestEnv.Edit(r => r["version"] = "2026.12.10"));
        File.AppendAllText(tampered.JsonPath, " ");
        var previous = _env.WriteSigned("previous", DefinitionTestEnv.SampleJson);

        var result = _env.CreateLoader().Load([tampered, previous]);

        Assert.Equal(1, result.CandidateIndex);
        Assert.Equal(DefinitionRejection.SignatureInvalid, Assert.Single(result.Rejections).Reason);
    }

    [Fact]
    public void 모든_후보가_거부되면_내장_기본값을_돌려준다()
    {
        _env.HighWater.Set(DefinitionLoader.DefinitionName, "2027.01.01");
        var rollback = _env.WriteSigned("rollback", DefinitionTestEnv.SampleJson);
        var missing = new DefinitionCandidate("missing", Path.Combine(_env.Directory, "none.json"), Path.Combine(_env.Directory, "none.json.sig"));

        var result = _env.CreateLoader().Load([rollback, missing]);

        Assert.Equal(DefinitionSource.Builtin, result.Source);
        Assert.Same(BuiltinDefaults.CleanupRules, result.Rules);
        Assert.Equal(
            [DefinitionRejection.VersionRollback, DefinitionRejection.Unreadable],
            result.Rejections.Select(r => r.Reason).ToArray());
        Assert.Equal("2027.01.01", _env.HighWater.Get(DefinitionLoader.DefinitionName));
    }

    [Fact]
    public void 후보가_없어도_내장_기본값을_돌려주며_기본값은_자체_검사를_통과한다()
    {
        var result = _env.CreateLoader().Load([]);

        Assert.Equal(DefinitionSource.Builtin, result.Source);
        Assert.Empty(CleanupRulesPolicyChecker.Check(BuiltinDefaults.CleanupRules));
    }

    [Fact]
    public void 파일_기록은_재시작_뒤에도_최고_버전을_유지한다()
    {
        var path = Path.Combine(_env.Directory, "state", "highwater.json");
        _env.HighWater = new FileHighWaterStore(path);
        _env.CreateLoader().Verify(_env.WriteSigned("new", DefinitionTestEnv.Edit(r => r["version"] = "2026.12.05")));

        var reopened = new FileHighWaterStore(path);
        Assert.Equal("2026.12.05", reopened.Get(DefinitionLoader.DefinitionName));

        _env.HighWater = reopened;
        var old = _env.WriteSigned("old", DefinitionTestEnv.SampleJson);
        Assert.Equal(DefinitionRejection.VersionRollback, Assert.Throws<DefinitionRejectedException>(() => _env.CreateLoader().Verify(old)).Reason);
    }

    [Fact]
    public void 최고_기록_파일이_깨지면_빈_기록으로_보지_않고_거부한다()
    {
        var path = Path.Combine(_env.Directory, "highwater.json");
        File.WriteAllText(path, "깨진");
        _env.HighWater = new FileHighWaterStore(path);

        var result = _env.CreateLoader().Load([_env.WriteSigned("ok", DefinitionTestEnv.SampleJson)]);

        Assert.Equal(DefinitionSource.Builtin, result.Source);
        Assert.Equal(DefinitionRejection.Unreadable, Assert.Single(result.Rejections).Reason);
    }

    [Fact]
    public void 저장소의_샘플_정의_파일은_자체_검사를_통과한다()
    {
        var candidate = _env.WriteSigned("sample", DefinitionTestEnv.SampleJson);

        Assert.Empty(CleanupRulesPolicyChecker.Check(_env.CreateLoader().Verify(candidate)));
    }
}
