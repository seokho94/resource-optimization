using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Engine.Transactions;
using Nimbus.Testing.Fakes;

namespace Nimbus.Engine.Tests;

/// <summary>기록하고 지정한 번째 쓰기에서 주입 장애를 일으키는 저널.</summary>
internal sealed class FaultingJournal : IJournal
{
    private int _count;
    public List<JournalRecord> Records { get; } = [];
    public HashSet<int> FailOn { get; } = [];
    public JournalEvent? FailOnEvent { get; set; }

    public void Append(JournalRecord record)
    {
        var n = ++_count;
        if (FailOn.Contains(n) || FailOnEvent == record.Event) throw new InjectedFaultException(n);
        Records.Add(record);
    }
}

/// <summary>레지스트리 값 하나(항목 ID = 값 이름)를 설정하는 트랜잭션 테스트용 모듈.</summary>
internal sealed class RegistryModule : IOptimizationModule
{
    public const string Hive = "HKCU", View = "64", Key = @"Software\Nimbus\Test";

    public ModuleDescriptor Descriptor { get; } = new(
        "F-98", "test.registry", ModuleCategory.Privacy, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui, false, false, ModuleDescriptor.DefaultScanTimeout, 1);

    public List<string> Calls { get; } = [];
    public HashSet<string> VerifyMismatchItems { get; } = [];
    public HashSet<string> ApplyThrowItems { get; } = [];
    public HashSet<string> RollbackFailItems { get; } = [];
    public Action<string>? OnApplied { get; set; }

    public static PlannedChange Change(string id, RollbackKind rollback = RollbackKind.Full) => new(
        id, "F-98", "SetValue", new TargetRef { Type = TargetType.RegistryValue, Hive = Hive, View = View, Key = Key, ValueName = id },
        null, new TargetState { Exists = true, Kind = "REG_BINARY", Data = "AQ==" },
        ChangeScope.User, RiskLevel.Low, rollback, PolicyDecision.Allowed, "fp", new Dictionary<string, string>());

    public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct) => throw new NotSupportedException();
    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) => throw new NotSupportedException();

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        Calls.Add("capture:" + change.ItemId);
        var v = ctx.Registry.GetValue(Hive, View, Key, change.ItemId);
        var state = new TargetState { Exists = v.Exists, Kind = v.Kind, Data = v.Bytes is null ? null : Convert.ToBase64String(v.Bytes) };
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, "sha-" + change.ItemId));
    }

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        Calls.Add("apply:" + change.ItemId);
        ctx.RegistryWriter.SetValue(Hive, View, Key, change.ItemId, "REG_BINARY", [1]);
        if (ApplyThrowItems.Contains(change.ItemId)) throw new IOException("apply 중 예외");
        OnApplied?.Invoke(change.ItemId);
        return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        Calls.Add("verify:" + change.ItemId);
        return Task.FromResult(new VerifyOutcome(VerifyMismatchItems.Contains(change.ItemId) ? VerifyStatus.Mismatch : VerifyStatus.Matched, null, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var id = request.Token.ItemId;
        Calls.Add("rollback:" + id);
        if (RollbackFailItems.Contains(id)) return Task.FromResult(new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(ErrorCodes.AccessDenied)));
        if (request.Before.State.Exists == true)
            ctx.RegistryWriter.SetValue(Hive, View, Key, id, request.Before.State.Kind!, Convert.FromBase64String(request.Before.State.Data!));
        else
            ctx.RegistryWriter.DeleteValue(Hive, View, Key, id);
        return Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, null, null));
    }
}

public class TransactionTests
{
    private static (ModuleTestEnvironment Env, RegistryModule Module, FaultingJournal Journal, SessionRunner Runner) Setup()
    {
        var env = new ModuleTestEnvironment();
        var module = new RegistryModule();
        var journal = new FaultingJournal();
        return (env, module, journal, new SessionRunner(module, journal));
    }

    [Fact]
    public async Task HappyPath_ReachesVerified_AndJournalsInOrder()
    {
        var (env, module, journal, runner) = Setup();
        var result = await runner.RunAsync([RegistryModule.Change("a")], "ph", env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ItemState.Verified, result.Items[0].State);
        Assert.Equal(["capture:a", "apply:a", "verify:a"], module.Calls);
        Assert.Equal(
            [JournalEvent.SessionStarted, JournalEvent.Prepared, JournalEvent.Applied, JournalEvent.Verified, JournalEvent.SessionEnded],
            journal.Records.Select(r => r.Event).ToArray());
    }

    [Fact]
    public async Task JournalWriteFailure_DoesNotCallApply_C5()
    {
        var (env, module, journal, runner) = Setup();
        journal.FailOnEvent = JournalEvent.Prepared;

        var result = await runner.RunAsync([RegistryModule.Change("a")], null, env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ItemState.Failed, result.Items[0].State);
        Assert.Equal(ErrorCodes.JournalWrite, result.Items[0].Error!.Code);
        Assert.DoesNotContain("apply:a", module.Calls);
        Assert.Equal(0, env.WriteCount);
    }

    [Fact]
    public async Task JournalFailureOnOneItem_Isolated_OthersContinue()
    {
        var (env, module, journal, runner) = Setup();
        journal.FailOn.Add(5); // 1: SessionStarted, 2~4: a prepared/applied/verified, 5: b prepared

        var result = await runner.RunAsync([RegistryModule.Change("a"), RegistryModule.Change("b"), RegistryModule.Change("c")], null,
            env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal([ItemState.Verified, ItemState.Failed, ItemState.Verified], result.Items.Select(i => i.State).ToArray());
        Assert.DoesNotContain("apply:b", module.Calls);
    }

    [Fact]
    public async Task VerifyMismatch_RollsBackItem_AndRestoresOriginalState()
    {
        var (env, module, _, runner) = Setup();
        env.Registry.Seed(RegistryModule.Hive, RegistryModule.View, RegistryModule.Key, "a", "REG_BINARY", [9]);
        var before = env.Snapshot();
        module.VerifyMismatchItems.Add("a");

        var result = await runner.RunAsync([RegistryModule.Change("a")], null, env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ItemState.RolledBack, result.Items[0].State);
        Assert.Equal(before, env.Snapshot());
        Assert.Contains("rollback:a", module.Calls);
    }

    [Fact]
    public async Task VerifyMismatch_OnNewValue_RemovesIt()
    {
        var (env, module, _, runner) = Setup();
        var before = env.Snapshot();
        module.VerifyMismatchItems.Add("a");

        var result = await runner.RunAsync([RegistryModule.Change("a")], null, env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ItemState.RolledBack, result.Items[0].State);
        Assert.Equal(before, env.Snapshot());
    }

    [Fact]
    public async Task ApplyThrows_Compensates()
    {
        var (env, module, _, runner) = Setup();
        var before = env.Snapshot();
        module.ApplyThrowItems.Add("a");

        var result = await runner.RunAsync([RegistryModule.Change("a")], null, env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ItemState.RolledBack, result.Items[0].State);
        Assert.Equal(before, env.Snapshot());
    }

    [Fact]
    public async Task CompensationFails_NeedsAttention()
    {
        var (env, module, _, runner) = Setup();
        module.VerifyMismatchItems.Add("a");
        module.RollbackFailItems.Add("a");

        var result = await runner.RunAsync([RegistryModule.Change("a")], null, env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ItemState.NeedsAttention, result.Items[0].State);
    }

    [Fact]
    public async Task VerifyMismatch_OnNonRollbackable_NeedsAttention()
    {
        var (env, module, _, runner) = Setup();
        module.VerifyMismatchItems.Add("a");

        var result = await runner.RunAsync([RegistryModule.Change("a", RollbackKind.None)], null, env.CreateMutationContext(), CancellationToken.None);

        Assert.Equal(ItemState.NeedsAttention, result.Items[0].State);
        Assert.DoesNotContain("rollback:a", module.Calls);
    }

    [Fact]
    public async Task Cancellation_FinishesCurrentItem_AndSkipsRest()
    {
        var (env, module, _, runner) = Setup();
        using var cts = new CancellationTokenSource();
        module.OnApplied = _ => cts.Cancel();

        var result = await runner.RunAsync([RegistryModule.Change("a"), RegistryModule.Change("b"), RegistryModule.Change("c")], null,
            env.CreateMutationContext(), cts.Token);

        Assert.True(result.Cancelled);
        Assert.Equal([ItemState.Verified, ItemState.Skipped, ItemState.Skipped], result.Items.Select(i => i.State).ToArray());
        Assert.DoesNotContain("capture:b", module.Calls);
    }

    [Fact]
    public async Task SessionRollback_RunsInReverseApplyOrder_AndRestoresState()
    {
        var (env, module, _, runner) = Setup();
        env.Registry.Seed(RegistryModule.Hive, RegistryModule.View, RegistryModule.Key, "b", "REG_BINARY", [7]);
        var before = env.Snapshot();
        var ctx = env.CreateMutationContext();

        var result = await runner.RunAsync([RegistryModule.Change("a"), RegistryModule.Change("b"), RegistryModule.Change("c")], null, ctx, CancellationToken.None);
        Assert.NotEqual(before, env.Snapshot());
        module.Calls.Clear();

        var rb = await Compensator.RollbackSessionAsync(module, result.Items, ctx, "s-rb", null, CancellationToken.None);

        Assert.Equal(["rollback:c", "rollback:b", "rollback:a"], module.Calls);
        Assert.Equal(["c", "b", "a"], rb.Select(r => r.ItemId).ToArray());
        Assert.All(result.Items, i => Assert.Equal(ItemState.RolledBack, i.State));
        Assert.Equal(before, env.Snapshot());
    }

    [Fact]
    public async Task SessionRollback_ContinuesAfterFailure_AndKeepsNonRollbackableState()
    {
        var (env, module, _, runner) = Setup();
        var ctx = env.CreateMutationContext();
        var result = await runner.RunAsync([RegistryModule.Change("a"), RegistryModule.Change("b", RollbackKind.None), RegistryModule.Change("c")], null, ctx, CancellationToken.None);
        module.RollbackFailItems.Add("c");

        var rb = await Compensator.RollbackSessionAsync(module, result.Items, ctx, "s-rb", null, CancellationToken.None);

        Assert.Equal([ItemState.RolledBack, ItemState.Verified, ItemState.Verified], result.Items.Select(i => i.State).ToArray());
        Assert.Equal(RollbackStatus.NotRollbackable, rb.Single(r => r.ItemId == "b").Outcome.Status);
        Assert.Equal(RollbackStatus.Failed, rb.Single(r => r.ItemId == "c").Outcome.Status);
    }

    [Fact]
    public void StateMachine_AllowsDocumentedTransitions()
    {
        (ItemState, ItemState)[] ok =
        [
            (ItemState.Planned, ItemState.Skipped), (ItemState.Planned, ItemState.Prepared), (ItemState.Planned, ItemState.Failed),
            (ItemState.Prepared, ItemState.Applied), (ItemState.Prepared, ItemState.Compensating),
            (ItemState.Applied, ItemState.Verified), (ItemState.Applied, ItemState.Compensating),
            (ItemState.Compensating, ItemState.RolledBack), (ItemState.Compensating, ItemState.NeedsAttention),
            (ItemState.Verified, ItemState.RolledBack),
        ];
        foreach (var (from, to) in ok) Assert.True(ItemStateMachine.CanTransition(from, to), $"{from}→{to}");
    }

    [Theory]
    [InlineData(ItemState.Planned, ItemState.Applied)]
    [InlineData(ItemState.Planned, ItemState.Verified)]
    [InlineData(ItemState.Prepared, ItemState.Verified)]
    [InlineData(ItemState.Applied, ItemState.RolledBack)]
    [InlineData(ItemState.Verified, ItemState.Applied)]
    [InlineData(ItemState.Skipped, ItemState.Prepared)]
    [InlineData(ItemState.Failed, ItemState.Prepared)]
    [InlineData(ItemState.RolledBack, ItemState.Applied)]
    [InlineData(ItemState.NeedsAttention, ItemState.RolledBack)]
    [InlineData(ItemState.Compensating, ItemState.Verified)]
    public void StateMachine_RejectsDisallowedTransitions(ItemState from, ItemState to)
    {
        Assert.False(ItemStateMachine.CanTransition(from, to));
        Assert.Throws<InvalidItemTransitionException>(() => ItemStateMachine.EnsureTransition("i", from, to));
    }

    [Fact]
    public void ItemRun_TransitionTo_ThrowsOnInvalid()
    {
        var run = new ItemRun(RegistryModule.Change("a"));
        Assert.Throws<InvalidItemTransitionException>(() => run.TransitionTo(ItemState.Applied));
        Assert.Equal(ItemState.Planned, run.State);
    }
}
