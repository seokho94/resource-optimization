namespace Nimbus.Modules.Cleanup;

/// <summary>파일 이름 패턴(<c>*</c>, <c>?</c>) 일치 검사. 대소문자를 구분하지 않는다.</summary>
internal static class FileGlob
{
    public static bool IsMatch(string pattern, string name) => Match(pattern, 0, name, 0);

    private static bool Match(string p, int pi, string s, int si)
    {
        while (pi < p.Length)
        {
            if (p[pi] == '*')
            {
                while (pi < p.Length && p[pi] == '*')
                {
                    pi++;
                }

                if (pi == p.Length)
                {
                    return true;
                }

                for (var k = si; k <= s.Length; k++)
                {
                    if (Match(p, pi, s, k))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (si >= s.Length || (p[pi] != '?' && char.ToUpperInvariant(p[pi]) != char.ToUpperInvariant(s[si])))
            {
                return false;
            }

            pi++;
            si++;
        }

        return si == s.Length;
    }
}
