using Nimbus.Core.Licensing;
using Xunit;

namespace Nimbus.Core.Tests;

public class LocalLicenseProviderTests
{
    [Fact]
    public async Task Always_returns_local_pro_without_expiry()
    {
        var status = await new LocalLicenseProvider().GetStatusAsync(TestContext.Current.CancellationToken);
        Assert.Equal(LicenseEdition.Pro, status.Edition);
        Assert.Equal(LicenseSource.Local, status.Source);
        Assert.Null(status.ExpiresAt);
    }

    [Theory]
    [InlineData("F-12")]
    [InlineData("anything")]
    public async Task Allows_every_feature(string key) =>
        Assert.True(await new LocalLicenseProvider().IsFeatureAllowedAsync(key, TestContext.Current.CancellationToken));
}
