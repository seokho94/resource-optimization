using Xunit;

namespace Nimbus.Modules.Tests;

public class SmokeTests
{
    [Fact]
    public void Placeholder_CanBeCreated() => Assert.NotNull(new Nimbus.Modules.Startup.Placeholder());
}
