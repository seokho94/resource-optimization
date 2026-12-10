using Xunit;

namespace Nimbus.Ipc.Tests;

public class SmokeTests
{
    [Fact]
    public void Placeholder_CanBeCreated() => Assert.NotNull(new Nimbus.Ipc.Placeholder());
}
