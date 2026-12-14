using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Scheduling;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Registry;
using Nimbus.Testing.Fakes;
using Xunit;
using IProcessInspector = Nimbus.Core.Platform.IProcessInspector;

namespace Nimbus.Elevated.Tests;

/// <summary>F-19 RegisterScheduledCleanup: 작업 경로·실행 파일이 고정이고 인수로 받지 않는다.</summary>
public sealed class RegisterScheduledCleanupTests
{
    private readonly FakeTaskScheduler _tasks = new();
    private readonly CommandDispatcher _dispatcher;

    public RegisterScheduledCleanupTests()
    {
        _dispatcher = new CommandDispatcher(ModuleRegistry.Create(Nimbus.Engine.Abstractions.HostKind.Elevated), new NoBatch(), new Inspector(),
            taskRegistrar: _tasks);
    }

    private sealed class NoBatch : IBatchExecutor
    {
        public Task<IpcResponse> ApplyAsync(ApplyBatchPayload payload, ModuleRegistry registry, Func<IpcProgress, Task> reportProgress, CancellationToken ct) =>
            throw new InvalidOperationException();
    }

    private sealed class Inspector : IProcessInspector
    {
        public ProcessInfo? Query(int processId) => new(processId, null, 1, true, null);
        public ProcessInfo QueryCurrent() => Query(Environment.ProcessId)!;
    }

    private Task<IpcResponse> Send(string json)
    {
        JsonElement payload = JsonDocument.Parse(json).RootElement.Clone();
        return _dispatcher.DispatchAsync(
            new IpcRequest { Seq = 1, SessionToken = "t", Command = IpcCommand.RegisterScheduledCleanup, Payload = payload },
            _ => Task.CompletedTask, CancellationToken.None);
    }

    [Fact]
    public async Task Registers_only_the_fixed_task_path_with_the_fixed_executable_at_highest_privilege()
    {
        IpcResponse response = await Send("""{"schedule":{"frequency":"Daily","hour":4,"minute":0,"daysOfWeek":[],"dayOfMonth":1},"enabled":true}""");

        Assert.True(response.Ok);
        Assert.Equal([ScheduledCleanupTask.TaskPath], _tasks.Registered);
        Assert.Equal([@"\Nimbus\ScheduledCleanup"], _tasks.Paths);
        ScheduledTaskSnapshot snapshot = ScheduledTaskSnapshot.TryParse(_tasks.GetXml(ScheduledCleanupTask.TaskPath)!)!;
        Assert.Equal(ScheduledCleanupTask.ExecutablePath(), snapshot.Command);
        Assert.EndsWith(@"\Nimbus\Nimbus.Scheduled.exe", snapshot.Command);
        Assert.True(snapshot.Highest);
        Assert.Equal("PT30M", snapshot.TimeLimit);
        Assert.True(snapshot.OnlyOnAc && snapshot.RunOnlyIfIdle && snapshot.StartWhenAvailable);
    }

    [Theory]
    [InlineData("""{"schedule":{"frequency":"Daily","hour":4,"minute":0},"enabled":true,"path":"C:\\evil.exe"}""")]
    [InlineData("""{"schedule":{"frequency":"Daily","hour":4,"minute":0},"enabled":true,"exePath":"C:\\evil.exe"}""")]
    [InlineData("""{"schedule":{"frequency":"Daily","hour":4,"minute":0,"arguments":"-x"},"enabled":true}""")]
    [InlineData("""{"schedule":{"frequency":"Daily","hour":4,"minute":0},"enabled":true,"taskPath":"\\Evil\\Task"}""")]
    public async Task Payloads_carrying_a_path_are_rejected_and_nothing_is_registered(string json)
    {
        IpcResponse response = await Send(json);

        Assert.False(response.Ok);
        Assert.Equal(IpcErrorCode.InvalidRequest, response.ErrorCode);
        Assert.Empty(_tasks.Registered);
    }

    [Fact]
    public async Task Out_of_range_schedule_is_rejected()
    {
        IpcResponse response = await Send("""{"schedule":{"frequency":"Daily","hour":99,"minute":0},"enabled":true}""");

        Assert.False(response.Ok);
        Assert.Empty(_tasks.Registered);
    }

    [Fact]
    public async Task Worker_without_a_registrar_refuses_the_command()
    {
        var dispatcher = new CommandDispatcher(ModuleRegistry.Create(Nimbus.Engine.Abstractions.HostKind.Elevated), new NoBatch(), new Inspector());
        JsonElement payload = JsonDocument.Parse("""{"schedule":{"frequency":"Daily","hour":4,"minute":0},"enabled":true}""").RootElement.Clone();

        IpcResponse response = await dispatcher.DispatchAsync(
            new IpcRequest { Seq = 1, SessionToken = "t", Command = IpcCommand.RegisterScheduledCleanup, Payload = payload },
            _ => Task.CompletedTask, CancellationToken.None);

        Assert.False(response.Ok);
    }

    [Fact]
    public void The_payload_type_has_no_path_member()
    {
        string[] names = [.. typeof(RegisterScheduledCleanupPayload).GetProperties().Select(p => p.Name)];
        Assert.Equal(["Enabled", "Schedule"], names.Order());
        Assert.DoesNotContain(typeof(ScheduleSpec).GetProperties(), p => p.PropertyType == typeof(string));
    }
}
