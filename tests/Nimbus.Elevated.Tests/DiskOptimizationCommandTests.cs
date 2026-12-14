using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Storage;
using Nimbus.Testing.Fakes;
using Xunit;
using IProcessInspector = Nimbus.Core.Platform.IProcessInspector;

namespace Nimbus.Elevated.Tests;

/// <summary>F-23 작업자 명령: RunDefragOptimize·SetScheduledDefragEnabled를 작업자의 실제 조립(ElevatedComposition)으로 실행한다.</summary>
public sealed class DiskOptimizationCommandTests : IDisposable
{
    private const string SchedulePath = @"\Microsoft\Windows\Defrag\ScheduledDefrag";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "NimbusTest-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new() { Host = HostKind.Elevated, Scope = ChangeScope.Machine };
    private readonly HistoryStore _store;
    private readonly CommandDispatcher _dispatcher;
    private long _seq;

    public DiskOptimizationCommandTests()
    {
        _store = new HistoryStore(_root);
        _env.Volumes.Add("C:", "NTFS", VolumeMediaKind.Ssd).Add("E:", "ReFS", VolumeMediaKind.Ssd);
        _env.Tasks.Add(SchedulePath, "<Task/>", enabled: false);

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
            RunDefragOptimizePayload d => JsonSerializer.SerializeToElement(d, NimbusJsonContext.Default.RunDefragOptimizePayload),
            SetScheduledDefragPayload s => JsonSerializer.SerializeToElement(s, NimbusJsonContext.Default.SetScheduledDefragPayload),
            RollbackItemsPayload r => JsonSerializer.SerializeToElement(r, NimbusJsonContext.Default.RollbackItemsPayload),
            _ => throw new ArgumentException("payload"),
        };
        var request = new IpcRequest { Seq = ++_seq, SessionToken = "t", Command = command, Payload = json };
        return _dispatcher.DispatchAsync(request, _ => Task.CompletedTask, CancellationToken.None);
    }

    [Fact]
    public async Task Disabling_the_scheduled_defrag_is_rejected_without_touching_the_task()
    {
        _env.Tasks.SetEnabled(SchedulePath, true);
        _env.Tasks.Writes.Clear();

        IpcResponse response = await Send(IpcCommand.SetScheduledDefragEnabled, new SetScheduledDefragPayload { SessionId = "d-1-m", Enabled = false });

        Assert.False(response.Ok);
        Assert.Equal(IpcErrorCode.PolicyViolation, response.ErrorCode);
        Assert.Empty(_env.Tasks.Writes);
        Assert.True(_env.Tasks.IsEnabled(SchedulePath));
        Assert.Empty(_store.ListSessionFiles());
    }

    [Fact]
    public async Task Enabling_then_rolling_back_restores_the_original_disabled_state()
    {
        IpcResponse apply = await Send(IpcCommand.SetScheduledDefragEnabled, new SetScheduledDefragPayload { SessionId = "d-2-m", Enabled = true });

        Assert.True(apply.Ok, apply.ErrorMessage);
        Assert.True(_env.Tasks.IsEnabled(SchedulePath));
        ItemRecord item = Assert.Single(_store.ReadSession(Assert.Single(_store.ListSessionFiles())).Items);
        Assert.Equal(ItemState.Verified, item.State);
        Assert.Equal(false, item.Before!.Enabled);

        IpcResponse rollback = await Send(IpcCommand.RollbackItems, new RollbackItemsPayload { SessionId = "d-2-m", ItemIds = [item.ItemId] });

        Assert.True(rollback.Ok, rollback.ErrorMessage);
        Assert.False(_env.Tasks.IsEnabled(SchedulePath));
        Assert.Equal([$"{SchedulePath}|True", $"{SchedulePath}|False"], _env.Tasks.Writes);
    }

    [Fact]
    public async Task Run_defrag_optimize_executes_only_volume_O_U_for_an_ntfs_volume()
    {
        IpcResponse response = await Send(IpcCommand.RunDefragOptimize, new RunDefragOptimizePayload { SessionId = "d-3-m", Volume = "C:" });

        Assert.True(response.Ok, response.ErrorMessage);
        Assert.Equal(["C:", "/O", "/U"], Assert.Single(_env.Defrag.Runs));
    }

    [Fact]
    public async Task Run_defrag_optimize_nonzero_exit_fails_the_item()
    {
        _env.Defrag.ExitCode = 2;

        IpcResponse response = await Send(IpcCommand.RunDefragOptimize, new RunDefragOptimizePayload { SessionId = "d-4-m", Volume = "C:" });

        Assert.False(response.Ok);
        ItemRecord item = Assert.Single(_store.ReadSession(Assert.Single(_store.ListSessionFiles())).Items);
        Assert.Equal(ItemState.Failed, item.State);
    }

    [Theory]
    [InlineData("E:")] // ReFS(Dev Drive): 대상 아님
    [InlineData("Z:")] // 없는 볼륨
    [InlineData("C:\\")]
    [InlineData("C: /D")]
    [InlineData("")]
    public async Task Run_defrag_optimize_refuses_unusable_volumes_without_running_defrag(string volume)
    {
        IpcResponse response = await Send(IpcCommand.RunDefragOptimize, new RunDefragOptimizePayload { SessionId = "d-5-m", Volume = volume });

        Assert.False(response.Ok);
        Assert.Empty(_env.Defrag.Runs);
    }
}
