using System.Security.AccessControl;
using System.Security.Principal;

namespace Nimbus.Platform.Windows.Trust;

/// <summary>
/// 시스템 범위 history 폴더(%ProgramData%\Nimbus\history 등)용 관리자 전용 ACL.
/// SYSTEM·Administrators만 모든 권한을 가지며 상위 폴더의 ACL을 상속하지 않는다(일반 사용자의 변조 방지).
/// 설계: docs/design/decisions/adr-001-unsigned-trust-model.md 3.1절 W-2와 같은 기준.
/// </summary>
public static class AdminOnlyDirectory
{
    private const InheritanceFlags ContainerAndObject = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    /// <summary>관리자 전용 DACL을 만든다. 소유자는 Administrators로 지정한다.</summary>
    public static DirectorySecurity CreateSecurity()
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl, ContainerAndObject, PropagationFlags.None, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            FileSystemRights.FullControl, ContainerAndObject, PropagationFlags.None, AccessControlType.Allow));
        return security;
    }

    /// <summary>
    /// 폴더를 만들거나, 이미 있으면 ACL을 관리자 전용으로 되돌린다.
    /// 소유자 지정과 DACL 변경에는 상승된 관리자 권한이 필요하다(상승 작업자 또는 설치 프로그램에서 호출).
    /// </summary>
    public static DirectoryInfo EnsureCreated(string path)
    {
        DirectorySecurity security = CreateSecurity();
        var directory = new DirectoryInfo(path);
        if (!directory.Exists)
        {
            directory.Create(security);
            return directory;
        }

        directory.SetAccessControl(security);
        return directory;
    }
}
