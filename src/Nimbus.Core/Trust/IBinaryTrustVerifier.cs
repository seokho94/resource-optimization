using Microsoft.Win32.SafeHandles;

namespace Nimbus.Core.Trust;

/// <summary>신뢰 확인 목적. 목적마다 기대 파일이 다르다.</summary>
public enum TrustPurpose
{
    ElevatedWorker,
    ScheduledCleaner,
    UiClient,
    UpdateInstaller,
}

public enum TrustFailure
{
    None,
    FileNotFound,
    PathNotAllowed,
    AclNotAdminOnly,
    ManifestInvalid,
    NotInAllowlist,
    HashMismatch,
    PurposeMismatch,
    ProcessUnavailable,
}

/// <param name="PinnedHandle">검증한 파일을 열어 둔 핸들(실행까지 유지). 호출자가 Dispose한다. 실패하면 null.</param>
public readonly record struct TrustResult(
    bool IsTrusted,
    TrustFailure Failure,
    string? ImagePath,
    string? Sha256,
    SafeFileHandle? PinnedHandle);

/// <summary>
/// 바이너리 신뢰 판정. 코드 서명 없는 개인용 배포의 신뢰 모델을 따른다.
/// 설계: docs/design/decisions/adr-001-unsigned-trust-model.md 3.4절.
/// </summary>
public interface IBinaryTrustVerifier
{
    /// <summary>실행 전 확인(W-1~W-5).</summary>
    TrustResult VerifyFile(string fullPath, TrustPurpose purpose);

    /// <summary>실행 중 프로세스 확인(P-6·P-7, W-6).</summary>
    TrustResult VerifyProcess(int processId, TrustPurpose purpose);
}
