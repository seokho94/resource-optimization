using System.Text;
using System.Text.Json.Nodes;
using Nimbus.Definitions;
using Xunit;

namespace Nimbus.Definitions.Tests;

/// <summary>F-08 설명 DB: 스키마 검증, 정확·패턴·미일치 매칭.</summary>
public sealed class DescriptionsTests
{
    private static readonly Version App = new(1, 0, 0);

    private static byte[] Edited(Action<JsonObject> edit)
    {
        var root = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "descriptions.json")))!.AsObject();
        edit(root);
        return Encoding.UTF8.GetBytes(root.ToJsonString());
    }

    private static DescriptionMatcher Matcher() => new(DescriptionsLoader.BuiltinFile);

    [Fact]
    public void Builtin_file_has_sample_and_security_entries()
    {
        Assert.Equal(35, DescriptionsLoader.BuiltinFile.Entries.Count);
        Assert.Equal(30, DescriptionsLoader.BuiltinFile.Entries.Count(e => e.Id.StartsWith("security.", StringComparison.Ordinal)));
    }

    [Fact]
    public void Missing_required_field_is_rejected()
    {
        var ex = Assert.Throws<DefinitionRejectedException>(() =>
            DescriptionsLoader.Parse(Edited(r => r["entries"]![0]!.AsObject().Remove("recommendation")), App));
        Assert.Equal(DefinitionRejection.SchemaViolation, ex.Reason);
    }

    [Fact]
    public void Unknown_recommendation_is_rejected()
    {
        var ex = Assert.Throws<DefinitionRejectedException>(() =>
            DescriptionsLoader.Parse(Edited(r => r["entries"]![0]!["recommendation"] = "delete"), App));
        Assert.Equal(DefinitionRejection.SchemaViolation, ex.Reason);
    }

    [Fact]
    public void Match_without_executable_or_path_is_rejected()
    {
        var ex = Assert.Throws<DefinitionRejectedException>(() =>
            DescriptionsLoader.Parse(Edited(r => r["entries"]![0]!["match"] = new JsonObject { ["publishers"] = new JsonArray("Contoso") }), App));
        Assert.Equal(DefinitionRejection.PolicyViolation, ex.Reason);
    }

    [Fact]
    public void Duplicate_id_is_rejected()
    {
        var ex = Assert.Throws<DefinitionRejectedException>(() =>
            DescriptionsLoader.Parse(Edited(r => r["entries"]![1]!["id"] = "startup.onedrive"), App));
        Assert.Equal(DefinitionRejection.PolicyViolation, ex.Reason);
    }

    [Fact]
    public void Newer_min_app_version_is_rejected()
    {
        var ex = Assert.Throws<DefinitionRejectedException>(() =>
            DescriptionsLoader.Parse(Edited(r => r["minAppVersion"] = "9.0.0"), App));
        Assert.Equal(DefinitionRejection.AppTooOld, ex.Reason);
    }

    [Fact]
    public void Exact_match_by_executable_name_and_publisher()
    {
        var m = Matcher().Match(new DescriptionQuery(@"C:\Users\me\AppData\Local\Microsoft\OneDrive\onedrive.exe", "Microsoft Corporation"));
        Assert.NotNull(m);
        Assert.Equal("startup.onedrive", m.Entry.Id);
        Assert.Equal(DescriptionMatchKind.Exact, m.Kind);
    }

    [Fact]
    public void Publisher_mismatch_does_not_match()
    {
        Assert.Null(Matcher().Match(new DescriptionQuery(@"C:\x\OneDrive.exe", "Contoso")));
        Assert.Null(Matcher().Match(new DescriptionQuery(@"C:\x\OneDrive.exe", null)));
    }

    [Fact]
    public void Pattern_match_by_path()
    {
        var m = Matcher().Match(new DescriptionQuery(@"C:\Program Files (x86)\Microsoft\EdgeUpdate\MicrosoftEdgeUpdate.exe", null));
        Assert.NotNull(m);
        Assert.Equal("startup.edge-updater", m.Entry.Id);
        Assert.Equal(DescriptionMatchKind.Pattern, m.Kind);
    }

    [Fact]
    public void Unknown_or_missing_path_is_unmatched()
    {
        Assert.Null(Matcher().Match(new DescriptionQuery(@"C:\Tools\unknown.exe", "Contoso")));
        Assert.Null(Matcher().Match(new DescriptionQuery(null, null)));
    }
}
