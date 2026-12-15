using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Registry;
using Xunit;
using IProcessInspector = Nimbus.Core.Platform.IProcessInspector;

namespace Nimbus.Elevated.Tests;

public sealed class ElevatedLaunchArgumentsTests
{
    private static string[] Valid() =>
        ["--pipe", "Nimbus.elevated.abc", "--ui-pid", "123", "--ui-start", "133000000000000000", "--ui-sid", "S-1-5-21-1-2-3-1001", "--token-hash", "aB_-9"];

    [Fact]
    public void Round_trips()
    {
        var args = new ElevatedLaunchArguments
        {
            PipeName = "Nimbus.elevated.abc",
            UiProcessId = 123,
            UiStartFileTime = 133000000000000000,
            UiSid = "S-1-5-21-1-2-3-1001",
            TokenHash = "aB_-9",
        };

        Assert.True(ElevatedLaunchArguments.TryParse(args.ToCommandLine().Split(' '), out ElevatedLaunchArguments? parsed));
        Assert.Equal(args, parsed);
    }

    [Fact]
    public void Valid_arguments_parse() => Assert.True(ElevatedLaunchArguments.TryParse(Valid(), out _));

    [Fact]
    public void Unknown_missing_duplicate_or_malformed_arguments_are_rejected()
    {
        string[] v = Valid();
        Assert.False(ElevatedLaunchArguments.TryParse([], out _));
        Assert.False(ElevatedLaunchArguments.TryParse([.. v, "--extra", "x"], out _));
        Assert.False(ElevatedLaunchArguments.TryParse([.. v[..8], "--pipe", "other"], out _));
        Assert.False(ElevatedLaunchArguments.TryParse([.. v[..2], "--ui-pid", "-1", .. v[4..]], out _));
        Assert.False(ElevatedLaunchArguments.TryParse([.. v[..6], "--ui-sid", "notasid", .. v[8..]], out _));
        Assert.False(ElevatedLaunchArguments.TryParse(["--pipe", "a b", .. v[2..]], out _));
    }
}

public sealed class CommandDispatcherTests
{
    private sealed class Executor : IBatchExecutor
    {
        public int Calls { get; private set; }

        public Task<IpcResponse> ApplyAsync(ApplyBatchPayload payload, ModuleRegistry registry, Func<IpcProgress, Task> reportProgress, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new IpcResponse { Seq = 0, Ok = true });
        }
    }

    private sealed class Inspector(bool elevated) : IProcessInspector
    {
        public ProcessInfo? Query(int processId) => new(processId, null, 1, elevated, null);

        public ProcessInfo QueryCurrent() => Query(Environment.ProcessId)!;
    }

    private static IpcRequest Request(IpcCommand command, ApplyBatchPayload? payload = null) => new()
    {
        Seq = 7,
        SessionToken = "t",
        Command = command,
        Payload = payload is null ? null : JsonSerializer.SerializeToElement(payload, NimbusJsonContext.Default.ApplyBatchPayload),
    };

    private static CommandDispatcher Create(IBatchExecutor executor, bool elevated = true) =>
        new(ModuleRegistry.Create(HostKind.Elevated), executor, new Inspector(elevated));

    private static Task<IpcResponse> Run(CommandDispatcher d, IpcRequest r) => d.DispatchAsync(r, _ => Task.CompletedTask, CancellationToken.None);

    [Fact]
    public async Task Unimplemented_command_is_refused()
    {
        IpcResponse r = await Run(Create(new Executor()), Request(IpcCommand.CleanWer));

        Assert.False(r.Ok);
        Assert.Equal(IpcErrorCode.OperationFailed, r.ErrorCode);
    }

    [Fact]
    public async Task Query_info_reports_elevation()
    {
        Assert.True((await Run(Create(new Executor()), Request(IpcCommand.QueryElevatedInfo))).Ok);

        IpcResponse r = await Run(Create(new Executor(), elevated: false), Request(IpcCommand.QueryElevatedInfo));
        Assert.Equal(IpcErrorCode.PermissionDenied, r.ErrorCode);
    }

    [Fact]
    public async Task ApplyBatch_without_payload_is_invalid()
    {
        var executor = new Executor();

        IpcResponse r = await Run(Create(executor), Request(IpcCommand.ApplyBatch));

        Assert.Equal(IpcErrorCode.InvalidRequest, r.ErrorCode);
        Assert.Equal(0, executor.Calls);
    }

    [Fact]
    public async Task ApplyBatch_with_module_not_in_registry_is_rejected_without_running()
    {
        var executor = new Executor();
        var payload = new ApplyBatchPayload
        {
            SessionId = "s1",
            Items = [new BatchItem { ModuleId = "F-99", Operation = "delete", TargetId = "x" }],
        };

        IpcResponse r = await Run(Create(executor), Request(IpcCommand.ApplyBatch, payload));

        Assert.False(r.Ok);
        Assert.Equal(IpcErrorCode.PolicyViolation, r.ErrorCode);
        Assert.Equal(0, executor.Calls);
    }

    private sealed class Gate(string? module = null, string? rule = null) : Nimbus.Core.Safety.ISafetyGate
    {
        public bool IsReadable => true;
        public bool IsModuleDisabled(string moduleId) => moduleId == module;
        public bool IsRuleRevoked(string ruleId) => ruleId == rule;
        public void Refresh() { }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApplyBatch_with_switched_off_module_or_revoked_rule_is_rejected_without_running(bool byModule)
    {
        var executor = new Executor();
        var registry = ElevatedComposition.CreateModuleRegistry();
        string moduleId = registry.Modules[0].Descriptor.Id;
        var dispatcher = new CommandDispatcher(registry, executor, new Inspector(true),
            safety: byModule ? new Gate(module: moduleId) : new Gate(rule: "wer.machine"));
        var payload = new ApplyBatchPayload
        {
            SessionId = "s1",
            Items = [new BatchItem { ModuleId = moduleId, Operation = "delete", TargetId = "wer.machine:profile" }],
        };

        IpcResponse r = await Run(dispatcher, Request(IpcCommand.ApplyBatch, payload));

        Assert.Equal(IpcErrorCode.PolicyViolation, r.ErrorCode);
        Assert.Equal(0, executor.Calls);
    }
}
