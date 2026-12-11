using Nimbus.Core.Platform;

namespace Nimbus.Platform.Windows.Trust;

/// <summary>시스템 범위 이력 폴더를 관리자 전용 ACL로 준비한다(<see cref="AdminOnlyDirectory"/>). 상승 프로세스에서만 호출한다.</summary>
public sealed class AdminOnlyHistoryProvisioner : IHistoryDirectoryProvisioner
{
    public void EnsureSecureDirectory(string path) => AdminOnlyDirectory.EnsureCreated(path);
}
