using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Generated;
using Nimbus.Engine.Registry;

namespace Nimbus.Engine.Generators.Tests;

public class RegistryTests
{
    private static IReadOnlyList<ModuleRegistration> Catalog => Nimbus_Engine_Generators_TestsModuleCatalog.Registrations;

    [Fact]
    public void Generated_catalog_lists_every_module_with_descriptor_from_attribute()
    {
        Assert.Equal(["F-90", "F-91"], Catalog.Select(r => r.Descriptor.Id));
        var cleanup = Catalog.Single(r => r.Descriptor.Id == "F-91").Descriptor;
        Assert.Equal(ScopeSupport.User, cleanup.Scopes);
        Assert.Equal(TimeSpan.FromSeconds(30), cleanup.ScanTimeout);
        Assert.True(cleanup.Schedulable);
        Assert.Null(cleanup.Validate());
    }

    [Fact]
    public void Attribute_defaults_match_generator_defaults()
    {
        // 기본값(Scopes=Both, 60초)이 특성과 생성기에서 같은지 확인한다.
        var d = Catalog.Single(r => r.Descriptor.Id == "F-90").Descriptor;
        Assert.Equal(ScopeSupport.Both, d.Scopes);
        Assert.Equal(TimeSpan.FromSeconds(60), d.ScanTimeout);
        var attr = new ModuleAttribute("x", "x", ModuleCategory.Cleanup, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 1);
        Assert.Equal(HostKind.Ui | HostKind.Elevated, attr.AllowedHosts);
        Assert.Equal(ScopeSupport.Both, attr.Scopes);
        Assert.Equal(60, attr.ScanTimeoutSeconds);
    }

    [Fact]
    public void Factory_creates_module_matching_descriptor()
    {
        foreach (var r in Catalog)
        {
            Assert.Equal(r.Descriptor, r.Create().Descriptor);
        }
    }

    [Fact]
    public void Scheduled_host_excludes_settings_changing_modules()
    {
        var scheduled = ModuleRegistry.Create(HostKind.Scheduled, Catalog);
        Assert.Equal(["F-91"], scheduled.Modules.Select(m => m.Descriptor.Id));
        Assert.Null(scheduled.Find("F-90"));
    }

    [Fact]
    public void Ui_and_elevated_hosts_filter_by_allowed_hosts_and_order_by_execution_order()
    {
        var ui = ModuleRegistry.Create(HostKind.Ui, Catalog);
        Assert.Equal(["F-91", "F-90"], ui.Modules.Select(m => m.Descriptor.Id));

        var elevated = ModuleRegistry.Create(HostKind.Elevated, Catalog);
        Assert.Equal(["F-90"], elevated.Modules.Select(m => m.Descriptor.Id));
    }

    [Fact]
    public void Duplicate_id_across_catalogs_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => ModuleRegistry.Create(HostKind.Ui, Catalog, Catalog));
    }

    [Fact]
    public void Host_must_be_a_single_flag()
    {
        Assert.Throws<ArgumentException>(() => ModuleRegistry.Create(HostKind.Ui | HostKind.Elevated, Catalog));
    }
}
