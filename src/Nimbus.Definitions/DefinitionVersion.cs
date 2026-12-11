using System.Globalization;

namespace Nimbus.Definitions;

/// <summary>정의 파일 버전(<c>2026.12.01</c> 또는 <c>2026.12.01.3</c>) 비교. 스키마가 형식을 보장한 뒤에만 쓴다.</summary>
public static class DefinitionVersion
{
    public static int Compare(string a, string b)
    {
        var left = Parse(a);
        var right = Parse(b);
        for (var i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var l = i < left.Length ? left[i] : 0;
            var r = i < right.Length ? right[i] : 0;
            if (l != r)
            {
                return l < r ? -1 : 1;
            }
        }

        return 0;
    }

    private static long[] Parse(string version)
    {
        var parts = version.Split('.');
        var numbers = new long[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!long.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                throw new FormatException($"버전 형식이 올바르지 않습니다: {version}");
            }
        }

        return numbers;
    }
}
