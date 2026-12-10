namespace Nimbus.Core.Paths;

public enum RegistryKeyRejection
{
    None,
    Empty,
    InvalidCharacter,
    UnsupportedHive,
    RelativeSegment,
}

public readonly record struct RegistryKeyNormalizationResult(string? Key, RegistryKeyRejection Rejection)
{
    public bool IsValid => Rejection == RegistryKeyRejection.None;
}

/// <summary>
/// 레지스트리 키 경로 정규화. 허용 하이브는 HKCU·HKLM뿐이다. 긴 하이브 이름은 줄이고,
/// <c>WOW6432Node</c>를 제거하며 <c>ControlSet001/002</c>를 <c>CurrentControlSet</c>으로 합쳐 L1 규칙을 우회할 수 없게 한다.
/// </summary>
public static class RegistryKeyNormalizer
{
    public static RegistryKeyNormalizationResult Normalize(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return Reject(RegistryKeyRejection.Empty);
        }

        foreach (var c in key)
        {
            if (c < 0x20)
            {
                return Reject(RegistryKeyRejection.InvalidCharacter);
            }
        }

        var parts = Segments.Split(key.Trim());
        if (parts.Length == 0)
        {
            return Reject(RegistryKeyRejection.Empty);
        }

        string hive;
        if (IsName(parts[0], "HKCU") || IsName(parts[0], "HKEY_CURRENT_USER"))
        {
            hive = "HKCU";
        }
        else if (IsName(parts[0], "HKLM") || IsName(parts[0], "HKEY_LOCAL_MACHINE"))
        {
            hive = "HKLM";
        }
        else
        {
            return Reject(RegistryKeyRejection.UnsupportedHive);
        }

        var result = new List<string> { hive };
        for (var i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part is "." or "..")
            {
                return Reject(RegistryKeyRejection.RelativeSegment);
            }

            if (IsName(part, "WOW6432Node"))
            {
                continue;
            }

            if (IsName(part, "ControlSet001") || IsName(part, "ControlSet002"))
            {
                part = "CurrentControlSet";
            }

            result.Add(part);
        }

        return new RegistryKeyNormalizationResult(string.Join('\\', result), RegistryKeyRejection.None);
    }

    /// <summary>정규화된 키의 하이브 이후 세그먼트.</summary>
    public static string[] GetSubKeySegments(string normalizedKey) => Segments.Split(normalizedKey)[1..];

    /// <summary>정규화된 키의 하이브 이름(HKCU 또는 HKLM).</summary>
    public static string GetHive(string normalizedKey) => Segments.Split(normalizedKey)[0];

    private static bool IsName(string value, string name) => string.Equals(value, name, StringComparison.OrdinalIgnoreCase);

    private static RegistryKeyNormalizationResult Reject(RegistryKeyRejection rejection) => new(null, rejection);
}
