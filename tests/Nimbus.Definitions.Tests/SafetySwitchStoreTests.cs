using Nimbus.Core.Trust;
using Nimbus.Definitions;
using Xunit;

namespace Nimbus.Definitions.Tests;

/// <summary>로컬 안전 스위치(safety.json): 끄는 방향만 받고, 손상·sequence 역행이면 이전 상태를 유지한다.</summary>
public sealed class SafetySwitchStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "nimbus-safety-" + Guid.NewGuid().ToString("N"));
    private string PathOf => Path.Combine(_dir, "safety.json");

    public SafetySwitchStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static string Json(long sequence, string modules = "", string rules = "") => $$"""
        {"schemaVersion":1,"sequence":{{sequence}},"issuedAt":"2026-12-10T00:00:00Z","expiresAt":"2026-12-17T00:00:00Z",
         "disabledModules":[{{modules}}],"revokedRules":[{{rules}}]}
        """;

    private const string F03 = """{"moduleId":"F-03","reason":"KB-1"}""";
    private const string TempRule = """{"definition":"cleanup-rules","ruleId":"temp.user","reason":"INC-1"}""";

    private sealed class Acl(bool adminOnly) : IAdminOnlyAclChecker
    {
        public bool IsAdminOnlyChain(string fullPath, string stopAtDirectory) => adminOnly;
    }

    [Fact]
    public void Missing_file_turns_nothing_off_and_is_readable()
    {
        var store = new SafetySwitchStore(PathOf);
        Assert.True(store.IsReadable);
        Assert.False(store.IsModuleDisabled("F-03"));
        Assert.False(store.IsRuleRevoked("temp.user"));
    }

    [Fact]
    public void Reads_disabled_modules_and_revoked_rules()
    {
        File.WriteAllText(PathOf, Json(1, F03, TempRule));
        var store = new SafetySwitchStore(PathOf);
        Assert.True(store.IsReadable);
        Assert.True(store.IsModuleDisabled("F-03"));
        Assert.False(store.IsModuleDisabled("F-02"));
        Assert.True(store.IsRuleRevoked("temp.user"));
    }

    [Fact]
    public void Corrupt_file_keeps_previous_state()
    {
        File.WriteAllText(PathOf, Json(1, F03));
        var store = new SafetySwitchStore(PathOf);
        File.WriteAllText(PathOf, "{ not json");
        store.Refresh();
        Assert.True(store.IsReadable);
        Assert.True(store.IsModuleDisabled("F-03"));
    }

    [Fact]
    public void Corrupt_file_without_previous_state_is_unreadable()
    {
        File.WriteAllText(PathOf, "garbage");
        Assert.False(new SafetySwitchStore(PathOf).IsReadable);
    }

    [Fact]
    public void Unknown_field_is_rejected()
    {
        File.WriteAllText(PathOf, Json(1, F03));
        var store = new SafetySwitchStore(PathOf);
        File.WriteAllText(PathOf, Json(2).Replace("\"revokedRules\"", "\"enableModules\":[\"F-09\"],\"revokedRules\""));
        store.Refresh();
        Assert.True(store.IsModuleDisabled("F-03")); // 거부되어 이전 상태 유지
        Assert.Equal(1, store.Sequence);
    }

    [Fact]
    public void Lower_sequence_keeps_previous_state_and_higher_sequence_releases()
    {
        File.WriteAllText(PathOf, Json(5, F03, TempRule));
        var store = new SafetySwitchStore(PathOf);

        File.WriteAllText(PathOf, Json(4)); // 역행: 풀어 주는 내용이어도 무시
        store.Refresh();
        Assert.True(store.IsModuleDisabled("F-03"));
        Assert.True(store.IsRuleRevoked("temp.user"));

        File.WriteAllText(PathOf, Json(6)); // 해제는 새 sequence로만
        store.Refresh();
        Assert.False(store.IsModuleDisabled("F-03"));
        Assert.False(store.IsRuleRevoked("temp.user"));
    }

    [Fact]
    public void Sequence_regression_is_remembered_across_processes_through_high_water()
    {
        var hw = new FileHighWaterStore(Path.Combine(_dir, "hw.json"));
        File.WriteAllText(PathOf, Json(5, F03));
        _ = new SafetySwitchStore(PathOf, hw);

        File.WriteAllText(PathOf, Json(3)); // 새 프로세스에서 낮은 sequence 파일을 만남
        var second = new SafetySwitchStore(PathOf, hw);
        Assert.False(second.IsReadable);
    }

    [Fact]
    public void Deleting_the_file_does_not_release_an_applied_switch()
    {
        File.WriteAllText(PathOf, Json(1, F03));
        var store = new SafetySwitchStore(PathOf);
        File.Delete(PathOf);
        store.Refresh();
        Assert.True(store.IsModuleDisabled("F-03"));
    }

    [Fact]
    public void Non_admin_writable_file_is_not_trusted()
    {
        File.WriteAllText(PathOf, Json(1, F03));
        var store = new SafetySwitchStore(PathOf, acl: new Acl(false));
        Assert.False(store.IsReadable);
        Assert.False(store.IsModuleDisabled("F-03"));

        Assert.True(new SafetySwitchStore(PathOf, acl: new Acl(true)).IsModuleDisabled("F-03"));
    }
}
