// 설계 근거: docs/design/modules.md 3.1절(F-03). Windows 업데이트 다운로드 원본, 배달 최적화 캐시, 구성 요소 저장소 정리.
// 모두 시스템 범위이며 상승 작업자에서만 적용한다. UI 프로세스는 스캔(읽기)까지만 하고, 적용 요청은 호스트·범위가 맞지 않으면 거부한다.
// 대상은 고정 3개(규칙 파일로 바꿀 수 없음). 외부 명령도 고정 열거형(ExternalTool)으로만 실행한다.
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Core.Paths;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Cleanup;

/// <summary>F-03 시간 제한과 서비스 대기 설정. 시험에서 짧게 바꾼다.</summary>
internal sealed record UpdateCacheOptions(
    TimeSpan ServiceStopTimeout, TimeSpan ServicePollInterval, TimeSpan DeliveryOptimizationTimeout,
    TimeSpan DismAnalyzeTimeout, TimeSpan DismCleanupTimeout)
{
    public static readonly UpdateCacheOptions Default = new(
        TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(250), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30));
}

[Module("F-03", "cleanup.update", ModuleCategory.Cleanup, ElevationRequirement.Required, RiskLevel.Medium, RollbackKind.None, 120,
    Scopes = ScopeSupport.Machine, AllowedHosts = HostKind.Ui | HostKind.Elevated, Schedulable = false, LockedOnManagedPc = true)]
public sealed class UpdateCacheModule : IOptimizationModule
{
    public const string CleanDownloadOperation = "CleanUpdateDownload";
    public const string CleanDeliveryOptimizationOperation = "CleanDeliveryOptimization";
    public const string StartComponentCleanupOperation = "StartComponentCleanup";

    public const string DownloadId = "update.download";
    public const string DeliveryOptimizationId = "update.deliveryoptimization";
    public const string ComponentStoreId = "update.componentstore";

    public const string RebootPendingBadge = "RebootPending";
    public const string SkippedRebootPending = "Skipped.RebootPending";
    public const string StillRunningDetail = "StillRunningInBackground";
    public const string ServiceStopFailedDetail = "ServiceStopFailed";
    public const string ServiceRestartFailedDetail = "ServiceRestartFailed";
    public const string RecoveryFlagFailedDetail = "RecoveryFlagFailed";

    /// <summary>업데이트 다운로드를 지우는 동안 멈추는 서비스(시작 유형은 바꾸지 않는다).</summary>
    internal static readonly string[] Services = ["wuauserv", "bits"];

    private const string HiveLocalMachine = "HKLM";
    private const string View64 = "64";
    private const string RebootRequiredKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired";
    private const string RebootPendingKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending";
    private const int ExitRebootRequired = 3010;

    private static readonly RuleFilters AllFiles = new(0, MaxDepth: 16);

    private readonly UpdateCacheOptions _options;

    public UpdateCacheModule() : this(UpdateCacheOptions.Default)
    {
    }

    internal UpdateCacheModule(UpdateCacheOptions options) => _options = options;

    public ModuleDescriptor Descriptor { get; } = new(
        "F-03", "cleanup.update", ModuleCategory.Cleanup, ScopeSupport.Machine, ElevationRequirement.Required,
        RiskLevel.Medium, RollbackKind.None, HostKind.Ui | HostKind.Elevated, false, true,
        ModuleDescriptor.DefaultScanTimeout, 120);

    // ---- 대상 ----

    private sealed record Command(string Id, string Operation, string Key, ResourceKey Name, string Literal, RiskLevel Risk, bool DefaultSelected);

    private static readonly Command[] Commands =
    [
        new(DeliveryOptimizationId, CleanDeliveryOptimizationOperation, "DeliveryOptimization", new ResourceKey("cleanup.rule.update.deliveryoptimization"),
            "Delivery Optimization cache", RiskLevel.Low, true),
        new(ComponentStoreId, StartComponentCleanupOperation, "ComponentStore", new ResourceKey("cleanup.rule.update.componentstore"),
            "Component store cleanup", RiskLevel.Medium, false),
    ];

    private static TargetRef DownloadRef { get; } = new() { Type = TargetType.FileSet, Key = nameof(AllowedRootId.UpdateDownload), ValueName = DownloadId };

    private static TargetRef RefOf(Command c) => new() { Type = TargetType.SystemParameter, Key = c.Key, ValueName = c.Id };

    private static CleanupTarget DownloadTarget() => new(
        DownloadId, AllowedRootId.UpdateDownload, DownloadRef, new ResourceKey("cleanup.rule.update.download"), "Windows Update download cache",
        DownloadId, RiskLevel.Low, true, [], [],
        (all, now, _) => RuleTargets.Collect(AllFiles, [[]], all, now, false))
    {
        Scope = ChangeScope.Machine,
    };

    // ---- Scan ----

    public async Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var items = new List<ScanItem>();
        var issues = new List<ScanIssue>();
        var rebootPending = IsRebootPending(ctx.Registry);
        string[] badges = rebootPending ? [RebootPendingBadge, FileCleanupModuleBase.IrreversibleBadge] : [FileCleanupModuleBase.IrreversibleBadge];

        var download = DownloadTarget();
        var skipped = 0;
        try
        {
            var listings = new RootListings(ctx.Files);
            var selection = download.Select(await listings.GetAsync(download.Root, ct), ctx.Clock.UtcNow, new Dictionary<string, string>());
            skipped = selection.SkippedReparsePoints;
            var bytes = selection.Candidates.Sum(c => c.Entry.Size);
            items.Add(Item(download, download.Risk, download.DefaultSelected && !rebootPending, Counts(selection.Candidates.Count, bytes), bytes,
                selection.Candidates.Count, badges, $"{download.TargetId}|{selection.Candidates.Count}|{bytes}"));
        }
        catch (Exception ex) when (ctx.Host != HostKind.Elevated && ex is UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            issues.Add(new ScanIssue(ErrorCodes.AccessDenied, new ResourceKey("cleanup.issue.elevatedOnly"), download.TargetId));
            items.Add(Item(download, download.Risk, download.DefaultSelected && !rebootPending, null, null, null, badges, $"{download.TargetId}|unknown"));
        }

        foreach (var command in Commands)
        {
            // DO 캐시는 크기를 알 수 없고, 구성 요소 저장소는 분석을 적용 때 실행한다(스캔에서 DISM을 돌리지 않는다).
            items.Add(new ScanItem(
                command.Id, RefOf(command), command.Name, command.Literal, command.Id, ChangeScope.Machine, command.Risk, RollbackKind.None,
                command.DefaultSelected && !rebootPending, null, null, null, null, badges, Hash($"{command.Id}|{rebootPending}")));
        }

        return new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild, ctx.Definitions.Version,
            issues.Count == 0 ? ScanStatus.Completed : ScanStatus.Partial, items, new ScanCoverage(skipped, ctx.Host == HostKind.Elevated, null), issues);
    }

    private static ScanItem Item(CleanupTarget t, RiskLevel risk, bool selected, TargetState? current, long? bytes, int? count, IReadOnlyList<string> badges, string fingerprint) =>
        new(t.TargetId, t.Ref, t.NameKey, t.NameLiteral, t.DescriptionId, ChangeScope.Machine, risk, RollbackKind.None, selected,
            current, current is null ? null : Counts(0, 0), bytes, count, badges, Hash(fingerprint));

    private static bool IsRebootPending(IRegistryReader registry) =>
        registry.KeyExists(HiveLocalMachine, View64, RebootRequiredKey) || registry.KeyExists(HiveLocalMachine, View64, RebootPendingKey);

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        long estimated = 0;
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            var operation = OperationOf(item.TargetId);
            if (operation is null)
            {
                continue;
            }

            if (item.Badges.Contains(RebootPendingBadge))
            {
                excluded.Add(new ExcludedItem(item.TargetId, SkippedRebootPending));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, ChangeScope.Machine, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            estimated += item.EstimatedBytes ?? 0;
            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, operation, item.Target, item.Current, item.Proposed,
                ChangeScope.Machine, item.Risk, RollbackKind.None, verdict.Decision, item.Fingerprint, new Dictionary<string, string>()));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            changes.Count > 0, RestorePointRequirement.None, estimated, scan.DefinitionsVersion));
    }

    private static string? OperationOf(string targetId) => targetId switch
    {
        DownloadId => CleanDownloadOperation,
        DeliveryOptimizationId => CleanDeliveryOptimizationOperation,
        ComponentStoreId => StartComponentCleanupOperation,
        _ => null,
    };

    // ---- 상태 읽기 ----

    public async Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct)
    {
        if (target != DownloadRef)
        {
            return null;
        }

        var download = DownloadTarget();
        var selection = download.Select(await new RootListings(ctx.Files).GetAsync(download.Root, ct), ctx.Clock.UtcNow, new Dictionary<string, string>());
        return Counts(selection.Candidates.Count, selection.Candidates.Sum(c => c.Entry.Size));
    }

    // ---- Capture / Apply / Verify / Rollback ----

    public async Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!IsPermitted(change, ctx))
        {
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);
        }

        var state = await ReadStateAsync(change.Target, ctx, ct) ?? new TargetState { Exists = true };
        return new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state));
    }

    public async Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!IsPermitted(change, ctx))
        {
            return Failed(ErrorCodes.NotPermittedInHost);
        }

        // 스캔 이후에 재부팅 대기가 생겼으면 건드리지 않는다.
        if (IsRebootPending(ctx.Registry))
        {
            return Failed(ErrorCodes.Precondition, RebootPendingBadge);
        }

        return change.Operation switch
        {
            CleanDownloadOperation => await CleanDownloadAsync(ctx, ct),
            CleanDeliveryOptimizationOperation => await RunToolAsync(ctx, ExternalTool.DeliveryOptimizationClear, _options.DeliveryOptimizationTimeout, ct),
            _ => await CleanComponentStoreAsync(ctx, ct),
        };
    }

    /// <summary>호스트·범위·모듈·작업·대상 참조가 모두 이 모듈이 만든 고정 대상과 일치할 때만 허용한다.</summary>
    private bool IsPermitted(PlannedChange change, MutationContext ctx)
    {
        if (change.ModuleId != Descriptor.Id || change.Scope != ChangeScope.Machine || ctx.Scope != ChangeScope.Machine || ctx.Host != HostKind.Elevated)
        {
            return false;
        }

        return change.Target == DownloadRef
            ? change.Operation == CleanDownloadOperation
            : Commands.Any(c => change.Target == RefOf(c) && change.Operation == c.Operation);
    }

    /// <summary>
    /// 서비스 중지 → 삭제 → 재시작. 중지하기 전에 복구 플래그를 먼저 쓰고(쓰지 못하면 서비스를 건드리지 않는다),
    /// 어떤 경로로 끝나든(실패·예외·취소) 원래 실행 중이던 서비스는 finally에서 다시 시작한다. 시작 유형은 바꾸지 않는다.
    /// </summary>
    private async Task<ApplyOutcome> CleanDownloadAsync(MutationContext ctx, CancellationToken ct)
    {
        var running = Services.Where(name => ctx.Services.QueryConfig(name)?.IsRunning == true).ToArray();
        var flagName = $"pending-{ctx.SessionId}.json";
        if (running.Length > 0)
        {
            try
            {
                ctx.RecoveryFlags.Write(flagName, FlagContent(ctx.SessionId, running));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ctx.Log.Write(LogLevel.Error, "cleanup.update.flagFailed", ex.GetType().Name);
                return Failed(ErrorCodes.JournalWrite, RecoveryFlagFailedDetail);
            }
        }

        var restartFailed = false;
        ApplyOutcome outcome;
        try
        {
            var stopError = await StopAsync(running, ctx, ct);
            if (stopError is not null)
            {
                return new ApplyOutcome(false, null, null, 0, 0, 0, false, stopError); // finally가 재시작한다.
            }

            var download = DownloadTarget();
            var listings = new RootListings(ctx.Files);
            var selection = download.Select(await listings.GetAsync(download.Root, ct), ctx.Clock.UtcNow, new Dictionary<string, string>());
            outcome = FileCleanupModuleBase.DeleteCandidates(download, selection, ctx, ct);
        }
        finally
        {
            restartFailed = !Restart(running, ctx);
            if (running.Length > 0 && !restartFailed)
            {
                TryDeleteFlag(ctx, flagName);
            }
        }

        // 서비스를 되돌리지 못했으면 플래그를 남겨 다음 실행의 복구 처리가 이어받게 하고, 실패로 알린다.
        return restartFailed ? outcome with { Success = false, Error = new ErrorInfo(ErrorCodes.Precondition, DetailCode: ServiceRestartFailedDetail) } : outcome;
    }

    private async Task<ErrorInfo?> StopAsync(string[] running, MutationContext ctx, CancellationToken ct)
    {
        foreach (var name in running)
        {
            try
            {
                ctx.ServiceController.Stop(name);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ctx.Log.Write(LogLevel.Warning, "cleanup.update.stopFailed", ex.GetType().Name);
                return new ErrorInfo(ErrorCodes.AccessDenied, DetailCode: ServiceStopFailedDetail);
            }

            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            while (ctx.Services.QueryConfig(name)?.IsRunning == true)
            {
                if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= _options.ServiceStopTimeout)
                {
                    ctx.Log.Write(LogLevel.Warning, "cleanup.update.stopTimeout", name);
                    return new ErrorInfo(ErrorCodes.Timeout, DetailCode: ServiceStopFailedDetail);
                }

                await Task.Delay(_options.ServicePollInterval, ct);
            }
        }

        return null;
    }

    /// <summary>원래 실행 중이던 서비스 중 지금 멈춰 있는 것만 시작한다. 하나라도 못 시작하면 false. 예외를 밖으로 내보내지 않는다.</summary>
    private static bool Restart(string[] running, MutationContext ctx)
    {
        var ok = true;
        foreach (var name in running)
        {
            try
            {
                if (ctx.Services.QueryConfig(name)?.IsRunning != true)
                {
                    ctx.ServiceController.Start(name);
                }
            }
            catch (Exception ex)
            {
                ok = false;
                ctx.Log.Write(LogLevel.Error, "cleanup.update.restartFailed", $"{name}:{ex.GetType().Name}");
            }
        }

        return ok;
    }

    private static void TryDeleteFlag(MutationContext ctx, string flagName)
    {
        try
        {
            ctx.RecoveryFlags.Delete(flagName);
        }
        catch (Exception ex)
        {
            ctx.Log.Write(LogLevel.Warning, "cleanup.update.flagDeleteFailed", ex.GetType().Name);
        }
    }

    private static string FlagContent(string sessionId, string[] running) =>
        $"{{\"sessionId\":\"{JsonEncode(sessionId)}\",\"restartServices\":[{string.Join(',', running.Select(n => $"\"{JsonEncode(n)}\""))}]}}";

    private static string JsonEncode(string s) => System.Text.Json.JsonEncodedText.Encode(s).ToString();

    private async Task<ApplyOutcome> RunToolAsync(MutationContext ctx, ExternalTool tool, TimeSpan timeout, CancellationToken ct)
    {
        var (result, error) = await TryRunAsync(ctx, tool, timeout, ct);
        if (error is not null)
        {
            return new ApplyOutcome(false, null, null, 0, 0, 0, false, error);
        }

        return result!.ExitCode == 0 || result.ExitCode == ExitRebootRequired
            ? new ApplyOutcome(true, null, null, 1, 0, 0, result.ExitCode == ExitRebootRequired, null)
            : Failed(ErrorCodes.ExternalTool, $"ExitCode.{result.ExitCode}");
    }

    private static async Task<(ToolRunResult? Result, ErrorInfo? Error)> TryRunAsync(MutationContext ctx, ExternalTool tool, TimeSpan timeout, CancellationToken ct)
    {
        ToolRunResult result;
        try
        {
            result = await ctx.ToolRunner.RunAsync(tool, timeout, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ctx.Log.Write(LogLevel.Error, "cleanup.update.toolStartFailed", $"{tool}:{ex.GetType().Name}");
            return (null, new ErrorInfo(ErrorCodes.ExternalTool, DetailCode: "StartFailed"));
        }

        // 제한 시간이 지나면 성공으로 치지 않는다. 기다리기를 멈추고 '실패'로 알린다(도구가 아직 돌고 있을 수 있음).
        return result.TimedOut
            ? (null, new ErrorInfo(ErrorCodes.Timeout, DetailCode: StillRunningDetail))
            : (result, null);
    }

    /// <summary>분석(읽기 전용) → 권장일 때만 정리. 제한 시간 안에 끝나지 않으면 실패로 보고하되 DISM은 강제 종료하지 않는다.</summary>
    private async Task<ApplyOutcome> CleanComponentStoreAsync(MutationContext ctx, CancellationToken ct)
    {
        ctx.Progress.Report(new ScanProgress(Descriptor.Id, 0, 2, new ResourceKey("cleanup.progress.analyzeComponentStore")));
        var (analysis, analyzeError) = await TryRunAsync(ctx, ExternalTool.DismAnalyzeComponentStore, _options.DismAnalyzeTimeout, ct);
        if (analyzeError is not null)
        {
            return new ApplyOutcome(false, null, null, 0, 0, 0, false, analyzeError);
        }

        if (analysis!.ExitCode != 0)
        {
            return Failed(ErrorCodes.ExternalTool, $"ExitCode.{analysis.ExitCode}");
        }

        if (!CleanupRecommended(analysis.Output))
        {
            ctx.Log.Write(LogLevel.Information, "cleanup.update.componentStore.notRecommended");
            return new ApplyOutcome(true, null, null, 0, 0, 0, false, null);
        }

        ctx.Progress.Report(new ScanProgress(Descriptor.Id, 1, 2, new ResourceKey("cleanup.progress.cleanComponentStore")));
        return await RunToolAsync(ctx, ExternalTool.DismStartComponentCleanup, _options.DismCleanupTimeout, ct);
    }

    internal static bool CleanupRecommended(string output)
    {
        foreach (var line in output.Split('\n'))
        {
            var colon = line.IndexOf(':');
            if (colon > 0 && line[..colon].Trim().Equals("Component Store Cleanup Recommended", StringComparison.OrdinalIgnoreCase))
            {
                return line[(colon + 1)..].Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    public async Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!IsPermitted(change, ctx))
        {
            return new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost);
        }

        if (change.Target != DownloadRef)
        {
            return new VerifyOutcome(VerifyStatus.Matched, null, null); // 명령형은 종료 코드로 이미 확인했다.
        }

        var observed = await ReadStateAsync(change.Target, ctx, ct);
        var matched = observed!.FileCount == 0 || observed.FileCount < (before.State.FileCount ?? long.MaxValue);
        return new VerifyOutcome(matched ? VerifyStatus.Matched : VerifyStatus.Mismatch, observed, null);
    }

    /// <summary>삭제형·명령형은 되돌릴 수 없다. 상태를 읽지도 않는다.</summary>
    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) =>
        Task.FromResult(new RollbackOutcome(RollbackStatus.NotRollbackable, null, null));

    // ---- 도우미 ----

    private static TargetState Counts(long count, long bytes) => new() { FileCount = count, TotalBytes = bytes };

    private static ApplyOutcome Failed(string code, string? detail = null) => new(false, null, null, 0, 0, 0, false, new ErrorInfo(code, DetailCode: detail));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
