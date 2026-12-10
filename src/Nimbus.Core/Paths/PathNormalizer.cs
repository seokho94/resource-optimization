namespace Nimbus.Core.Paths;

public enum PathRejection
{
    None,
    Empty,
    InvalidCharacter,
    Wildcard,
    Unc,
    Device,
    NotRooted,
    EscapesRoot,
    ShortName,
    AlternateStream,
    TrailingDotOrSpace,
}

/// <summary>정규화 결과. 성공하면 <see cref="Path"/>가 채워진다.</summary>
public readonly record struct PathNormalizationResult(string? Path, PathRejection Rejection)
{
    public bool IsValid => Rejection == PathRejection.None;
}

/// <summary>
/// 파일 시스템 경로를 <c>X:\a\b</c> 형태로 정규화하는 순수 함수. OS 호출을 하지 않는다.
/// 결과 경로는 드라이브 문자만 대문자이고 나머지는 입력의 대소문자를 유지한다. 비교는 항상 <see cref="PathComparer"/>(대소문자 무시)로 한다.
/// 8.3 짧은 이름은 확장할 수 없으므로 거부한다(호출자가 긴 이름으로 바꿔 넘겨야 한다).
/// </summary>
public static class PathNormalizer
{
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static PathNormalizationResult Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return Reject(PathRejection.Empty);
        }

        foreach (var c in path)
        {
            if (c < 0x20)
            {
                return Reject(PathRejection.InvalidCharacter);
            }
        }

        var s = path.Replace('/', '\\');

        if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return Reject(PathRejection.Unc);
        }

        if (s.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            var rest = s[4..];
            if (!HasDriveRoot(rest))
            {
                return Reject(PathRejection.Device);
            }

            s = rest;
        }
        else if (s.StartsWith(@"\\.\", StringComparison.Ordinal) || s.StartsWith(@"\??\", StringComparison.Ordinal))
        {
            return Reject(PathRejection.Device);
        }
        else if (s.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return Reject(PathRejection.Unc);
        }

        if (!HasDriveRoot(s))
        {
            return Reject(PathRejection.NotRooted);
        }

        var resolved = new List<string>();
        foreach (var segment in s[3..].Split('\\'))
        {
            if (segment.Length == 0 || segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (resolved.Count == 0)
                {
                    return Reject(PathRejection.EscapesRoot);
                }

                resolved.RemoveAt(resolved.Count - 1);
                continue;
            }

            var rejection = ValidateSegment(segment);
            if (rejection != PathRejection.None)
            {
                return Reject(rejection);
            }

            resolved.Add(segment);
        }

        var drive = char.ToUpperInvariant(s[0]);
        var normalized = resolved.Count == 0
            ? $@"{drive}:\"
            : $@"{drive}:\{string.Join('\\', resolved)}";
        return new PathNormalizationResult(normalized, PathRejection.None);
    }

    /// <summary>정규화된 경로의 드라이브 이후 세그먼트. 드라이브 루트면 빈 배열.</summary>
    public static string[] GetSegments(string normalizedPath) => Segments.Split(normalizedPath[3..]);

    private static bool HasDriveRoot(string s) =>
        s.Length >= 3 && char.IsAsciiLetter(s[0]) && s[1] == ':' && s[2] == '\\';

    private static PathRejection ValidateSegment(string segment)
    {
        if (segment.Contains(':'))
        {
            return PathRejection.AlternateStream;
        }

        if (segment.AsSpan().IndexOfAny('*', '?') >= 0)
        {
            return PathRejection.Wildcard;
        }

        if (segment.AsSpan().IndexOfAny('<', '>', '"', '|') >= 0)
        {
            return PathRejection.InvalidCharacter;
        }

        if (segment[^1] is '.' or ' ')
        {
            return PathRejection.TrailingDotOrSpace;
        }

        var dot = segment.IndexOf('.');
        var stem = dot < 0 ? segment : segment[..dot];
        if (ReservedDeviceNames.Contains(stem.TrimEnd(' ')))
        {
            return PathRejection.Device;
        }

        if (IsShortName(segment))
        {
            return PathRejection.ShortName;
        }

        return PathRejection.None;
    }

    /// <summary>8.3 짧은 이름 표시(<c>~</c> 뒤에 숫자)가 있으면 참.</summary>
    private static bool IsShortName(string segment)
    {
        var tilde = segment.IndexOf('~');
        while (tilde >= 0)
        {
            if (tilde + 1 < segment.Length && char.IsAsciiDigit(segment[tilde + 1]))
            {
                return true;
            }

            tilde = segment.IndexOf('~', tilde + 1);
        }

        return false;
    }

    private static PathNormalizationResult Reject(PathRejection rejection) => new(null, rejection);
}

/// <summary>정규화된 경로의 비교·포함 판정. Windows 경로 규칙에 따라 대소문자를 구분하지 않는다.</summary>
public static class PathComparer
{
    public static bool AreEqual(string normalizedA, string normalizedB) =>
        string.Equals(normalizedA.TrimEnd('\\'), normalizedB.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <paramref name="child"/>가 <paramref name="parent"/> 아래에 있는지 세그먼트 단위로 판정한다
    /// (<c>C:\Temp2</c>는 <c>C:\Temp</c> 아래가 아니다). 둘 다 정규화된 경로여야 한다.
    /// </summary>
    public static bool IsUnder(string parent, string child, bool includeSelf)
    {
        if (char.ToUpperInvariant(parent[0]) != char.ToUpperInvariant(child[0]))
        {
            return false;
        }

        var p = PathNormalizer.GetSegments(parent);
        var c = PathNormalizer.GetSegments(child);
        if (!Segments.StartsWith(c, p))
        {
            return false;
        }

        return includeSelf || c.Length > p.Length;
    }
}
