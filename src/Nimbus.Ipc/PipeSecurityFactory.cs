using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nimbus.Ipc;

/// <summary>파이프 이름·DACL 생성. DACL은 지정한 사용자와 Administrators만 허용한다(Everyone·Authenticated Users 없음).</summary>
public static class PipeSecurityFactory
{
    public const string NamePrefix = "Nimbus.elevated.";

    /// <summary>실행마다 새 난수로 파이프 이름(경로 제외)을 만든다.</summary>
    public static string NewPipeName() => NamePrefix + Guid.NewGuid().ToString("N");

    public static PipeSecurity Create(SecurityIdentifier user)
    {
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        return security;
    }

    public static SecurityIdentifier CurrentUser()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return identity.User ?? throw new InvalidOperationException("현재 사용자 SID를 얻지 못했습니다.");
    }
}
