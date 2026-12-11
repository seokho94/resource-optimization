namespace Nimbus.Core.Platform;

/// <summary>
/// 시스템 범위 이력 폴더 준비를 Platform 계층에 위임하는 계약(architecture.md 5.1).
/// 구현은 폴더를 관리자 전용 쓰기 ACL로 만들고, 이미 있으면 소유자가 SYSTEM·Administrators인지 확인한다.
/// 확인에 실패하면 <see cref="UnauthorizedAccessException"/>을 던진다.
/// </summary>
public interface IHistoryDirectoryProvisioner
{
    void EnsureSecureDirectory(string path);
}
