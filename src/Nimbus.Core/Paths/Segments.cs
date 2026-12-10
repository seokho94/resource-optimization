namespace Nimbus.Core.Paths;

/// <summary>경로·레지스트리 키의 세그먼트 배열 비교 도우미(대소문자 무시).</summary>
internal static class Segments
{
    public static bool StartsWith(IReadOnlyList<string> segments, IReadOnlyList<string> prefix)
    {
        if (prefix.Count > segments.Count)
        {
            return false;
        }

        for (var i = 0; i < prefix.Count; i++)
        {
            if (!string.Equals(segments[i], prefix[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>연속 부분열이 <paramref name="segments"/> 안 어디엔가 있으면 그 시작 위치를, 없으면 -1을 반환한다.</summary>
    public static int IndexOfSequence(IReadOnlyList<string> segments, IReadOnlyList<string> sequence)
    {
        for (var start = 0; start + sequence.Count <= segments.Count; start++)
        {
            var match = true;
            for (var i = 0; i < sequence.Count; i++)
            {
                if (!string.Equals(segments[start + i], sequence[i], StringComparison.OrdinalIgnoreCase))
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return start;
            }
        }

        return -1;
    }

    public static string[] Split(string value) => value.Split('\\', StringSplitOptions.RemoveEmptyEntries);
}
