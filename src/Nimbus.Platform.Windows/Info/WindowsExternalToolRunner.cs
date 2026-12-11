using System.Diagnostics;
using System.Text;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Platform.Windows.Info;

/// <summary>
/// 고정 외부 명령 실행기. 실행 파일은 System32의 절대 경로, 인수는 열거형마다 고정이라 호출자가 명령줄을 바꿀 수 없다.
/// 제한 시간이 지나면 기다리기만 멈춘다. DISM 정리는 강제 종료하면 서비싱 상태가 위험해 그대로 두고, 나머지 도구는 끝낸다.
/// </summary>
public sealed class WindowsExternalToolRunner : IExternalToolRunner
{
    private const int MaxOutputChars = 64 * 1024;

    public async Task<ToolRunResult> RunAsync(ExternalTool tool, TimeSpan timeout, CancellationToken ct)
    {
        var (fileName, arguments, killOnTimeout) = Describe(tool);
        var info = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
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
            throw new InvalidOperationException("외부 도구를 시작하지 못했습니다.");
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
            if (killOnTimeout)
            {
                process.Kill(entireProcessTree: true);
            }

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

    internal static (string FileName, string[] Arguments, bool KillOnTimeout) Describe(ExternalTool tool)
    {
        var system32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        return tool switch
        {
            ExternalTool.DeliveryOptimizationClear => (
                Path.Combine(system32, "WindowsPowerShell", "v1.0", "powershell.exe"),
                ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Restricted", "-Command", "Delete-DeliveryOptimizationCache -Force"],
                true),
            ExternalTool.DismAnalyzeComponentStore => (
                Path.Combine(system32, "Dism.exe"), ["/English", "/Online", "/Cleanup-Image", "/AnalyzeComponentStore"], true),
            ExternalTool.DismStartComponentCleanup => (
                Path.Combine(system32, "Dism.exe"), ["/English", "/Online", "/Cleanup-Image", "/StartComponentCleanup"], false),
            _ => throw new ArgumentOutOfRangeException(nameof(tool)),
        };
    }
}
