using System.Globalization;

namespace Nimbus.Core.Contracts;

/// <summary>
/// 상승 작업자 명령줄 인수(architecture.md 3.2.1). 토큰 원문은 넣지 않고 해시만 넘긴다(AD-5).
/// <c>--pipe &lt;이름&gt; --ui-pid &lt;PID&gt; --ui-start &lt;시작 FILETIME&gt; --ui-sid &lt;SID&gt; --token-hash &lt;base64url&gt;</c>
/// </summary>
public sealed record ElevatedLaunchArguments
{
    public required string PipeName { get; init; }
    public required int UiProcessId { get; init; }

    /// <summary>UI 프로세스 생성 시각(FILETIME). PID 재사용 공격 방지용.</summary>
    public required long UiStartFileTime { get; init; }
    public required string UiSid { get; init; }
    public required string TokenHash { get; init; }

    public DateTime UiStartUtc => DateTime.FromFileTimeUtc(UiStartFileTime);

    /// <summary>모든 값이 공백·따옴표를 포함하지 않는 토큰이므로 따옴표 없이 이어 붙인다.</summary>
    public string ToCommandLine()
    {
        Validate(PipeName, nameof(PipeName));
        Validate(UiSid, nameof(UiSid));
        Validate(TokenHash, nameof(TokenHash));
        return string.Create(CultureInfo.InvariantCulture,
            $"--pipe {PipeName} --ui-pid {UiProcessId} --ui-start {UiStartFileTime} --ui-sid {UiSid} --token-hash {TokenHash}");
    }

    /// <summary>알 수 없는 인수·중복·누락·형식 오류는 모두 거부한다.</summary>
    public static bool TryParse(IReadOnlyList<string> args, out ElevatedLaunchArguments? result)
    {
        result = null;
        if (args.Count != 10)
            return false;

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Count; i += 2)
        {
            if (!values.TryAdd(args[i], args[i + 1]))
                return false;
        }

        if (!values.TryGetValue("--pipe", out string? pipe) || !IsToken(pipe)
            || !values.TryGetValue("--ui-pid", out string? pidText) || !int.TryParse(pidText, NumberStyles.None, CultureInfo.InvariantCulture, out int pid) || pid <= 0
            || !values.TryGetValue("--ui-start", out string? startText) || !long.TryParse(startText, NumberStyles.None, CultureInfo.InvariantCulture, out long start) || start <= 0
            || !values.TryGetValue("--ui-sid", out string? sid) || !IsToken(sid) || !sid.StartsWith("S-1-", StringComparison.Ordinal)
            || !values.TryGetValue("--token-hash", out string? hash) || !IsToken(hash))
        {
            return false;
        }

        result = new ElevatedLaunchArguments { PipeName = pipe, UiProcessId = pid, UiStartFileTime = start, UiSid = sid, TokenHash = hash };
        return true;
    }

    private static bool IsToken(string value) =>
        value.Length is > 0 and <= 256 && value.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    private static void Validate(string value, string name)
    {
        if (!IsToken(value))
            throw new ArgumentException("허용되지 않는 문자가 있습니다.", name);
    }
}
