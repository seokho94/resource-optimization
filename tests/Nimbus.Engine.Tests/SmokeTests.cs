using Xunit;

namespace Nimbus.Engine.Tests;

public class SmokeTests
{
    [Fact]
    public void Placeholder_CanBeCreated() => Assert.NotNull(new Nimbus.Engine.Placeholder());
}
