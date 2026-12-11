using Nimbus.Core;
using Nimbus.Core.Contracts;
using Nimbus.Engine.Registry;

namespace Nimbus.Elevated;

/// <summary><c>%ProgramData%\Nimbus\logs\</c>에 연결·종료 사유를 남긴다. 로그 실패는 작업자 동작에 영향을 주지 않는다.</summary>
public static class ElevatedLog
{
    public static void Write(string message)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), NimbusNames.ProductFolderName, "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, $"elevated-{DateTime.UtcNow:yyyyMMdd}.log"),
                $"{DateTime.UtcNow:O} [{Environment.ProcessId}] {message}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 기록할 수 없으면 건너뛴다.
        }
    }
}

/// <summary>M0: 항목 해석기(<see cref="IChangeResolver"/>)·변경 컨텍스트가 아직 없어 ApplyBatch를 실행하지 않고 거부한다.</summary>
public sealed class UnavailableBatchExecutor : IBatchExecutor
{
    public Task<IpcResponse> ApplyAsync(ApplyBatchPayload payload, ModuleRegistry registry, Func<IpcProgress, Task> reportProgress, CancellationToken ct) =>
        Task.FromResult(new IpcResponse
        {
            Seq = 0,
            Ok = false,
            ErrorCode = IpcErrorCode.OperationFailed,
            ErrorMessage = "ApplyBatch는 아직 지원하지 않습니다.",
        });
}
