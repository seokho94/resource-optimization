using Nimbus.Engine.Registry;
using Nimbus.Storage.Sessions;

namespace Nimbus.Ui.Services.Orchestration;

/// <summary>저장된 세션의 항목을 변경 전 값으로 되돌리는 통로(S-09 되돌리기). 변경 전 값은 이력 저장소에서 읽는다.</summary>
public interface IModuleRollbackService
{
    Task<SessionRollbackResult> RollbackAsync(string moduleId, string sessionId, IReadOnlyList<string> itemIds, CancellationToken ct);
}

public sealed class ModuleRollbackService(ModuleRegistry registry, ModuleSessionService sessions) : IModuleRollbackService
{
    public Task<SessionRollbackResult> RollbackAsync(string moduleId, string sessionId, IReadOnlyList<string> itemIds, CancellationToken ct)
    {
        ModuleRegistration registration = registry.Find(moduleId)
            ?? throw new InvalidOperationException($"레지스트리에 없는 모듈: {moduleId}");
        return sessions.RollbackAsync(registration.Create(), sessionId, itemIds, ct);
    }
}

/// <summary>되돌리기 통로가 없는 구성(초기·테스트)용. 항상 실패 결과를 돌려준다.</summary>
public sealed class NoRollbackService : IModuleRollbackService
{
    public Task<SessionRollbackResult> RollbackAsync(string moduleId, string sessionId, IReadOnlyList<string> itemIds, CancellationToken ct) =>
        Task.FromResult(new SessionRollbackResult(string.Empty, []));
}
