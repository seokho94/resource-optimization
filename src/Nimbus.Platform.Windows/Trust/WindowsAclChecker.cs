using System.Security.AccessControl;
using System.Security.Principal;
using Nimbus.Core.Trust;

namespace Nimbus.Platform.Windows.Trust;

/// <summary>
/// 파일과 상위 폴더 체인의 ACL이 관리자 전용 쓰기인지 검사한다.
/// 설계: docs/design/decisions/adr-001-unsigned-trust-model.md 3.1절 W-2.
/// </summary>
public sealed class WindowsAclChecker : IAdminOnlyAclChecker
{
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier TrustedInstaller = new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

    private static readonly SecurityIdentifier[] TrustedOwners = [LocalSystem, Administrators, TrustedInstaller];

    /// <summary>쓰기 권한을 가지면 안 되는 보안 주체(일반 사용자 범위).</summary>
    private static readonly SecurityIdentifier[] UntrustedWriters =
    [
        new(WellKnownSidType.BuiltinUsersSid, null),
        new(WellKnownSidType.AuthenticatedUserSid, null),
        new(WellKnownSidType.WorldSid, null),
        new(WellKnownSidType.InteractiveSid, null),
    ];

    private const FileSystemRights DangerousRights =
        FileSystemRights.WriteData | FileSystemRights.AppendData |
        FileSystemRights.WriteExtendedAttributes | FileSystemRights.WriteAttributes |
        FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
        FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    // GENERIC_* 마스크가 그대로 남아 있는 ACE도 잡는다.
    private const int GenericWrite = 0x40000000;
    private const int GenericAll = 0x10000000;

    private readonly SecurityIdentifier? _currentUser = TryGetCurrentUser();

    public bool IsAdminOnlyChain(string fullPath, string stopAtDirectory)
    {
        string stop = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stopAtDirectory));
        string current = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));

        if (!IsSelfAdminOnly(current))
            return false;

        // 파일부터 stop 폴더(포함)까지 올라가며 모든 폴더를 검사한다.
        while (true)
        {
            string? parent = Path.GetDirectoryName(current);
            if (parent is null)
                return false; // stop 아래가 아니면 체인이 성립하지 않는다.
            current = Path.TrimEndingDirectorySeparator(parent);

            if (!IsSelfAdminOnly(current))
                return false;
            if (string.Equals(current, stop, StringComparison.OrdinalIgnoreCase))
                return true;
        }
    }

    private bool IsSelfAdminOnly(string path)
    {
        FileSystemSecurity security;
        bool isDirectory = Directory.Exists(path);
        try
        {
            security = isDirectory ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or InvalidOperationException)
        {
            return false; // 읽을 수 없으면 안전하다고 볼 수 없다.
        }

        if (security.GetOwner(typeof(SecurityIdentifier)) is not SecurityIdentifier owner || !IsTrustedOwner(owner))
            return false;

        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            if (rule.AccessControlType != AccessControlType.Allow)
                continue;
            // 폴더의 상속 전용 ACE는 폴더 자신에게 적용되지 않는다(자식 파일은 자기 ACL에 상속본을 가진다).
            if (isDirectory && (rule.PropagationFlags & PropagationFlags.InheritOnly) != 0)
                continue;
            if (!GrantsWrite(rule))
                continue;
            if (rule.IdentityReference is SecurityIdentifier sid && IsUntrustedWriter(sid))
                return false;
        }

        return true;
    }

    private static bool GrantsWrite(FileSystemAccessRule rule)
    {
        int raw = (int)rule.FileSystemRights;
        return (rule.FileSystemRights & DangerousRights) != 0 || (raw & (GenericWrite | GenericAll)) != 0;
    }

    private static bool IsTrustedOwner(SecurityIdentifier owner)
    {
        foreach (SecurityIdentifier trusted in TrustedOwners)
        {
            if (trusted.Equals(owner))
                return true;
        }
        return false;
    }

    private bool IsUntrustedWriter(SecurityIdentifier sid)
    {
        if (_currentUser is not null && _currentUser.Equals(sid))
            return true;
        foreach (SecurityIdentifier bad in UntrustedWriters)
        {
            if (bad.Equals(sid))
                return true;
        }
        return false;
    }

    private static SecurityIdentifier? TryGetCurrentUser()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return identity.User;
    }
}
