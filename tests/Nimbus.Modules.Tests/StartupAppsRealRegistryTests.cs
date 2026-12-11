using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Modules.Startup;
using Nimbus.Platform.Windows.Hosting;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Xunit;

namespace Nimbus.Modules.Tests;

/// <summary>
/// 실제 HKCU 레지스트리 통합 테스트. 테스트가 직접 만든 더미 Run 값(<c>NimbusTest.&lt;guid&gt;</c>)만 쓰고 끝나면 지운다.
/// 사용자의 다른 시작 프로그램은 읽기만 하며 변경하지 않는다.
/// </summary>
public sealed class StartupAppsRealRegistryTests : IDisposable
{
    private readonly WindowsRegistry _registry = new();
    private readonly string _name = "NimbusTest." + Guid.NewGuid().ToString("N");
    private readonly string _historyRoot = Path.Combine(Path.GetTempPath(), "NimbusTest-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _registry.DeleteValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, StartupSeeds.RunUserKey, _name);
        _registry.DeleteValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, StartupSeeds.ApprovedRunKey, _name);
        if (Directory.Exists(_historyRoot))
            Directory.Delete(_historyRoot, recursive: true);
    }

    private byte[]? ReadApproved() =>
        _registry.GetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, StartupSeeds.ApprovedRunKey, _name) is { Exists: true } v ? v.Bytes : null;

    private void SeedRun() => _registry.SetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, StartupSeeds.RunUserKey, _name,
        RegistryValueType.String, StartupSeeds.Command(@"C:\Nimbus.DoesNotExist\dummy.exe"));

    private MutationContext Context(string sessionId) => ModuleHostContexts.CreateMutation(HostKind.Ui, ChangeScope.User, sessionId, _registry);

    private async Task<IReadOnlyList<PlannedChange>> PlanDummyAsync(StartupAppsModule module, string sessionId)
    {
        var scan = await module.ScanAsync(Context(sessionId), CancellationToken.None);
        var selection = new Selection([$"RunUser:{_name}"], new Dictionary<string, string>(), SelectionSource.Manual);
        var plan = await module.PreviewAsync(scan, selection, ModuleHostContexts.CreatePreview(), CancellationToken.None);
        Assert.Single(plan.Changes);
        return plan.Changes;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dummy_run_item_apply_then_rollback_restores_original_bytes(bool approvedValueExistsBefore)
    {
        SeedRun();
        if (approvedValueExistsBefore)
            _registry.SetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, StartupSeeds.ApprovedRunKey, _name,
                RegistryValueType.Binary, StartupSeeds.EnabledVariant);
        byte[]? original = ReadApproved();
        Assert.Equal(approvedValueExistsBefore, original is not null);

        var module = new StartupAppsModule();
        var sessions = new ModuleSessionService(new HistoryStore(_historyRoot), SessionScope.User, Context);
        var changes = await PlanDummyAsync(module, "s-real");

        var (session, result) = await sessions.ApplyAsync(module, changes, null, "s-real", SessionTrigger.Manual, CancellationToken.None);

        Assert.Equal(ItemState.Verified, Assert.Single(result.Items).State);
        byte[] disabled = ReadApproved()!;
        Assert.Equal(12, disabled.Length);
        Assert.Equal(1, disabled[0] & 1);
        Assert.Equal(ItemState.Verified, Assert.Single(session.Items).State);

        SessionRollbackResult rb = await sessions.RollbackAsync(module, "s-real", null, CancellationToken.None);

        Assert.True(rb.AllRolledBack);
        Assert.Equal(original, ReadApproved());
        // 이 테스트가 만든 Run 값은 변경하지 않았다.
        Assert.True(_registry.GetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, StartupSeeds.RunUserKey, _name).Exists);
    }

    [Fact]
    public async Task Real_scan_enumerates_the_dummy_run_value()
    {
        SeedRun();
        var scan = await new StartupAppsModule().ScanAsync(Context("s-scan"), CancellationToken.None);

        var item = Assert.Single(scan.Items, i => i.TargetId == $"RunUser:{_name}");
        Assert.Equal(ChangeScope.User, item.Scope);
        Assert.False(item.Current!.Exists);
    }
}
