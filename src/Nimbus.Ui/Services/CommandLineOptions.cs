namespace Nimbus.Ui.Services;

/// <summary>
/// 설치 관리자가 부르는 명령줄 인자. 창 없이 일을 하고 종료 코드로 결과를 알린다.
/// <c>--revert-all</c>: 되돌릴 수 있는 모든 세션을 되돌린다(제거 시 '설정 되돌린 뒤 제거').
/// </summary>
public sealed record CommandLineOptions(bool RevertAll)
{
    public const string RevertAllArgument = "--revert-all";

    /// <summary>종료 코드: 모두 되돌렸거나 되돌릴 것이 없음.</summary>
    public const int ExitOk = 0;

    /// <summary>종료 코드: 일부를 되돌리지 못함. 설치 관리자는 이 값으로 제거를 막지 않는다.</summary>
    public const int ExitPartial = 2;

    public static CommandLineOptions Parse(IEnumerable<string> args) =>
        new(args.Any(a => string.Equals(a, RevertAllArgument, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>--revert-all 실행기. 창을 띄우지 않으므로 화면 없이 테스트할 수 있다.</summary>
public static class RevertAllRunner
{
    public static async Task<int> RunAsync(IHistoryService history, CancellationToken ct)
    {
        try
        {
            var result = await history.RevertAllAsync(ct).ConfigureAwait(false);
            return result.Succeeded ? CommandLineOptions.ExitOk : CommandLineOptions.ExitPartial;
        }
        catch (Exception)
        {
            return CommandLineOptions.ExitPartial;
        }
    }
}
