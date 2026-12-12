using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Nimbus.Platform.Windows.Hosting;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Ui.Services.Orchestration;

namespace Nimbus.Ui.Services;

/// <summary>UI 프로세스의 실제 이력 서비스 조립(화면과 --revert-all이 같은 구성을 쓴다).</summary>
public static class HistoryComposition
{
    public static IHistoryService Create(IElevatedRollbackChannel elevated)
    {
        var registry = ModuleRegistry.Create(HostKind.Ui,
            Nimbus.Engine.Generated.Nimbus_Modules_StartupModuleCatalog.Registrations);
        var windowsRegistry = new WindowsRegistry();
        MutationContext Context(string sessionId) =>
            ModuleHostContexts.CreateMutation(HostKind.Ui, ChangeScope.User, sessionId, windowsRegistry);

        var userStore = HistoryStore.CreateUserScope();
        var sessions = new ModuleSessionService(userStore, SessionScope.User, Context);
        return new StoreHistoryService(
            userStore,
            new HistoryStore(NimbusPaths.MachineHistoryRoot()),
            sessions,
            id => registry.Find(id)?.Create(),
            () => Context("history-read"),
            elevated);
    }
}
