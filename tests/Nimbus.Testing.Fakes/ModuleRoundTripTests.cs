using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;
using Xunit;

namespace Nimbus.Testing.Fakes;

/// <summary>
/// 모듈 왕복 테스트 템플릿(RO-27). 모듈 테스트 클래스가 상속해 <see cref="CreateModule"/>과 <see cref="Seed"/>만 채운다.
/// 검사 순서: Scan → Plan → Capture → Apply → Verify → Rollback 후 원상태 비교.
/// 모듈 쪽 계약(M-1 Scan 쓰기 금지, M-3 Apply 멱등, Capture 무변경)도 함께 확인한다.
/// </summary>
public abstract class ModuleRoundTripTests<TModule> where TModule : IOptimizationModule
{
    protected abstract TModule CreateModule();

    /// <summary>모듈이 변경할 초기 상태를 페이크에 심는다.</summary>
    protected abstract void Seed(ModuleTestEnvironment env);

    /// <summary>Plan에 넘길 선택. 기본값은 기본 선택된 항목 전부.</summary>
    protected virtual Selection CreateSelection(ScanResult scan) =>
        new(scan.Items.Where(i => i.DefaultSelected).Select(i => i.TargetId).ToArray(),
            new Dictionary<string, string>(), SelectionSource.Manual);

    /// <summary>왕복 후에도 달라질 수 있는 값(예: 시각 기반 상태)을 걸러야 하면 재정의한다.</summary>
    protected virtual IReadOnlyList<string> NormalizeSnapshot(IReadOnlyList<string> snapshot) => snapshot;

    private (TModule Module, ModuleTestEnvironment Env) Arrange()
    {
        var env = new ModuleTestEnvironment();
        Seed(env);
        env.Faults.Reset();
        env.Files.WriteLog.Clear();
        env.Registry.WriteLog.Clear();
        env.SystemParameters.WriteLog.Clear();
        env.Power.WriteLog.Clear();
        env.Power.CallLog.Clear();
        return (CreateModule(), env);
    }

    [Fact]
    public void Descriptor_IsValid()
    {
        var module = CreateModule();
        Assert.Null(module.Descriptor.Validate());
    }

    [Fact]
    public async Task Scan_And_ReadState_DoNotWrite()
    {
        var (module, env) = Arrange();
        var before = NormalizeSnapshot(env.Snapshot());
        var ctx = env.CreateScanContext();

        var scan = await module.ScanAsync(ctx, CancellationToken.None);
        foreach (var item in scan.Items) await module.ReadStateAsync(item.Target, ctx, CancellationToken.None);

        Assert.Equal(0, env.WriteCount);
        Assert.Equal(before, NormalizeSnapshot(env.Snapshot()));
    }

    [Fact]
    public async Task Capture_Apply_Verify_Rollback_RestoresOriginalState()
    {
        var (module, env) = Arrange();
        var original = NormalizeSnapshot(env.Snapshot());
        var scanCtx = env.CreateScanContext();
        var mutCtx = env.CreateMutationContext();
        var ct = CancellationToken.None;

        var scan = await module.ScanAsync(scanCtx, ct);
        Assert.Equal(ScanStatus.Completed, scan.Status);
        var plan = await module.PreviewAsync(scan, CreateSelection(scan), env.CreatePreviewContext(), ct);
        Assert.NotEmpty(plan.Changes);

        // Capture는 상태를 바꾸지 않는다.
        var backups = new List<(PlannedChange Change, BackupRecord Before)>();
        foreach (var change in plan.Changes)
        {
            backups.Add((change, await module.CaptureAsync(change, mutCtx, ct)));
            Assert.Equal(original, NormalizeSnapshot(env.Snapshot()));
        }

        // Apply: 성공, 상태 변경, 멱등.
        foreach (var (change, _) in backups)
        {
            var applied = await module.ApplyAsync(change, mutCtx, ct);
            Assert.True(applied.Success, $"Apply 실패: {applied.Error?.Code}");
        }
        Assert.NotEqual(original, NormalizeSnapshot(env.Snapshot()));
        var afterApply = NormalizeSnapshot(env.Snapshot());
        foreach (var (change, _) in backups)
            Assert.True((await module.ApplyAsync(change, mutCtx, ct)).Success, "Apply는 멱등이어야 한다(M-3).");
        Assert.Equal(afterApply, NormalizeSnapshot(env.Snapshot()));

        // Verify.
        var observed = new Dictionary<string, TargetState?>();
        foreach (var (change, before) in backups)
        {
            var verified = await module.VerifyAsync(change, before, mutCtx, ct);
            Assert.Equal(VerifyStatus.Matched, verified.Status);
            observed[change.ItemId] = verified.Observed;
        }

        // Rollback은 적용의 역순으로 한다. 끝나면 처음과 같아야 한다.
        foreach (var (change, before) in Enumerable.Reverse(backups))
        {
            var token = new RollbackToken(env.SessionId, change.ItemId, module.Id, change.Scope, TargetKeys.Of(change.Target),
                before.Sha256, change.Rollback, env.Clock.UtcNow);
            var request = new RollbackRequest(token, before, observed[change.ItemId], ConflictResolution.StopOnConflict, "rb-1");
            var rb = await module.RollbackAsync(request, mutCtx, ct);
            Assert.Contains(rb.Status, new[] { RollbackStatus.RolledBack, RollbackStatus.AlreadyAtBefore });
        }

        Assert.Equal(original, NormalizeSnapshot(env.Snapshot()));
        foreach (var item in scan.Items)
        {
            var state = await module.ReadStateAsync(item.Target, scanCtx, ct);
            Assert.Equal(item.Current?.Exists, state?.Exists);
        }
    }
}
