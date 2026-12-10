using Xunit;

namespace Nimbus.Storage.Tests;

public class SmokeTests
{
    [Fact]
    public void Placeholder_CanBeCreated() => Assert.NotNull(new Nimbus.Storage.Placeholder());
}
