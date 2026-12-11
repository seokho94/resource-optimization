using System.Security.Cryptography;

namespace Nimbus.Definitions;

/// <summary>
/// 정의 파일 서명 공개 키 목록(keyId별, 복수). 공개 키만 코드에 둔다 — 개인 키는 keys/에 두고 gitignore한다.
/// 서명 파일(.sig)은 두 줄이다: 첫 줄 keyId, 둘째 줄 서명(Base64, ECDSA P-256 SHA-256, IEEE P1363 r||s 64바이트).
/// </summary>
public sealed class DefinitionKeyRing
{
    private readonly Dictionary<string, byte[]> _keys;

    /// <param name="publicKeys">keyId → SubjectPublicKeyInfo(DER) 바이트</param>
    public DefinitionKeyRing(IReadOnlyDictionary<string, byte[]> publicKeys) =>
        _keys = new Dictionary<string, byte[]>(publicKeys, StringComparer.Ordinal);

    /// <summary>
    /// 앱에 내장하는 운영 키. build/new-definition-key.ps1가 출력하는 keyId·공개 키(Base64)를 여기에 추가한다.
    /// 비어 있는 동안에는 어떤 정의 파일도 서명 검증을 통과하지 못하므로 내장 기본값이 쓰인다.
    /// </summary>
    public static DefinitionKeyRing Production { get; } = FromBase64(new Dictionary<string, string>());

    public static DefinitionKeyRing FromBase64(IReadOnlyDictionary<string, string> publicKeys) =>
        new(publicKeys.ToDictionary(p => p.Key, p => Convert.FromBase64String(p.Value), StringComparer.Ordinal));

    /// <summary>서명 파일 내용을 해석해 데이터를 검증한다. 형식 오류·모르는 keyId·서명 불일치는 <see cref="DefinitionRejectedException"/>.</summary>
    public void Verify(ReadOnlySpan<byte> data, string signatureFileText)
    {
        var lines = signatureFileText.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != 2)
        {
            throw new DefinitionRejectedException(DefinitionRejection.SignatureInvalid, "서명 파일 형식이 올바르지 않습니다.");
        }

        if (!_keys.TryGetValue(lines[0], out var publicKey))
        {
            throw new DefinitionRejectedException(DefinitionRejection.UnknownKey, $"알 수 없는 keyId: {lines[0]}");
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(lines[1]);
        }
        catch (FormatException)
        {
            throw new DefinitionRejectedException(DefinitionRejection.SignatureInvalid, "서명이 Base64가 아닙니다.");
        }

        using var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(publicKey, out _);
        if (!ecdsa.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
        {
            throw new DefinitionRejectedException(DefinitionRejection.SignatureInvalid, "서명 검증에 실패했습니다.");
        }
    }
}
