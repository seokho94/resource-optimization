using System.Diagnostics;
using System.Text;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Platform.Windows.Info;

/// <summary>
/// defrag.exe 실행기. 실행 파일은 System32의 절대 경로이고 인수는 <see cref="DefragCommand.Arguments"/>(<c>&lt;볼륨&gt; /O /U</c>)뿐이다.
/// 제한 시간이 지나도 프로세스는 끝내지 않는다(최적화 도중 중단은 위험하고 OS가 계속 처리한다). 기다리기만 멈춘다.
/// </summary>
public sealed class WindowsDefragRunner : IDefragRunner
{
    private const int MaxOutputChars = 64 * 1024;

    public async Task<ToolRunResult> RunAsync(DefragCommand command, TimeSpan timeout, CancellationToken ct)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "defrag.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in command.Arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = info };
        var output = new StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            lock (output)
            {
                if (e.Data is not null && output.Length < MaxOutputChars)
                {
                    output.AppendLine(e.Data);
                }
            }
        };
        if (!process.Start())
        {
            throw new InvalidOperationException("defrag를 시작하지 못했습니다.");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ToolRunResult(null, true, Snapshot(output));
        }

        return new ToolRunResult(process.ExitCode, false, Snapshot(output));
    }

    private static string Snapshot(StringBuilder output)
    {
        lock (output)
        {
            return output.ToString();
        }
    }
}
