using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Core.Policy;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Safety;
using Nimbus.Storage;
using Nimbus.Testing.Fakes;
using Xunit;
using IProcessInspector = Nimbus.Core.Platform.IProcessInspector;

namespace Nimbus.Elevated.Tests;

/// <summary>
/// F-17 RestoreRiskySetting: 작업자의 실제 조립(ElevatedComposition)으로 IPC 명령을 실행한다. 레지스트리·서비스·시스템 조회만 페이크다.
/// 반대 방향 요청은 L1에서 거부되고, 복구 후 롤백하면 서비스 시작 유형과 정책 값이 변경 전과 같다.
/// </summary>
public sealed class RestoreRiskySettingTests : IDisposable
{
    private const string PolicyKey = RiskyRestoreRules.DefenderPolicyKey;
    private const string RealtimeKey = RiskyRestoreRules.RealTimeProtectionKey;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "NimbusTest-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new() { Host = HostKind.Elevated, Scope = ChangeScope.Machine, OsBuild = "10.0.19045.0" };
    private readonly HistoryStore _store;
    private readonly RestoreApi _api = new();
    private readonly CommandDispatcher _dispatcher;

    public RestoreRiskySettingTests()
    {
        _store = new HistoryStore(_root);
        _env.Services.AddService("wuauserv", false, "Disabled");
        _env.Registry.Seed("HKLM", "64", PolicyKey, "DisableAntiSpyware", "REG_DWORD", BitConverter.GetBytes(1u));
        _env.Registry.Seed("HKLM", "64", RealtimeKey, "DisableRealtimeMonitoring", "REG_DWORD", BitConverter.GetBytes(1u));

        var executor = ElevatedComposition.CreateExecutor(id => { _env.SessionId = id; return _env.CreateMutationContext(); },
            _env.CreatePreviewContext(), _store);
        _dispatcher = new CommandDispatcher(ElevatedComposition.CreateModuleRegistry(), executor, new Inspector(), executor, new RestorePointPolicy(_api));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class Inspector : IProcessInspector
    {
        public ProcessInfo? Query(int processId) => new(processId, null, 1, true, null);
        public ProcessInfo QueryCurrent() => Query(Environment.ProcessId)!;
    }

    private sealed class RestoreApi : IRestorePointApi
    {
        public RestorePointApiResult BeginResult { get; set; } = new(RestorePointApiStatus.Created, 7, 0);
        public int Begins { get; private set; }
        public int Ends { get; private set; }

        public RestorePointApiResult Begin(string description)
        {
            Begins++;
            return BeginResult;
        }

        public RestorePointApiResult End(long sequenceNumber)
        {
            Ends++;
            return new RestorePointApiResult(RestorePointApiStatus.Created, sequenceNumber, 0);
        }
    }

    private Task<IpcResponse> Send(IpcCommand command, object payload)
    {
        var json = payload switch
        {
            ApplyBatchPayload a => JsonSerializer.SerializeToElement(a, NimbusJsonContext.Default.ApplyBatchPayload),
            RollbackItemsPayload r => JsonSerializer.SerializeToElement(r, NimbusJsonContext.Default.RollbackItemsPayload),
            _ => throw new ArgumentException("payload"),
        };
        return _dispatcher.DispatchAsync(new IpcRequest { Seq = 1, SessionToken = "t", Command = command, Payload = json }, _ => Task.CompletedTask, CancellationToken.None);
    }

    private static ApplyBatchPayload Restore(string sessionId, string targetId, string? desired = null, string? restorePoint = null)
    {
        var p = new Dictionary<string, string>();
        if (desired is not null) p["desired"] = desired;
        if (restorePoint is not null) p["restorePoint"] = restorePoint;
        return new ApplyBatchPayload
        {
            SessionId = sessionId,
            Items = [new BatchItem { ModuleId = "F-17", Operation = "RestoreRiskySetting", TargetId = targetId, Params = p.Count == 0 ? null : p }],
        };
    }

    private uint? Policy(string key, string name) =>
        _env.Registry.GetValue("HKLM", "64", key, name) is { Exists: true, Bytes: { } b } ? BitConverter.ToUInt32(b, 0) : null;

    [Fact]
    public void Elevated_registry_has_the_f17_module()
    {
        Assert.NotNull(ElevatedComposition.CreateModuleRegistry().Find("F-17"));
    }

    [Fact]
    public async Task Request_to_set_wuauserv_disabled_is_rejected_by_l1()
    {
        _env.Services.AddService("wuauserv", false, "Manual");

        IpcResponse r = await Send(IpcCommand.RestoreRiskySetting, Restore("rr-1", "risky.wuauserv", desired: "Disabled"));

        Assert.False(r.Ok);
        Assert.Equal(IpcErrorCode.PolicyViolation, r.ErrorCode);
        Assert.Equal("Manual", _env.Services.StartTypeOf("wuauserv"));
        Assert.Empty(_env.Services.StartTypeWrites);
        Assert.Equal(0, _api.Begins); // 거부된 요청은 복원 지점도 만들지 않는다.
    }

    [Theory]
    [InlineData("risky.defender.disableAntiSpyware")]
    [InlineData("risky.defender.disableRealtimeMonitoring")]
    public async Task Request_to_write_one_to_defender_policy_is_rejected_by_l1(string targetId)
    {
        _env.Registry.WriteLog.Clear();

        IpcResponse r = await Send(IpcCommand.RestoreRiskySetting, Restore("rr-2", targetId, desired: "1"));

        Assert.False(r.Ok);
        Assert.Equal(IpcErrorCode.PolicyViolation, r.ErrorCode);
        Assert.Empty(_env.Registry.WriteLog);
        Assert.Equal(1u, Policy(PolicyKey, "DisableAntiSpyware"));
    }

    [Fact]
    public async Task Unknown_target_or_other_module_is_rejected()
    {
        Assert.Equal(IpcErrorCode.PolicyViolation, (await Send(IpcCommand.RestoreRiskySetting, Restore("rr-3", "risky.windefend"))).ErrorCode);

        var other = new ApplyBatchPayload
        {
            SessionId = "rr-4",
            Items = [new BatchItem { ModuleId = "F-06", Operation = "RestoreRiskySetting", TargetId = "risky.wuauserv" }],
        };
        Assert.Equal(IpcErrorCode.PolicyViolation, (await Send(IpcCommand.RestoreRiskySetting, other)).ErrorCode);
    }

    [Fact]
    public async Task Restore_then_rollback_returns_service_start_type_and_policy_values_to_their_original_state()
    {
        var before = _env.Snapshot();
        var batch = new ApplyBatchPayload
        {
            SessionId = "rr-5",
            Items =
            [
                new BatchItem { ModuleId = "F-17", Operation = "RestoreRiskySetting", TargetId = "risky.wuauserv", Params = new Dictionary<string, string> { ["desired"] = "Manual" } },
                new BatchItem { ModuleId = "F-17", Operation = "RestoreRiskySetting", TargetId = "risky.defender.disableAntiSpyware", Params = new Dictionary<string, string> { ["desired"] = "Deleted" } },
                new BatchItem { ModuleId = "F-17", Operation = "RestoreRiskySetting", TargetId = "risky.defender.disableRealtimeMonitoring" },
            ],
        };

        IpcResponse apply = await Send(IpcCommand.RestoreRiskySetting, batch);

        Assert.True(apply.Ok, apply.ErrorMessage);
        Assert.Equal("Manual", _env.Services.StartTypeOf("wuauserv"));
        Assert.Null(Policy(PolicyKey, "DisableAntiSpyware"));
        Assert.Null(Policy(RealtimeKey, "DisableRealtimeMonitoring"));
        Assert.Equal((1, 1), (_api.Begins, _api.Ends)); // 복원 지점 시도 → 배치 후 종료
        SessionRecord session = Assert.Single(_store.ListSessionFiles().Select(_store.ReadSession));
        Assert.Equal(3, session.Items.Count);
        Assert.All(session.Items, i => Assert.Equal(ItemState.Verified, i.State));

        IpcResponse rollback = await Send(IpcCommand.RollbackItems, new RollbackItemsPayload { SessionId = "rr-5", ItemIds = [.. session.Items.Select(i => i.ItemId)] });

        Assert.True(rollback.Ok, rollback.ErrorMessage);
        Assert.Equal(before, _env.Snapshot());
        Assert.Equal("Disabled", _env.Services.StartTypeOf("wuauserv"));
        Assert.Equal(1u, Policy(PolicyKey, "DisableAntiSpyware"));
        Assert.Equal(1u, Policy(RealtimeKey, "DisableRealtimeMonitoring"));
    }

    [Fact]
    public async Task Tamper_protection_denial_returns_failure_and_keeps_the_policy_value()
    {
        _env.Faults.Reset();
        _env.Faults.DenyAccess = true;

        IpcResponse r = await Send(IpcCommand.RestoreRiskySetting, Restore("rr-6", "risky.defender.disableAntiSpyware"));

        Assert.False(r.Ok);
        Assert.Equal(1u, Policy(PolicyKey, "DisableAntiSpyware"));
        SessionRecord session = Assert.Single(_store.ListSessionFiles().Select(_store.ReadSession));
        Assert.Equal(ErrorCodes.Protected, session.Items.Single().Error?.Code);
    }

    [Fact]
    public async Task Restore_point_that_cannot_be_made_stops_unless_the_user_chose_to_continue()
    {
        _api.BeginResult = new RestorePointApiResult(RestorePointApiStatus.SystemProtectionDisabled, 0, 0);

        IpcResponse blocked = await Send(IpcCommand.RestoreRiskySetting, Restore("rr-7", "risky.wuauserv"));
        Assert.False(blocked.Ok);
        Assert.Equal("Disabled", _env.Services.StartTypeOf("wuauserv"));

        IpcResponse chosen = await Send(IpcCommand.RestoreRiskySetting, Restore("rr-8", "risky.wuauserv", restorePoint: "skip"));
        Assert.True(chosen.Ok, chosen.ErrorMessage);
        Assert.Equal("Manual", _env.Services.StartTypeOf("wuauserv"));
    }

    [Fact]
    public async Task Managed_pc_creates_no_items_so_nothing_is_restored()
    {
        _env.ManagedPc = new ManagedPcState(true, ManagedReason.Domain);
        var executor = ElevatedComposition.CreateExecutor(id => { _env.SessionId = id; return _env.CreateMutationContext(); },
            _env.CreatePreviewContext(), new HistoryStore(Path.Combine(_root, "managed")));
        var dispatcher = new CommandDispatcher(ElevatedComposition.CreateModuleRegistry(), executor, new Inspector(), executor);

        var json = JsonSerializer.SerializeToElement(Restore("rr-9", "risky.wuauserv"), NimbusJsonContext.Default.ApplyBatchPayload);
        IpcResponse r = await dispatcher.DispatchAsync(new IpcRequest { Seq = 1, SessionToken = "t", Command = IpcCommand.RestoreRiskySetting, Payload = json },
            _ => Task.CompletedTask, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal("Disabled", _env.Services.StartTypeOf("wuauserv"));
    }
}
