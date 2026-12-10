namespace Nimbus.Core.Platform;

public enum SignatureStatus
{
    /// <summary>서명 없음.</summary>
    Unsigned,

    /// <summary>서명이 있고 WinVerifyTrust가 성공(0)을 반환했다.</summary>
    Signed,

    /// <summary>서명은 있으나 검증 실패(변조·만료·신뢰 체인 불가 등). <see cref="SignatureInfo.ErrorCode"/> 참고.</summary>
    Invalid,
}

/// <summary>다른 파일의 서명 조회 결과. 게시자 표시용이며 신뢰 판단에 쓰지 않는다(ADR-001 2장 4항).</summary>
public sealed record SignatureInfo(
    SignatureStatus Status,
    string? Subject,
    string? PublisherName,
    string? Thumbprint,
    bool IsCatalogSigned,
    int ErrorCode);

/// <summary>파일 서명 조회. 구현은 WinVerifyTrust.</summary>
public interface ISignatureInspector
{
    SignatureInfo GetSigner(string fullPath);
}
