using System.Security.Principal;
using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Ipc;
using Nimbus.Modules.Startup;
using Nimbus.Platform.Windows.Hosting;
using Nimbus.Platform.Windows.Registry;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Ui.Services;

namespace Nimbus.DevCli;

/// <summary>
/// F-06 실기 왕복 확인 도구.
/// <list type="bullet">
/// <item><c>startup roundtrip --scope user</c>: HKCU 더미 Run 값을 만들고 변경 → 검증 → 롤백 → 원복 확인 → 더미 삭제.</item>
/// <item><c>startup roundtrip --scope machine --name NimbusDevDummy.x</c>: UAC → 파이프 → 변경 → 롤백. HKLM 더미 값은 먼저 만들어 둔다.</item>
/// <item><c>startup seed-machine|cleanup-machine --name NimbusDevDummy.x</c>: HKLM 더미 Run 값 만들기·지우기(관리자 권한 필요).</item>
/// </list>
/// 이름이 <see cref="DummyPrefix"/>로 시작하는 값만 다룬다. 다른 시작 프로그램은 건드리지 않는다.
/// </summary>
internal static class StartupCommands
{
    public const string DummyPrefix = "NimbusDevDummy.";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunKey64 = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private static readonly byte[] DummyEnabled = [6, 0, 0, 0, 0xAA, 0xBB, 0xCC, 0xDD, 1, 2, 3, 4];

    private static readonly WindowsRegistry Registry = new();

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 2 || args[0] != "startup")
            return Usage();

        string? scope = Option(args, "--scope");
        string? name = Option(args, "--name");
        try
        {
            switch (args[1])
            {
                case "roundtrip" when scope == "user":
                    return await UserRoundTripAsync(name ?? DummyPrefix + Guid.NewGuid().ToString("N")[..8]);
                case "roundtrip" when scope == "machine" && name is not null:
                    return await MachineRoundTripAsync(name);
                case "seed-machine" when name is not null:
                    return SeedMachine(name);
                case "cleanup-machine" when name is not null:
                    return CleanupMachine(name);
                default:
                    return Usage();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine($"실패: {ex.Message}");
            return 1;
        }
    }

    private static int Usage()
    {
        Console.Error.WriteLine("""
            사용법:
              Nimbus.DevCli startup roundtrip --scope user [--name NimbusDevDummy.x]
              Nimbus.DevCli startup roundtrip --scope machine --name NimbusDevDummy.x
              Nimbus.DevCli startup seed-machine --name NimbusDevDummy.x      (관리자 권한 터미널)
              Nimbus.DevCli startup cleanup-machine --name NimbusDevDummy.x   (관리자 권한 터미널)
            """);
        return 2;
    }

    private static string? Option(string[] args, string key)
    {
        int i = Array.IndexOf(args, key);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static string RequireDummy(string name) =>
        name.StartsWith(DummyPrefix, StringComparison.Ordinal) && name.Length > DummyPrefix.Length && !name.Contains('|')
            ? name
            : throw new InvalidOperationException($"더미 이름은 '{DummyPrefix}'로 시작해야 합니다.");

    // ---- 사용자 범위: UI(이 프로세스) 안에서 처리 ----

    private static async Task<int> UserRoundTripAsync(string name)
    {
        RequireDummy(name);
        var module = new StartupAppsModule();
        var store = HistoryStore.CreateUserScope();
        MutationContext Ctx(string id) => ModuleHostContexts.CreateMutation(HostKind.Ui, ChangeScope.User, id, Registry);
        var sessions = new ModuleSessionService(store, SessionScope.User, Ctx, "devcli");

        Registry.SetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, RunKey, name, RegistryValueType.String,
            System.Text.Encoding.Unicode.GetBytes(@"C:\Nimbus.DoesNotExist\dummy.exe" + "\0"));
        Registry.SetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, ApprovedKey, name, RegistryValueType.Binary, DummyEnabled);
        try
        {
            byte[] original = ReadApproved(RegistryHiveId.CurrentUser, name)!;
            Console.WriteLine($"[1] 더미 Run 값 준비: HKCU {name}, 원래 승인 값 {Convert.ToHexString(original)}");

            string sessionId = SessionIds.New(DateTimeOffset.UtcNow);
            var scan = await module.ScanAsync(Ctx(sessionId), CancellationToken.None);
            var plan = await module.PreviewAsync(scan,
                new Selection([$"RunUser:{name}"], new Dictionary<string, string>(), SelectionSource.Manual),
                ModuleHostContexts.CreatePreview(), CancellationToken.None);
            if (plan.Changes.Count != 1)
                return Fail("계획에 더미 항목이 없습니다.");

            var (_, result) = await sessions.ApplyAsync(module, plan.Changes, plan.PlanHash, sessionId, SessionTrigger.Manual, CancellationToken.None);
            byte[]? changed = ReadApproved(RegistryHiveId.CurrentUser, name);
            Console.WriteLine($"[2] 변경: 상태 {result.Items[0].State}, 승인 값 {Convert.ToHexString(changed ?? [])}");
            if (result.Items[0].State != ItemState.Verified || changed is null || (changed[0] & 1) == 0)
                return Fail("변경 또는 검증에 실패했습니다.");

            SessionRollbackResult rb = await sessions.RollbackAsync(module, sessionId, null, CancellationToken.None);
            byte[]? restored = ReadApproved(RegistryHiveId.CurrentUser, name);
            Console.WriteLine($"[3] 롤백: {string.Join(',', rb.Items.Select(i => i.Status))}, 승인 값 {Convert.ToHexString(restored ?? [])}");

            bool same = restored is not null && restored.AsSpan().SequenceEqual(original);
            Console.WriteLine($"[4] 세션 JSON: {store.SessionPath(sessions.FindSession(sessionId)!)}");
            Console.WriteLine($"    저널: {store.JournalPath(sessionId)}");
            return same && rb.AllRolledBack ? Pass("원래 바이트와 같습니다.") : Fail("롤백 후 바이트가 다릅니다.");
        }
        finally
        {
            Registry.DeleteValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, RunKey, name);
            Registry.DeleteValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, ApprovedKey, name);
            Console.WriteLine("[5] 더미 값을 지웠습니다.");
        }
    }

    // ---- 시스템 범위: UAC → 파이프 → 상승 작업자 ----

    private static async Task<int> MachineRoundTripAsync(string name)
    {
        RequireDummy(name);
        byte[]? original = ReadApproved(RegistryHiveId.LocalMachine, name);
        if (!Registry.GetValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, RunKey64, name).Exists)
            return Fail($"HKLM 더미 Run 값이 없습니다. 관리자 터미널에서 'startup seed-machine --name {name}'을 먼저 실행하세요.");
        Console.WriteLine($"[1] HKLM 더미 확인: {name}, 승인 값 {(original is null ? "(없음)" : Convert.ToHexString(original))}");

        ElevationLauncher launcher = ElevationLauncherFactory.CreateDefault();
        Console.WriteLine("[2] 상승 작업자를 시작합니다. UAC 동의 화면에서 [예]를 누르세요...");
        ElevationLaunchResult launch = launcher.Launch();
        if (!launch.Started)
            return Fail($"상승 작업자를 시작하지 못했습니다: {launch.Outcome} (신뢰 검증 {launch.TrustFailure}, Win32 {launch.Win32Error}).");

        using IpcClient client = await IpcClient.ConnectAsync(launcher.CreateClientOptions(launch.Session!), CancellationToken.None);
        IpcResponse info = await client.SendAsync(IpcCommand.QueryElevatedInfo, null, null, CancellationToken.None);
        Console.WriteLine($"[3] 파이프 연결: 작업자 PID {launch.Session!.WorkerProcessId}, 상승 확인 {(info.Ok ? "예" : "아니오")}");
        if (!info.Ok)
            return Fail("작업자가 상승 상태가 아닙니다.");

        string sessionId = SessionIds.New(DateTimeOffset.UtcNow, machine: true);
        var apply = new ApplyBatchPayload
        {
            SessionId = sessionId,
            Items = [new BatchItem { ModuleId = "F-06", Operation = StartupAppsModule.DisableOperation, TargetId = $"RunMachine64:{name}" }],
        };
        IpcResponse applied = await client.SendAsync(IpcCommand.ApplyBatch,
            JsonSerializer.SerializeToElement(apply, NimbusJsonContext.Default.ApplyBatchPayload),
            p => Console.WriteLine($"    진행 {p.Percent}% {p.Message}"), CancellationToken.None);
        byte[]? changed = ReadApproved(RegistryHiveId.LocalMachine, name);
        Console.WriteLine($"[4] 변경: {(applied.Ok ? "성공" : $"실패 {applied.ErrorCode} {applied.ErrorMessage}")}, 승인 값 {Convert.ToHexString(changed ?? [])}");
        if (!applied.Ok || changed is null || (changed[0] & 1) == 0)
            return Fail("변경 또는 검증에 실패했습니다.");

        var rollback = new RollbackItemsPayload { SessionId = sessionId, ItemIds = ["i-0001"] };
        IpcResponse rolled = await client.SendAsync(IpcCommand.RollbackItems,
            JsonSerializer.SerializeToElement(rollback, NimbusJsonContext.Default.RollbackItemsPayload), null, CancellationToken.None);
        byte[]? restored = ReadApproved(RegistryHiveId.LocalMachine, name);
        Console.WriteLine($"[5] 롤백: {(rolled.Ok ? "성공" : $"실패 {rolled.ErrorCode} {rolled.ErrorMessage}")}, 승인 값 {(restored is null ? "(없음)" : Convert.ToHexString(restored))}");

        Console.WriteLine($@"[6] 세션 JSON·저널(관리자만 읽을 수 있음): %ProgramData%\Nimbus\history\sessions\...\{sessionId}.json, ...\journal\{sessionId}.jsonl");
        bool same = (original is null && restored is null) || (original is not null && restored is not null && restored.AsSpan().SequenceEqual(original));
        return same && rolled.Ok ? Pass("원래 바이트와 같습니다.") : Fail("롤백 후 바이트가 다릅니다.");
    }

    private static int SeedMachine(string name)
    {
        RequireAdmin();
        RequireDummy(name);
        Registry.SetValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, RunKey64, name, RegistryValueType.String,
            System.Text.Encoding.Unicode.GetBytes(@"C:\Nimbus.DoesNotExist\dummy.exe" + "\0"));
        Registry.SetValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, ApprovedKey, name, RegistryValueType.Binary, DummyEnabled);
        Console.WriteLine($"HKLM 더미 Run 값을 만들었습니다: {name} (승인 값 {Convert.ToHexString(DummyEnabled)})");
        return 0;
    }

    private static int CleanupMachine(string name)
    {
        RequireAdmin();
        RequireDummy(name);
        Registry.DeleteValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, RunKey64, name);
        Registry.DeleteValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, ApprovedKey, name);
        Console.WriteLine($"HKLM 더미 값을 지웠습니다: {name}");
        return 0;
    }

    private static void RequireAdmin()
    {
        using WindowsIdentity id = WindowsIdentity.GetCurrent();
        if (!new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator))
            throw new InvalidOperationException("관리자 권한으로 실행한 터미널이 필요합니다.");
    }

    private static byte[]? ReadApproved(RegistryHiveId hive, string name) =>
        Registry.GetValue(hive, RegistryViewId.Registry64, ApprovedKey, name) is { Exists: true } v ? v.Bytes : null;

    private static int Pass(string message)
    {
        Console.WriteLine($"PASS: {message}");
        return 0;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine($"FAIL: {message}");
        return 1;
    }
}
