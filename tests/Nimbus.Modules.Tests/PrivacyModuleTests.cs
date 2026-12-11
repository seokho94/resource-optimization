using Xunit;
using System.Text;
using System.Text.Json.Nodes;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Privacy;
using Nimbus.Testing.Fakes;

namespace Nimbus.Modules.Tests;

internal static class PrivacySeeds
{
    public const string AdKey = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";
    public const string CdmKey = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    public const string PrivacyKey = @"Software\Microsoft\Windows\CurrentVersion\Privacy";

    public static byte[] Dword(uint v) => BitConverter.GetBytes(v);

    /// <summary>일부는 켜짐(1), 일부는 값 없음, 일부는 이미 꺼짐(0)이다. 롤백 후 값 없음은 다시 없어져야 한다.</summary>
    public static void Seed(ModuleTestEnvironment env)
    {
        env.Registry.Seed("HKCU", "64", AdKey, "Enabled", "REG_DWORD", Dword(1));
        env.Registry.Seed("HKCU", "64", CdmKey, "SubscribedContent-338393Enabled", "REG_DWORD", Dword(1));
        env.Registry.Seed("HKCU", "64", CdmKey, "SubscribedContent-353694Enabled", "REG_DWORD", Dword(0));
        env.Registry.Seed("HKCU", "64", CdmKey, "RotatingLockScreenOverlayEnabled", "REG_DWORD", Dword(1));
        env.Registry.Seed("HKCU", "64", @"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut", "REG_DWORD", Dword(0));
        env.Registry.Seed("HKCU", "64", @"Software\Unrelated", "Other", "REG_SZ", [5, 0]);
    }
}

public class PrivacyModuleRoundTripTests : ModuleRoundTripTests<PrivacyModule>
{
    protected override PrivacyModule CreateModule() => new();

    protected override void Seed(ModuleTestEnvironment env) => PrivacySeeds.Seed(env);
}

public class PrivacyModuleTests
{
    private static async Task<(ScanResult Scan, ModuleTestEnvironment Env)> ScanAsync(Action<ModuleTestEnvironment>? seed = null)
    {
        var env = new ModuleTestEnvironment();
        PrivacySeeds.Seed(env);
        seed?.Invoke(env);
        var scan = await new PrivacyModule().ScanAsync(env.CreateScanContext(), CancellationToken.None);
        return (scan, env);
    }

    [Fact]
    public async Task Apply_SetsOffValues_AndRollbackRestoresExistingAndMissing()
    {
        var env = new ModuleTestEnvironment();
        PrivacySeeds.Seed(env);
        var module = new PrivacyModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var selection = new Selection([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
        var plan = await module.PreviewAsync(scan, selection, env.CreatePreviewContext(), CancellationToken.None);
        var ctx = env.CreateMutationContext();
        var before = env.Snapshot();

        var backups = new List<(PlannedChange, BackupRecord)>();
        foreach (var c in plan.Changes)
        {
            var backup = await module.CaptureAsync(c, ctx, CancellationToken.None);
            backups.Add((c, backup));
            Assert.True((await module.ApplyAsync(c, ctx, CancellationToken.None)).Success);
        }

        Assert.Equal(0u, BitConverter.ToUInt32(env.Registry.GetValue("HKCU", "64", PrivacySeeds.AdKey, "Enabled").Bytes!));
        Assert.Equal(1u, BitConverter.ToUInt32(env.Registry.GetValue("HKCU", "64", @"Control Panel\International\User Profile", "HttpAcceptLanguageOptOut").Bytes!));
        // 값이 없던 항목(맞춤형 환경)은 이제 있다.
        Assert.True(env.Registry.GetValue("HKCU", "64", PrivacySeeds.PrivacyKey, "TailoredExperiencesWithDiagnosticDataEnabled").Exists);

        foreach (var (change, backup) in Enumerable.Reverse(backups))
        {
            var token = new RollbackToken(env.SessionId, change.ItemId, module.Descriptor.Id, change.Scope, TargetKeys.Of(change.Target), backup.Sha256, change.Rollback, env.Clock.UtcNow);
            var rb = await module.RollbackAsync(new RollbackRequest(token, backup, null, ConflictResolution.OverwriteConfirmedByUser, "rb-1"), ctx, CancellationToken.None);
            Assert.Equal(RollbackStatus.RolledBack, rb.Status);
        }

        Assert.Equal(before, env.Snapshot());
    }

    [Fact]
    public async Task Scan_AlreadyOffSetting_IsMarkedAppliedAndNotSelected()
    {
        var (scan, _) = await ScanAsync(env => env.Registry.Seed("HKCU", "64", PrivacySeeds.CdmKey, "SubscribedContent-338389Enabled", "REG_DWORD", PrivacySeeds.Dword(0)));
        var item = scan.Items.Single(i => i.TargetId == "privacy.tipsNotifications:SubscribedContent-338389Enabled");
        Assert.Contains(PrivacyModule.AppliedBadge, item.Badges);
        Assert.False(item.DefaultSelected);
        Assert.Null(item.Proposed);
    }

    [Fact]
    public async Task OrgPolicy_BlocksSelection()
    {
        var (scan, env) = await ScanAsync(e => e.Registry.Seed("HKLM", "64", @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", "REG_DWORD", PrivacySeeds.Dword(1)));
        var item = scan.Items.Single(i => i.TargetId == "privacy.advertisingId:Enabled");
        Assert.Contains(PrivacyModule.OrgPolicyBadge, item.Badges);
        Assert.False(item.DefaultSelected);

        var plan = await new PrivacyModule().PreviewAsync(scan, new Selection([item.TargetId], new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), CancellationToken.None);
        Assert.Empty(plan.Changes);
        Assert.Equal("F10.OrgPolicy", plan.Excluded.Single().ReasonCode);
    }

    [Fact]
    public async Task Scan_ExpectedBuild_DependsOnMap()
    {
        // Win11 24H2(26100+)는 Start_IrisRecommendations, Win10(19045)는 ContentDeliveryManager 값을 쓴다.
        var (scan, _) = await ScanAsync();
        Assert.Contains(scan.Items, i => i.TargetId == "privacy.startRecommendations:Start_IrisRecommendations");
        Assert.DoesNotContain(scan.Items, i => i.TargetId == "privacy.startRecommendations:SubscribedContent-338388Enabled");
    }

    [Fact]
    public async Task UnmappedBuild_HidesSettingAndReportsIssue()
    {
        var env = new ModuleTestEnvironment();
        var map = RegistryMapLoader.BuiltinMap with
        {
            Settings = [.. RegistryMapLoader.BuiltinMap.Settings.Where(s => s.Id == "privacy.startRecommendations")
                .Select(s => s with { Entries = [.. s.Entries.Where(e => e.MaxBuild is null)] })],
        };
        // 현재 빌드(26200)는 minBuild 26100 항목에 맞으므로, 그 항목만 minBuild를 올려 맞는 항목이 없게 만든다.
        map = map with { Settings = [.. map.Settings.Select(s => s with { Entries = [.. s.Entries.Select(e => e with { MinBuild = 30000 })] })] };
        var scan = await new PrivacyModule(map).ScanAsync(env.CreateScanContext(), CancellationToken.None);
        Assert.Empty(scan.Items);
        Assert.Equal(PrivacyModule.UnmappedBuildIssue, scan.Issues.Single().Code);
        Assert.Equal(ScanStatus.Partial, scan.Status);
    }

    [Fact]
    public async Task Verify_Mismatch_WhenValueDoesNotStick()
    {
        var env = new ModuleTestEnvironment();
        PrivacySeeds.Seed(env);
        var module = new PrivacyModule();
        var scan = await module.ScanAsync(env.CreateScanContext(), CancellationToken.None);
        var plan = await module.PreviewAsync(scan, new Selection(["privacy.advertisingId:Enabled"], new Dictionary<string, string>(), SelectionSource.Manual),
            env.CreatePreviewContext(), CancellationToken.None);
        var change = plan.Changes.Single();
        var ctx = env.CreateMutationContext();
        var backup = await module.CaptureAsync(change, ctx, CancellationToken.None);
        // 적용하지 않고 검증하면 불일치다(다른 프로그램이 되돌린 상황과 같다).
        Assert.Equal(VerifyStatus.Mismatch, (await module.VerifyAsync(change, backup, ctx, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task Apply_RejectsTargetsOutsideMap_AndMachineHost()
    {
        var env = new ModuleTestEnvironment();
        PrivacySeeds.Seed(env);
        var module = new PrivacyModule();
        var stray = new PlannedChange("i-1", "F-10", PrivacyModule.SetOperation,
            new TargetRef { Type = TargetType.RegistryValue, Hive = "HKCU", View = "64", Key = @"Software\Unrelated", ValueName = "Other" },
            null, null, ChangeScope.User, RiskLevel.Low, RollbackKind.Full, PolicyDecision.Allowed, "f", new Dictionary<string, string>());
        var outcome = await module.ApplyAsync(stray, env.CreateMutationContext(), CancellationToken.None);
        Assert.False(outcome.Success);
        Assert.Equal(0, env.WriteCount);
    }
}

public class RegistryMapDefinitionTests
{
    private static readonly Version App = new(1, 0, 0);
    private static string Sample => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "registry-map.json"));

    private static byte[] Edit(Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(Sample)!.AsObject();
        edit(root);
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    private static DefinitionRejectedException Rejected(byte[] data) =>
        Assert.Throws<DefinitionRejectedException>(() => RegistryMapLoader.Parse(data, App));

    private static JsonObject FirstEntry(JsonObject root) => root["settings"]![0]!["entries"]![0]!.AsObject();

    [Fact]
    public void ShippedFile_PassesSchemaAndPolicy_AndMatchesBuiltin()
    {
        var map = RegistryMapLoader.Parse(Encoding.UTF8.GetBytes(Sample), App);
        Assert.Equal(RegistryMapLoader.BuiltinMap.Version, map.Version);
        Assert.NotEmpty(map.Settings);
    }

    [Fact]
    public void EveryEntry_HasSourceUrlAndVerificationDate()
    {
        foreach (var entry in RegistryMapLoader.BuiltinMap.Settings.SelectMany(s => s.Entries))
        {
            Assert.StartsWith("https://", entry.SourceUrl);
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", entry.VerifiedAt);
        }

        foreach (var policy in RegistryMapLoader.BuiltinMap.Settings.SelectMany(s => s.PolicyKeys ?? []))
        {
            Assert.StartsWith("https://", policy.SourceUrl);
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", policy.VerifiedAt);
        }
    }

    [Fact]
    public void MissingSource_IsRejected() =>
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(Edit(r => FirstEntry(r).Remove("sourceUrl"))).Reason);

    [Fact]
    public void MissingVerificationDate_IsRejected() =>
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(Edit(r => FirstEntry(r).Remove("verifiedAt"))).Reason);

    [Fact]
    public void NonHttpsSource_IsRejected() =>
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(Edit(r => FirstEntry(r)["sourceUrl"] = "http://example.com/x")).Reason);

    [Fact]
    public void HklmWriteEntry_IsRejected() =>
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(Edit(r => FirstEntry(r)["hive"] = "HKLM")).Reason);

    [Fact]
    public void UnknownProperty_IsRejected() =>
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(Edit(r => r["extra"] = 1)).Reason);

    [Fact]
    public void BrokenJson_IsRejected() =>
        Assert.Equal(DefinitionRejection.SchemaViolation, Rejected(Encoding.UTF8.GetBytes("{ not json")).Reason);

    [Fact]
    public void UnsupportedSchemaVersion_IsRejected() =>
        Assert.Equal(DefinitionRejection.UnsupportedSchemaVersion, Rejected(Edit(r => r["schemaVersion"] = 2)).Reason);

    [Fact]
    public void AppTooOld_IsRejected() =>
        Assert.Equal(DefinitionRejection.AppTooOld, Rejected(Edit(r => r["minAppVersion"] = "9.0.0")).Reason);

    [Theory]
    [InlineData(@"Software\Policies\Microsoft\Windows\System")]          // L2 허용 접두어 밖
    [InlineData(@"Software\Microsoft\Windows Defender\Features")]       // L2 밖(및 Defender)
    [InlineData(@"Software\Microsoft\Windows\CurrentVersion\RunOnce")]  // L1 거부
    [InlineData(@"Software\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update")] // L1 거부
    public void KeyOutsideL2OrDeniedByL1_IsRejectedByPolicy(string key) =>
        Assert.Equal(DefinitionRejection.PolicyViolation, Rejected(Edit(r => FirstEntry(r)["key"] = key)).Reason);

    [Fact]
    public void DuplicateSettingId_IsRejectedByPolicy() =>
        Assert.Equal(DefinitionRejection.PolicyViolation, Rejected(Edit(r =>
        {
            var settings = r["settings"]!.AsArray();
            settings.Add(JsonNode.Parse(settings[0]!.ToJsonString()));
        })).Reason);

    [Fact]
    public void Catalog_KeepsPreviousMap_WhenNewOneViolatesPolicy()
    {
        var bad = RegistryMapLoader.BuiltinMap with
        {
            Settings = [RegistryMapLoader.BuiltinMap.Settings[0] with
            {
                Entries = [RegistryMapLoader.BuiltinMap.Settings[0].Entries[0] with { Key = @"Software\Policies\Microsoft\Windows\System" }],
            }],
        };
        var before = PrivacyMapCatalog.Current;
        Assert.NotEmpty(PrivacyMapCatalog.Use(bad));
        Assert.Same(before, PrivacyMapCatalog.Current);
    }
}
