using System.Security.Cryptography;
using System.Text;

namespace Nimbus.Ipc;

/// <summary>일회용 세션 토큰(256비트). 명령줄에는 해시만 넘기고 원문은 파이프로만 보낸다.</summary>
public static class SessionToken
{
    public static string Generate() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string token) => Base64Url(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>토큰 원문이 해시와 일치하는지 고정 시간으로 비교한다.</summary>
    public static bool MatchesHash(string token, string expectedHash) => FixedEquals(Hash(token), expectedHash);

    public static bool FixedEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static string Base64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
