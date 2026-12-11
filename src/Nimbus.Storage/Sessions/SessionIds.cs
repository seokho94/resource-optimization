using System.Security.Cryptography;

namespace Nimbus.Storage.Sessions;

/// <summary>ULID 형식 세션 ID(시각 48비트 + 난수 80비트, Crockford base32 26자). 시스템 범위 세션은 "-m"을 붙인다(architecture.md 5.3.1).</summary>
public static class SessionIds
{
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static string New(DateTimeOffset now, bool machine = false)
    {
        Span<byte> bytes = stackalloc byte[16];
        long ms = now.ToUnixTimeMilliseconds();
        for (int i = 5; i >= 0; i--)
        {
            bytes[i] = (byte)(ms & 0xFF);
            ms >>= 8;
        }
        RandomNumberGenerator.Fill(bytes[6..]);

        var chars = new char[26];
        System.Numerics.BigInteger value = new(bytes, isUnsigned: true, isBigEndian: true);
        for (int i = 25; i >= 0; i--)
        {
            chars[i] = Alphabet[(int)(value & 31)];
            value >>= 5;
        }
        return new string(chars) + (machine ? "-m" : "");
    }
}
