using Xunit;

namespace Nimbus.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void Placeholder_CanBeCreated() => Assert.NotNull(new Nimbus.Core.Placeholder());
}
