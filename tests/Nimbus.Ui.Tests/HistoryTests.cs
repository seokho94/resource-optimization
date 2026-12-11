using System.Resources;
using System.Text.Json;
using Nimbus.Core.Contracts;
using Nimbus.Core.History;
using Nimbus.Core.Serialization;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Nimbus.Storage;
using Nimbus.Storage.Sessions;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Localization;
using Nimbus.Ui.Services;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Ui.ViewModels;
using Xunit;
using TargetState = Nimbus.Core.History.StateSnapshot;

namespace Nimbus.Ui.Tests;

/// <summary>S-11: 세션 롤백·부분 롤백·외부 변경 표시와 --revert-all(가짜 모듈·가짜 작업자·임시 이력 폴더).</summary>
public sealed class HistoryTests : IDisposable
{
    private static readonly ResourceManager Resources =
        new("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-hist-" + Guid.NewGuid().ToString("N"));
    private readonly ModuleTestEnvironment _env = new();
    private readonly FakeModule _modA = new("F-A");
    private readonly FakeModule _modB = new("F-B");
    private readonly FakeElevated _elevated = new();
    private readonly HistoryStore _user;
    private readonly HistoryStore _machine;
    private readonly ModuleSessionService _sessions;
    private readonly ModuleSessionService _machineSessions;

    public HistoryTests()
    {
        _user = new HistoryStore(Path.Combine(_root, "user"));
        _machine = new HistoryStore(Path.Combine(_root, "machine"));
        _sessions = new ModuleSessionService(_user, SessionScope.User, Ctx);
        _machineSessions = new ModuleSessionService(_machine, SessionScope.Machine, Ctx);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private MutationContext Ctx(string id)
    {
        _env.SessionId = id;
        return _env.CreateMutationContext();
    }

    /// <summary>대상 값을 담는 가짜 모듈. 롤백은 변경 후 값이 그대로일 때만 되돌린다(충돌 검사).</summary>
    private sealed class FakeModule(string id) : IOptimizationModule
    {
        public Dictionary<string, string> Values { get; } = [];

        public bool FailRollback { get; set; }

        public ModuleDescriptor Descriptor { get; } = new(
            id, "fake." + id, ModuleCategory.Startup, ScopeSupport.User, ElevationRequirement.None,
            RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Elevated, false, false, TimeSpan.FromSeconds(5), 1);

        public static TargetRef Ref(string moduleId, string name) =>
            new() { Type = TargetType.RegistryValue, Hive = "HKCU", Key = @"Software\Fake\" + moduleId, ValueName = name };

        private static TargetState State(string? v) => new() { Exists = v is not null, Data = v };

        public PlannedChange Change(string itemId, string name, ChangeScope scope = ChangeScope.User) =>
            new(itemId, id, "disable", Ref(id, name), State(Values.GetValueOrDefault(name)), State("0"), scope, RiskLevel.Low,
                RollbackKind.Full, Nimbus.Engine.Model.PolicyDecision.Allowed, "fp" + itemId, new Dictionary<string, string>());

        public Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct) => throw new NotSupportedException();

        public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
            Task.FromResult<TargetState?>(State(Values.GetValueOrDefault(target.ValueName!)));

        public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new BackupRecord(change.ExpectedBefore!, [], ctx.Clock.UtcNow, BackupHash.Compute(change.ExpectedBefore!)));

        public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
        {
            Values[change.Target.ValueName!] = change.Desired!.Data!;
            return Task.FromResult(new ApplyOutcome(true, change.Desired, null, 1, 0, 0, false, null));
        }

        public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct) =>
            Task.FromResult(new VerifyOutcome(VerifyStatus.Matched, change.Desired, null));

        public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
        {
            if (FailRollback)
                return Task.FromResult(new RollbackOutcome(RollbackStatus.Failed, null, new ErrorInfo(ErrorCodes.AccessDenied)));

            string key = TargetKeys.Parse(request.Token.TargetKey)!.ValueName!;
            if (Values[key] != request.ExpectedAfter?.Data)
                return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, State(Values[key]), null));

            Values[key] = request.Before.State.Data!;
            return Task.FromResult(new RollbackOutcome(RollbackStatus.RolledBack, request.Before.State, null));
        }
    }

    private sealed class FakeElevated : IElevatedRollbackChannel
    {
        public ElevatedBatchStatus Status { get; set; } = ElevatedBatchStatus.Completed;

        public List<RollbackItemsPayload> Requests { get; } = [];

        public Task<ElevatedBatchResult> RollbackItemsAsync(RollbackItemsPayload payload, CancellationToken ct)
        {
            Requests.Add(payload);
            if (Status != ElevatedBatchStatus.Completed)
                return Task.FromResult(new ElevatedBatchResult(Status, null));
            var response = new IpcResponse
            {
                Seq = 1,
                Ok = true,
                Payload = JsonSerializer.SerializeToElement(
                    new RollbackResultPayload { RollbackSessionId = "r-1", ExternallyChangedItemIds = [] },
                    NimbusJsonContext.Default.RollbackResultPayload),
            };
            return Task.FromResult(new ElevatedBatchResult(ElevatedBatchStatus.Completed, response));
        }
    }

    private StoreHistoryService Service() => new(
        _user, _machine, _sessions,
        id => id switch { "F-A" => _modA, "F-B" => _modB, _ => null },
        () => _env.CreateMutationContext(), _elevated, new EnvTime(_env.Clock));

    private sealed class EnvTime(FixedClock clock) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => clock.UtcNow;
    }

    private async Task ApplyUserAsync(FakeModule module, string sessionId, params string[] names)
    {
        foreach (var n in names)
            module.Values.TryAdd(n, "1");
        var changes = names.Select((n, i) => module.Change($"i-{i + 1}", n)).ToList();
        await _sessions.ApplyAsync(module, changes, null, sessionId, SessionTrigger.Manual, CancellationToken.None);
    }

    [Fact]
    public async Task Load_lists_sessions_newest_first_with_modules_and_item_counts()
    {
        await ApplyUserAsync(_modA, "sess-1", "x", "y");
        _env.Clock.Advance(TimeSpan.FromMinutes(1));
        await ApplyUserAsync(_modB, "sess-2", "z");

        var list = await Service().LoadAsync(CancellationToken.None);

        Assert.Equal(["sess-2", "sess-1"], list.Select(s => s.SessionId).ToArray());
        Assert.Equal(["F-A"], list[1].ModuleIds);
        Assert.Equal(2, list[1].Items.Count);
        Assert.All(list, s => Assert.True(s.CanRollback));
        Assert.All(list.SelectMany(s => s.Items), i => Assert.False(i.ExternallyChanged));
    }

    [Fact]
    public async Task Session_rollback_restores_every_item_and_marks_them_rolled_back()
    {
        await ApplyUserAsync(_modA, "sess-1", "x", "y");
        var vm = new HistoryViewModel(new LocalizationService(Resources, LocalizationService.Korean), Service());
        await vm.LoadAsync(TestContext.Current.CancellationToken);

        await vm.RollbackSessionAsync(vm.Sessions[0], TestContext.Current.CancellationToken);

        Assert.Equal("1", _modA.Values["x"]);
        Assert.Equal("1", _modA.Values["y"]);
        var original = vm.Sessions.Single(s => s.Session.SessionId == "sess-1");
        Assert.All(original.Items, i => Assert.Equal(ItemState.RolledBack, i.Item.State));
        Assert.False(original.CanRollback);
        Assert.Contains(vm.Sessions, s => s.Session.Kind == SessionKind.Rollback);
        Assert.True(vm.HasMessage);
    }

    [Fact]
    public async Task Item_rollback_restores_only_that_item()
    {
        await ApplyUserAsync(_modA, "sess-1", "x", "y");
        var vm = new HistoryViewModel(new LocalizationService(Resources, LocalizationService.Korean), Service());
        await vm.LoadAsync(TestContext.Current.CancellationToken);
        var row = vm.Sessions[0].Items.Single(i => i.Item.ItemId == "i-1");

        await vm.RollbackItemAsync(row, TestContext.Current.CancellationToken);

        Assert.Equal("1", _modA.Values["x"]);
        Assert.Equal("0", _modA.Values["y"]);
        var after = vm.Sessions.Single(s => s.Session.SessionId == "sess-1");
        Assert.Equal(ItemState.RolledBack, after.Items.Single(i => i.Item.ItemId == "i-1").Item.State);
        Assert.Equal(ItemState.Verified, after.Items.Single(i => i.Item.ItemId == "i-2").Item.State);
        Assert.True(after.CanRollback);
    }

    [Fact]
    public async Task Externally_changed_item_is_flagged_and_left_alone_by_session_rollback()
    {
        await ApplyUserAsync(_modA, "sess-1", "x", "y");
        _modA.Values["x"] = "7"; // 앱 밖에서 바뀜
        var vm = new HistoryViewModel(new LocalizationService(Resources, LocalizationService.Korean), Service());
        await vm.LoadAsync(TestContext.Current.CancellationToken);

        var session = vm.Sessions[0];
        var x = session.Items.Single(i => i.Item.ItemId == "i-1");
        var y = session.Items.Single(i => i.Item.ItemId == "i-2");
        Assert.True(x.ExternallyChanged);
        Assert.False(x.CanRollback);
        Assert.NotEmpty(x.ExternalText);
        Assert.False(y.ExternallyChanged);
        Assert.True(session.HasExternalChange);

        await vm.RollbackSessionAsync(session, TestContext.Current.CancellationToken);

        Assert.Equal("7", _modA.Values["x"]);
        Assert.Equal("1", _modA.Values["y"]);
    }

    [Fact]
    public async Task Overwritten_by_a_later_session_is_not_reported_as_external_change()
    {
        await ApplyUserAsync(_modA, "sess-1", "x");
        _env.Clock.Advance(TimeSpan.FromMinutes(1));
        _modA.Values["x"] = "1";
        await ApplyUserAsync(_modA, "sess-2", "x");

        var list = await Service().LoadAsync(CancellationToken.None);

        Assert.All(list.SelectMany(s => s.Items), i => Assert.False(i.ExternallyChanged));
    }

    [Fact]
    public async Task Failed_rollback_is_reported_and_keeps_the_item_rollbackable()
    {
        await ApplyUserAsync(_modA, "sess-1", "x");
        _modA.FailRollback = true;
        var vm = new HistoryViewModel(new LocalizationService(Resources, LocalizationService.Korean), Service());
        await vm.LoadAsync(TestContext.Current.CancellationToken);

        await vm.RollbackSessionAsync(vm.Sessions[0], TestContext.Current.CancellationToken);

        Assert.Contains("1", vm.Message);
        Assert.Equal("0", _modA.Values["x"]);
        Assert.Equal(ItemState.Verified, vm.Sessions.Single(s => s.Session.SessionId == "sess-1").Items[0].Item.State);
    }

    [Fact]
    public async Task Machine_scope_items_go_to_the_elevated_worker()
    {
        _modA.Values["m"] = "1";
        await _machineSessions.ApplyAsync(_modA, [_modA.Change("i-1", "m", ChangeScope.Machine)], null, "sess-m", SessionTrigger.Manual, CancellationToken.None);
        var svc = Service();
        var list = await svc.LoadAsync(CancellationToken.None);
        Assert.True(list.Single().IsMachine);
        Assert.True(list.Single().Items[0].NeedsAdmin);

        var result = await svc.RollbackAsync(list[0], null, CancellationToken.None);

        var request = Assert.Single(_elevated.Requests);
        Assert.Equal("sess-m", request.SessionId);
        Assert.Equal(["i-1"], request.ItemIds);
        Assert.True(result.Succeeded);
        Assert.Equal(1, result.RolledBack);
    }

    [Fact]
    public async Task Declined_elevation_leaves_machine_items_untouched_and_says_so()
    {
        _modA.Values["m"] = "1";
        await _machineSessions.ApplyAsync(_modA, [_modA.Change("i-1", "m", ChangeScope.Machine)], null, "sess-m", SessionTrigger.Manual, CancellationToken.None);
        _elevated.Status = ElevatedBatchStatus.ElevationDeclined;
        var vm = new HistoryViewModel(new LocalizationService(Resources, LocalizationService.Korean), Service());
        await vm.LoadAsync(TestContext.Current.CancellationToken);

        await vm.RollbackSessionAsync(vm.Sessions[0], TestContext.Current.CancellationToken);

        Assert.Equal(Resources.GetString("History_ElevationDeclined", LocalizationService.Korean), vm.Message);
        Assert.True(vm.Sessions[0].CanRollback);
    }

    [Fact]
    public async Task RevertAll_rolls_back_every_rollbackable_session_user_and_machine()
    {
        await ApplyUserAsync(_modA, "sess-1", "x", "y");
        _env.Clock.Advance(TimeSpan.FromMinutes(1));
        await ApplyUserAsync(_modB, "sess-2", "z");
        _modA.Values["m"] = "1";
        await _machineSessions.ApplyAsync(_modA, [_modA.Change("i-1", "m", ChangeScope.Machine)], null, "sess-m", SessionTrigger.Manual, CancellationToken.None);

        int exit = await RevertAllRunner.RunAsync(Service(), CancellationToken.None);

        Assert.Equal(CommandLineOptions.ExitOk, exit);
        Assert.Equal("1", _modA.Values["x"]);
        Assert.Equal("1", _modA.Values["y"]);
        Assert.Equal("1", _modB.Values["z"]);
        Assert.Equal("sess-m", Assert.Single(_elevated.Requests).SessionId);
        var after = await Service().LoadAsync(CancellationToken.None);
        // 시스템 범위 롤백은 가짜 작업자가 요청만 받으므로, 사용자 범위 세션만 이력에 반영된다.
        Assert.DoesNotContain(after, s => s.Kind == SessionKind.Apply && !s.IsMachine && s.CanRollback);
    }

    [Fact]
    public async Task RevertAll_with_nothing_to_revert_succeeds()
    {
        Assert.Equal(CommandLineOptions.ExitOk, await RevertAllRunner.RunAsync(Service(), CancellationToken.None));
        Assert.Empty(_elevated.Requests);
    }

    [Fact]
    public async Task RevertAll_reports_partial_failure_through_the_exit_code()
    {
        await ApplyUserAsync(_modA, "sess-1", "x");
        _modA.FailRollback = true;

        Assert.Equal(CommandLineOptions.ExitPartial, await RevertAllRunner.RunAsync(Service(), CancellationToken.None));
    }

    [Fact]
    public async Task RevertAll_exit_code_is_partial_when_the_service_throws()
    {
        Assert.Equal(CommandLineOptions.ExitPartial, await RevertAllRunner.RunAsync(new ThrowingService(), CancellationToken.None));
    }

    private sealed class ThrowingService : IHistoryService
    {
        public Task<IReadOnlyList<HistorySession>> LoadAsync(CancellationToken ct) => throw new InvalidOperationException();

        public Task<HistoryRollbackResult> RollbackAsync(HistorySession session, IReadOnlyList<string>? itemIds, CancellationToken ct) =>
            throw new InvalidOperationException();

        public Task<HistoryRollbackResult> RevertAllAsync(CancellationToken ct) => throw new InvalidOperationException();
    }

    [Theory]
    [InlineData("--revert-all", true)]
    [InlineData("--REVERT-ALL", true)]
    [InlineData("--other", false)]
    public void CommandLine_recognizes_revert_all(string arg, bool expected) =>
        Assert.Equal(expected, CommandLineOptions.Parse([arg]).RevertAll);

    [Fact]
    public void CommandLine_without_arguments_opens_the_window()
    {
        Assert.False(CommandLineOptions.Parse([]).RevertAll);
    }
}
