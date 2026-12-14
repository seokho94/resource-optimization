using System.Runtime.InteropServices;
using Nimbus.Core;
using Nimbus.Elevated;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Nimbus.Engine.Safety;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Platform.Windows.Safety;
using Nimbus.Platform.Windows.Trust;
using Nimbus.Storage;

// DLL 탐색 제한(architecture.md 3.1): 시스템 폴더에서만 DLL을 읽는다. 다른 코드가 실행되기 전에 호출한다.
const uint LoadLibrarySearchSystem32 = 0x00000800;
NativeMethods.SetDefaultDllDirectories(LoadLibrarySearchSystem32);

// 모듈 카탈로그(소스 생성기 산출물)는 모듈 어셈블리가 구현되면 여기에 인자로 추가한다.
// 등록은 컴파일 시점에 끝나므로 상승 프로세스는 리플렉션으로 모듈을 찾지 않는다(AD-2).
ModuleRegistry registry = ElevatedComposition.CreateModuleRegistry();

var inspector = new WindowsProcessInspector();
var winRegistry = new WindowsRegistry();
HistoryStore machineStore = HistoryStore.CreateMachineScope(new AdminOnlyHistoryProvisioner());
var executor = ElevatedComposition.CreateExecutor(
    winRegistry,
    machineStore,
    typeof(ElevatedHost).Assembly.GetName().Version?.ToString() ?? "0.0.0");
var host = new ElevatedHost(
    ElevatedHost.CreateDefaultVerifier(inspector),
    inspector,
    registry,
    executor,
    executor,
    new RestorePointPolicy(new WindowsRestorePointApi()),
    ElevatedComposition.CreateRecoveryService(winRegistry, machineStore),
    new Nimbus.Platform.Windows.Tasks.WindowsTaskScheduler())
{
    Log = ElevatedLog.Write,
};

try
{
    return await host.RunAsync(args, CancellationToken.None).ConfigureAwait(false);
}
catch (Exception ex)
{
    ElevatedLog.Write($"처리되지 않은 예외: {ex.GetType().Name}");
    return ExitCodes.IpcFailed;
}

internal static partial class NativeMethods
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool SetDefaultDllDirectories(uint directoryFlags);
}
