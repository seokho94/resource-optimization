using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Platform.Windows.Hosting;

// 아직 구현하지 않은 플랫폼 객체(M1에서 모듈과 함께 실제 구현으로 교체). 호출하면 조용히 넘어가지 않고 예외를 던진다.
// 모듈이 이 객체에 닿는 코드를 호스트에서 처음 실행하는 순간 바로 드러나도록 하기 위함이다.

internal static class Unsupported
{
    public static NotSupportedException Error(string what) => new($"{what}은(는) 아직 지원하지 않습니다.");
}

internal sealed class UnsupportedFileSystem : IFileSystemReader, IFileSystemWriter
{
    public IAsyncEnumerable<FileEntry> EnumerateAsync(string allowedRootId, CancellationToken ct) => throw Unsupported.Error("파일 열거");
    public long GetVolumeFreeSpace(string volume) => throw Unsupported.Error("볼륨 조회");
    public DeleteResult DeleteUnderRoot(string allowedRootId, FileEntry entry, DateTime expectedLastWriteUtc) => throw Unsupported.Error("파일 삭제");
}

internal sealed class UnsupportedServices : IServiceReader, IServiceController
{
    public ServiceConfig? QueryConfig(string serviceName) => throw Unsupported.Error("서비스 조회");
    public void ChangeStartType(string serviceName, string startType) => throw Unsupported.Error("서비스 변경");
    public void Start(string serviceName) => throw Unsupported.Error("서비스 시작");
    public void Stop(string serviceName) => throw Unsupported.Error("서비스 중지");
}

internal sealed class UnsupportedTasks : ITaskSchedulerReader, ITaskSchedulerWriter
{
    public IReadOnlyList<TaskInfo> Enumerate(bool includeHidden) => throw Unsupported.Error("예약 작업 조회");
    public string? GetXml(string taskPath) => throw Unsupported.Error("예약 작업 조회");
    public void SetEnabled(string taskPath, bool enabled) => throw Unsupported.Error("예약 작업 변경");
}

internal sealed class UnsupportedInspectors : ISignatureInspector, Nimbus.Engine.Abstractions.IProcessInspector, IEventLogReader
{
    public SignerInfo? GetSigner(string path) => throw Unsupported.Error("서명 조회");
    public bool IsRunning(string imagePath) => throw Unsupported.Error("프로세스 조회");
    public IReadOnlyList<string> Query(string channel, string xpath, int max) => throw Unsupported.Error("이벤트 로그 조회");
}

internal sealed class UnsupportedRecoveryAndArtifacts : IRecoveryFlagStore, IArtifactStore
{
    public void Write(string name, string content) => throw Unsupported.Error("복구 플래그");
    public void Delete(string name) => throw Unsupported.Error("복구 플래그");
    public BackupArtifact Save(string sessionId, string itemId, string kind, ReadOnlySpan<byte> content) => throw Unsupported.Error("백업 파일 저장");
}

internal sealed class EmptyDefinitions : IDefinitionSet
{
    public string? Version => null;
}

internal sealed class NullModuleLog : IModuleLog
{
    public void Write(LogLevel level, string eventId, string? detail = null) { }
}
