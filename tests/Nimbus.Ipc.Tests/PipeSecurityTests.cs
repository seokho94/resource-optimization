using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Xunit;

namespace Nimbus.Ipc.Tests;

public class PipeSecurityTests
{
    [Fact]
    public void PipeName_StartsWithNimbus_AndIsRandomPerCall()
    {
        string a = PipeSecurityFactory.NewPipeName();
        string b = PipeSecurityFactory.NewPipeName();

        Assert.StartsWith("Nimbus.", a, StringComparison.Ordinal);
        Assert.StartsWith("Nimbus.elevated.", a, StringComparison.Ordinal);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void ServerPipeDacl_AllowsOnlyUserAndAdministrators()
    {
        using var harness = new Harness();

        AuthorizationRuleCollection rules = harness.Server.GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier));
        var allowed = rules.Cast<PipeAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow)
            .Select(r => (SecurityIdentifier)r.IdentityReference)
            .ToList();

        SecurityIdentifier[] forbidden =
        [
            new(WellKnownSidType.WorldSid, null),
            new(WellKnownSidType.AuthenticatedUserSid, null),
            new(WellKnownSidType.BuiltinUsersSid, null),
            new(WellKnownSidType.AnonymousSid, null),
            new(WellKnownSidType.InteractiveSid, null),
            new(WellKnownSidType.NetworkSid, null),
        ];
        foreach (SecurityIdentifier sid in forbidden)
            Assert.DoesNotContain(sid, allowed);

        Assert.Contains(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), allowed);
        Assert.Contains(PipeSecurityFactory.CurrentUser(), allowed);
    }

    [Fact]
    public void Dacl_IsProtected_SoNothingIsInherited()
    {
        PipeSecurity security = PipeSecurityFactory.Create(PipeSecurityFactory.CurrentUser());

        Assert.True(security.AreAccessRulesProtected);
    }

    [Fact]
    public void SecondServerWithSameName_IsRefused_FirstPipeInstance()
    {
        using var harness = new Harness();

        Assert.ThrowsAny<Exception>(() => new IpcServer(new IpcServerOptions
        {
            PipeName = harness.PipeName,
            ExpectedClient = Harness.GoodPeer(Nimbus.Core.Trust.TrustPurpose.UiClient),
            TokenHash = "x",
            Handler = Harness.EchoHandler,
            Verifier = new FakeVerifier(),
            Inspector = new FakeInspector(),
        }));
    }
}
