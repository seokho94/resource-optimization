namespace Nimbus.Core.Trust;

/// <summary>경로와 상위 폴더가 관리자 전용 쓰기인지 검사(ADR-001 W-2). 테스트에서 교체할 수 있게 분리했다.</summary>
public interface IAdminOnlyAclChecker
{
    /// <summary><paramref name="fullPath"/>부터 <paramref name="stopAtDirectory"/>(포함)까지 모두 관리자 전용이면 true.</summary>
    bool IsAdminOnlyChain(string fullPath, string stopAtDirectory);
}
