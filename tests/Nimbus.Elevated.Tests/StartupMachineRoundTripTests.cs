using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Storage;
using Nimbus.Testing.Fakes;
using Xunit;
using IProcessInspector = Nimbus.Core.Platform.IProcessInspector;

namespace Nimbus.Elevated.Tests;

/// <summary>
/// 시스템 범위 F-06 왕복: IPC 명령(ApplyBatch → RollbackItems)을 작업자의 실제 조립(ElevatedComposition)으로 실행한다.
/// 레지스트리만 페이크(HKLM)이고 모듈·세션 실행기·이력 저장소는 실제 코드다.
/// </summary>
public sealed class StartupMachineRoundTripTests : IDisposable
{
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private static readonly byte[] Original = [6, 0, 0, 0, 0xAA, 0xBB, 0xCC, 0xDD, 1, 2, 3, 4];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "NimbusTest-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new() { Host = HostKind.Elevated, Scope = ChangeScope.Machine };
    private readonly HistoryStore _store;
    private readonly CommandDispatcher _dispatcher;

    public StartupMachineRoundTripTests()
    {
        _store = new HistoryStore(_root);
        _env.Registry.Seed("HKLM", "64", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Contoso", "REG_SZ", [1, 0]);
        _env.Registry.Seed("HKLM", "64", ApprovedKey, "Contoso", "REG_BINARY", Original);
        _env.Registry.Seed("HKCU", "64", @"Software\Microsoft\Windows\CurrentVersion\Run", "UserApp", "REG_SZ", [1, 0]);

        var executor = ElevatedComposition.CreateExecutor(id => { _env.SessionId = id; return _env.CreateMutationContext(); },
            _env.CreatePreviewContext(), _store);
        _dispatcher = new CommandDispatcher(ElevatedComposition.CreateModuleRegistry(), executor, new Inspector(), executor);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class Inspector : IProcessInspector
    {
        public Nimbus.Core.Platform.ProcessInfo? Query(int processId) => new(processId, null, 1, true, null);
        public Nimbus.Core.Platform.ProcessInfo QueryCurrent() => Query(Environment.ProcessId)!;
    }

    private Task<IpcResponse> Send(IpcCommand command, object payload)
    {
        var json = payload switch
        {
            ApplyBatchPayload a => JsonSerializer.SerializeToElement(a, NimbusJsonContext.Default.ApplyBatchPayload),
            RollbackItemsPayload r => JsonSerializer.SerializeToElement(r, NimbusJsonContext.Default.RollbackItemsPayload),
            _ => throw new ArgumentException("payload"),
        };
        var request = new IpcRequest { Seq = 1, SessionToken = "t", Command = command, Payload = json };
        return _dispatcher.DispatchAsync(request, _ => Task.CompletedTask, CancellationToken.None);
    }

    private static ApplyBatchPayload Batch(string sessionId, string targetId) => new()
    {
        SessionId = sessionId,
        Items = [new BatchItem { ModuleId = "F-06", Operation = "DisableStartup", TargetId = targetId }],
    };

    private byte[]? Approved(string name) => _env.Registry.GetValue("HKLM", "64", ApprovedKey, name) is { Exists: true } v ? v.Bytes : null;

    [Fact]
    public async Task Elevated_registry_contains_startup_module_only_for_elevated_host()
    {
        Assert.NotNull(ElevatedComposition.CreateModuleRegistry().Find("F-06"));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Apply_batch_then_rollback_items_restores_bytes_and_records_session_and_journal()
    {
        IpcResponse apply = await Send(IpcCommand.ApplyBatch, Batch("sys-1-m", "RunMachine64:Contoso"));

        Assert.True(apply.Ok, apply.ErrorMessage);
        Assert.Equal(1, Approved("Contoso")![0] & 1);

        SessionRecord session = Assert.Single(_store.ListSessionFiles().Select(_store.ReadSession));
        Assert.Equal(SessionScope.Machine, session.Scope);
        ItemRecord item = Assert.Single(session.Items);
        Assert.Equal(ItemState.Verified, item.State);
        Assert.Equal(RequiredPrivilege.Admin, item.RequiredPrivilege);
        Assert.Equal(Convert.ToBase64String(Original), item.Before!.Data);
        Assert.Equal([JournalEvent.SessionStarted, JournalEvent.Prepared, JournalEvent.Applied, JournalEvent.Verified, JournalEvent.SessionEnded],
            _store.ReadJournal("sys-1-m").Records.Select(r => r.Event).ToArray());

        IpcResponse rollback = await Send(IpcCommand.RollbackItems, new RollbackItemsPayload { SessionId = "sys-1-m", ItemIds = ["i-0001"] });

        Assert.True(rollback.Ok, rollback.ErrorMessage);
        Assert.Equal(Original, Approved("Contoso"));
        Assert.Equal(ItemState.RolledBack, Assert.Single(_store.ReadSession(_store.ListSessionFiles().First(f => Path.GetFileNameWithoutExtension(f) == "sys-1-m")).Items).State);
        string rollbackId = rollback.Payload!.Value.Deserialize(NimbusJsonContext.Default.RollbackResultPayload)!.RollbackSessionId!;
        Assert.Contains(_store.ReadJournal(rollbackId).Records, r => r.Event == JournalEvent.RolledBack && r.ItemId == "i-0001");
    }

    [Fact]
    public async Task Rollback_after_external_change_fails_and_keeps_current_value()
    {
        await Send(IpcCommand.ApplyBatch, Batch("sys-2-m", "RunMachine64:Contoso"));
        byte[] external = [7, 0, 0, 0, 9, 9, 9, 9, 9, 9, 9, 9];
        _env.Registry.Seed("HKLM", "64", ApprovedKey, "Contoso", "REG_BINARY", external);

        IpcResponse rollback = await Send(IpcCommand.RollbackItems, new RollbackItemsPayload { SessionId = "sys-2-m", ItemIds = ["i-0001"] });

        Assert.False(rollback.Ok);
        Assert.Equal(IpcErrorCode.RollbackFailed, rollback.ErrorCode);
        RollbackResultPayload result = rollback.Payload!.Value.Deserialize(NimbusJsonContext.Default.RollbackResultPayload)!;
        Assert.Equal(["i-0001"], result.ExternallyChangedItemIds);
        Assert.Null(result.RollbackSessionId); // 외부 변경 항목은 롤백 대상에서 빠져 롤백 세션이 만들어지지 않는다.
        Assert.Equal(external, Approved("Contoso"));
    }

    [Fact]
    public async Task User_scope_target_cannot_be_changed_through_the_elevated_worker()
    {
        IpcResponse r = await Send(IpcCommand.ApplyBatch, Batch("sys-3-m", "RunUser:UserApp"));

        Assert.False(r.Ok);
        Assert.Empty(_env.Registry.WriteLog);
        Assert.Null(Approved("UserApp"));
    }

    [Fact]
    public async Task Unknown_target_id_and_reused_session_id_are_rejected_without_writes()
    {
        IpcResponse unknown = await Send(IpcCommand.ApplyBatch, Batch("sys-4-m", @"..\..\Windows:evil"));
        Assert.False(unknown.Ok);
        Assert.Empty(_env.Registry.WriteLog);

        Assert.True((await Send(IpcCommand.ApplyBatch, Batch("sys-5-m", "RunMachine64:Contoso"))).Ok);
        IpcResponse reuse = await Send(IpcCommand.ApplyBatch, Batch("sys-5-m", "RunMachine64:Contoso"));
        Assert.Equal(IpcErrorCode.InvalidRequest, reuse.ErrorCode);

        IpcResponse badId = await Send(IpcCommand.ApplyBatch, Batch(@"..\x", "RunMachine64:Contoso"));
        Assert.Equal(IpcErrorCode.InvalidRequest, badId.ErrorCode);
    }

    [Fact]
    public async Task Rollback_of_unknown_session_or_item_is_refused()
    {
        Assert.Equal(IpcErrorCode.TargetNotFound,
            (await Send(IpcCommand.RollbackItems, new RollbackItemsPayload { SessionId = "nope", ItemIds = ["i-0001"] })).ErrorCode);

        await Send(IpcCommand.ApplyBatch, Batch("sys-6-m", "RunMachine64:Contoso"));
        Assert.Equal(IpcErrorCode.TargetNotFound,
            (await Send(IpcCommand.RollbackItems, new RollbackItemsPayload { SessionId = "sys-6-m", ItemIds = ["i-0099"] })).ErrorCode);
    }
}
