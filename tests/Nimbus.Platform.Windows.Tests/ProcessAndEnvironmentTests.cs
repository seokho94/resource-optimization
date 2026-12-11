using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Nimbus.Core.Platform;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Platform.Windows.Trust;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

public class ProcessAndEnvironmentTests
{
    [Fact]
    public void CurrentProcess_SessionAndElevation_AreReported()
    {
        ProcessInfo info = new WindowsProcessInspector().QueryCurrent();

        using Process self = Process.GetCurrentProcess();
        Assert.Equal(self.SessionId, info.SessionId);

        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        bool elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        Assert.Equal(elevated, info.IsElevated);

        Assert.Equal(Environment.ProcessId, info.ProcessId);
        Assert.Equal(Environment.ProcessPath, info.ImagePath, ignoreCase: true);
        Assert.NotNull(info.CreationTimeUtc);
        Assert.True(Math.Abs((info.CreationTimeUtc!.Value - self.StartTime.ToUniversalTime()).TotalSeconds) < 2);
    }

    [Fact]
    public void UnknownProcess_ReturnsNull() => Assert.Null(new WindowsProcessInspector().Query(int.MaxValue));

    [Fact]
    public void OsInfo_ReportsBuildAndEdition()
    {
        OsInfo os = new WindowsEnvironmentInfo(new WindowsRegistry()).GetOsInfo();

        Assert.Equal(Environment.OSVersion.Version.Build, os.BuildNumber);
        Assert.True(os.BuildNumber >= 19041);
        Assert.False(string.IsNullOrEmpty(os.EditionId));
        Assert.True(os.ProductType != 0);
    }

    [Fact]
    public void AdminOnlySecurity_GrantsOnlySystemAndAdministrators()
    {
        DirectorySecurity security = AdminOnlyDirectory.CreateSecurity();

        Assert.True(security.AreAccessRulesProtected);
        string[] sids = security.GetAccessRules(true, false, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(r => ((SecurityIdentifier)r.IdentityReference).Value)
            .Order()
            .ToArray();
        Assert.Equal(["S-1-5-18", "S-1-5-32-544"], sids);
    }
}
