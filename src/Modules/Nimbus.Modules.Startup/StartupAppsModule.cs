// 설계 근거: docs/design/modules.md 3.2절(F-06). Run 키 항목의 사용/사용 안 함 상태를 StartupApproved 값으로 바꾼다.
// Run 키 자체는 건드리지 않는다. 변경하는 값은 StartupApproved\Run(또는 Run32) 아래 이름이 같은 REG_BINARY 12바이트뿐이다.
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.Startup;

[Module("F-06", "startup.approved", ModuleCategory.Startup, ElevationRequirement.Partial, RiskLevel.Low, RollbackKind.Full, 300,
    LockedOnManagedPc = true)]
public sealed class StartupAppsModule : IOptimizationModule
{
    public const string DisableOperation = "DisableStartup";
    private const string RegBinary = "REG_BINARY";
    private const int ApprovedLength = 12;

    public ModuleDescriptor Descriptor { get; } = new(
        "F-06", "startup.approved", ModuleCategory.Startup, ScopeSupport.Both, ElevationRequirement.Partial,
        RiskLevel.Low, RollbackKind.Full, HostKind.Ui | HostKind.Elevated, false, true,
        ModuleDescriptor.DefaultScanTimeout, 300);

    // ---- Scan ----

    public async Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var items = new List<ScanItem>();
        var issues = new List<ScanIssue>();
        var delays = StartupInfo.LoadStartupDelays(ctx);
        foreach (var loc in StartupLocation.All)
        {
            ct.ThrowIfCancellationRequested();
            List<(string Name, string? Path, string Basis)> entries;
            try
            {
                entries = loc.Source == StartupSource.Run ? ReadRunEntries(ctx, loc) : await ReadFolderEntriesAsync(ctx, loc, ct);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or IOException)
            {
                issues.Add(new ScanIssue("E_ACCESS_DENIED", new ResourceKey("startup.issue.accessDenied"), loc.Id));
                continue;
            }
            catch (NotSupportedException)
            {
                // 이 호스트에 파일 열거 구현이 없다. 해당 위치만 건너뛰고 부분 결과로 보고한다.
                issues.Add(new ScanIssue("E_UNSUPPORTED", new ResourceKey("startup.issue.unsupported"), loc.Id));
                continue;
            }

            foreach (var (name, path, basis) in entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (name.Contains('|'))
                {
                    // 대상 키 형식과 충돌하므로 다루지 않는다.
                    issues.Add(new ScanIssue("E_UNSUPPORTED_NAME", new ResourceKey("startup.issue.unsupportedName"), $"{loc.Id}:{name}"));
                    continue;
                }

                var approved = ReadApproved(ctx.Registry, loc, name);
                var disabled = IsDisabled(approved);
                items.Add(new ScanItem(
                    TargetId: $"{loc.Id}:{name}",
                    Target: TargetFor(loc, name),
                    DisplayNameKey: new ResourceKey("startup.item"),
                    DisplayNameLiteral: name,
                    DescriptionId: null,
                    Scope: loc.Scope,
                    Risk: RiskLevel.Low,
                    Rollback: RollbackKind.Full,
                    DefaultSelected: false,
                    Current: approved,
                    Proposed: disabled ? null : State(DisabledBytes(default)),
                    EstimatedBytes: null,
                    ItemCount: 1,
                    Badges: disabled ? ["disabled"] : [],
                    Fingerprint: Hash($"{loc.Id}|{name}|{basis}|{approved.Data}"),
                    Details: StartupInfo.BuildDetails(ctx, loc.Id, path, delays)));
            }
        }

        ReadPackagedTasks(ctx, items, issues, delays);

        return new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, issues.Count == 0 ? ScanStatus.Completed : ScanStatus.Partial, items,
            new ScanCoverage(0, ctx.Host == HostKind.Elevated, null), issues);
    }

    /// <summary>Run 키 값 목록. 변경 감지용 근거는 값 바이트의 base64이다.</summary>
    private static List<(string Name, string? Path, string Basis)> ReadRunEntries(ScanContext ctx, StartupLocation loc)
    {
        var list = new List<(string, string?, string)>();
        foreach (var name in ctx.Registry.GetValueNames(loc.Hive, StartupLocation.View, loc.RunKey))
        {
            var run = ctx.Registry.GetValue(loc.Hive, StartupLocation.View, loc.RunKey, name);
            var command = run.Bytes is null ? "" : System.Text.Encoding.Unicode.GetString(run.Bytes).TrimEnd('\0');
            if (run.Kind == "REG_EXPAND_SZ") command = Environment.ExpandEnvironmentVariables(command);
            list.Add((name, StartupInfo.ExecutablePath(command), run.Bytes is null ? "" : Convert.ToBase64String(run.Bytes)));
        }

        return list;
    }

    /// <summary>시작 폴더 파일 목록(바로 아래 파일만, desktop.ini·재분석 지점 제외). .lnk 대상은 해석하지 않아 경로를 알 수 없다.</summary>
    private static async Task<List<(string Name, string? Path, string Basis)>> ReadFolderEntriesAsync(ScanContext ctx, StartupLocation loc, CancellationToken ct)
    {
        var list = new List<(string, string?, string)>();
        var root = ctx.Files.ResolveRootPath(loc.FolderRoot!);
        await foreach (var entry in ctx.Files.EnumerateAsync(loc.FolderRoot!, ct))
        {
            if (entry.IsReparsePoint || entry.RelativePath.Contains('\\') || entry.RelativePath.Contains('/')
                || string.Equals(entry.RelativePath, "desktop.ini", StringComparison.OrdinalIgnoreCase))
                continue;

            var isLink = entry.RelativePath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);
            var path = root is null || isLink ? null : root.TrimEnd('\\') + "\\" + entry.RelativePath;
            list.Add((entry.RelativePath, path, $"{entry.Size}:{entry.LastWriteUtc.Ticks}"));
        }

        return list;
    }

    /// <summary>패키지 앱 StartupTask. [가정] 비공개 State 값이라 표시 전용이며 변경하지 않는다(설정 앱 안내).</summary>
    private static void ReadPackagedTasks(ScanContext ctx, List<ScanItem> items, List<ScanIssue> issues, IReadOnlyDictionary<string, long> delays)
    {
        try
        {
            foreach (var family in ctx.Registry.GetSubKeyNames("HKCU", StartupLocation.View, StartupLocation.PackagedRoot).Order(StringComparer.OrdinalIgnoreCase))
            {
                foreach (var task in ctx.Registry.GetSubKeyNames("HKCU", StartupLocation.View, $@"{StartupLocation.PackagedRoot}\{family}").Order(StringComparer.OrdinalIgnoreCase))
                {
                    var key = $@"{StartupLocation.PackagedRoot}\{family}\{task}";
                    var state = ctx.Registry.GetValue("HKCU", StartupLocation.View, key, "State");
                    if (!state.Exists || state.Kind != "REG_DWORD" || state.Bytes is not { Length: >= 4 }) continue;

                    // 0 = 사용 안 함, 1 = 사용자가 끔, 3 = 정책으로 끔, 2·4 = 사용.
                    var disabled = BitConverter.ToInt32(state.Bytes) is 0 or 1 or 3;
                    var details = StartupInfo.BuildDetails(ctx, StartupLocation.PackagedLocationId, null, delays);
                    details["package"] = family;
                    items.Add(new ScanItem(
                        TargetId: $"{StartupLocation.PackagedLocationId}:{family}/{task}",
                        Target: new TargetRef { Type = TargetType.RegistryValue, Hive = "HKCU", View = StartupLocation.View, Key = key, ValueName = "State" },
                        DisplayNameKey: new ResourceKey("startup.item"),
                        DisplayNameLiteral: $"{family}/{task}",
                        DescriptionId: null,
                        Scope: ChangeScope.User,
                        Risk: RiskLevel.Low,
                        Rollback: RollbackKind.None,
                        DefaultSelected: false,
                        Current: State(state),
                        Proposed: null,
                        EstimatedBytes: null,
                        ItemCount: 1,
                        Badges: disabled ? ["disabled", "settingsOnly"] : ["settingsOnly"],
                        Fingerprint: Hash($"{StartupLocation.PackagedLocationId}|{family}|{task}|{Convert.ToBase64String(state.Bytes)}"),
                        Details: details));
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception or IOException)
        {
            issues.Add(new ScanIssue("E_ACCESS_DENIED", new ResourceKey("startup.issue.accessDenied"), StartupLocation.PackagedLocationId));
        }
    }

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            if (item.Badges.Contains("settingsOnly"))
            {
                // 표시 전용 항목(StartupTask): 변경은 설정 앱(ms-settings:startupapps)에서 한다.
                excluded.Add(new ExcludedItem(item.TargetId, "F06.DisplayOnly"));
                continue;
            }

            if (ctx.Policy.ManagedPc.IsManaged)
            {
                excluded.Add(new ExcludedItem(item.TargetId, "C8.ManagedPc"));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, DisableOperation, item.Target, item.Current, item.Proposed,
                item.Scope, item.Risk, item.Rollback, verdict.Decision, item.Fingerprint, new Dictionary<string, string>()));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            changes.Any(c => c.Scope == ChangeScope.Machine), RestorePointRequirement.Attempt, 0, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기 ----

    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) =>
        Task.FromResult(TryResolve(target, out var loc, out var name) ? ReadApproved(ctx.Registry, loc!, name!) : (TargetState?)null);

    // ---- Capture / Apply / Verify / Rollback ----

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolveForHost(change.Target, change.Scope, ctx, out var loc, out var name, out _))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = ReadApproved(ctx.Registry, loc!, name!);
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    public async Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolveForHost(change.Target, change.Scope, ctx, out var loc, out var name, out var error))
            return Failed(error!);

        // Run 값(또는 시작 폴더 파일)이 없어졌으면 대상이 사라진 것이다.
        if (!await SourceExistsAsync(ctx, loc!, name!, ct))
            return Failed(new ErrorInfo(ErrorCodes.TargetGone));

        var current = ReadApproved(ctx.Registry, loc!, name!);
        if (IsDisabled(current))
            return new ApplyOutcome(true, current, null, 0, 1, 0, false, null); // M-3: 멱등

        if (change.ExpectedBefore is not null && current != change.ExpectedBefore)
            return Failed(new ErrorInfo(ErrorCodes.TargetChanged));

        var bytes = DisabledBytes(ctx.Clock.UtcNow);
        try
        {
            ctx.RegistryWriter.SetValue(loc!.Hive, StartupLocation.View, loc.ApprovedKey, name!, RegBinary, bytes);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Failed(new ErrorInfo(ErrorCodes.AccessDenied));
        }

        return new ApplyOutcome(true, State(bytes), null, 1, 0, 0, false, null);
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!TryResolve(change.Target, out var loc, out var name))
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        var now = ReadApproved(ctx.Registry, loc!, name!);
        return Task.FromResult(new VerifyOutcome(IsDisabled(now) ? VerifyStatus.Matched : VerifyStatus.Mismatch, now, null));
    }

    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct)
    {
        var token = request.Token;
        var target = TargetKeys.Parse(token.TargetKey);
        if (token.ModuleId != Descriptor.Id || target is null
            || !TryResolveForHost(target, token.Scope, ctx, out var loc, out var name, out _))
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.TokenMismatch)));

        // M-8: 호스트가 자기 저장소에서 읽은 변경 전 값과 토큰의 해시가 맞아야 한다.
        if (token.BeforeSha256 != BackupHash.Compute(request.Before.State))
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.TokenMismatch)));

        var current = ReadApproved(ctx.Registry, loc!, name!);
        if (current == request.Before.State)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.AlreadyAtBefore, current, null));

        if (request.Conflict == ConflictResolution.StopOnConflict && request.ExpectedAfter is not null && current != request.ExpectedAfter)
            return Task.FromResult(new RollbackOutcome(RollbackStatus.Conflict, current, null));

        try
        {
            if (request.Before.State.Exists == true)
                ctx.RegistryWriter.SetValue(loc!.Hive, StartupLocation.View, loc.ApprovedKey, name!,
                    request.Before.State.Kind ?? RegBinary, Convert.FromBase64String(request.Before.State.Data ?? ""));
            else
                ctx.RegistryWriter.DeleteValue(loc!.Hive, StartupLocation.View, loc.ApprovedKey, name!);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(RollbackFailed(new ErrorInfo(ErrorCodes.AccessDenied)));
        }

        var after = ReadApproved(ctx.Registry, loc, name!);
        return Task.FromResult(after == request.Before.State
            ? new RollbackOutcome(RollbackStatus.RolledBack, after, null)
            : new RollbackOutcome(RollbackStatus.Failed, after, new ErrorInfo(ErrorCodes.TargetChanged)));
    }

    private static async Task<bool> SourceExistsAsync(MutationContext ctx, StartupLocation loc, string name, CancellationToken ct)
    {
        if (loc.Source == StartupSource.Run)
            return ctx.Registry.GetValue(loc.Hive, StartupLocation.View, loc.RunKey, name).Exists;

        await foreach (var entry in ctx.Files.EnumerateAsync(loc.FolderRoot!, ct))
            if (string.Equals(entry.RelativePath, name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    // ---- 도우미 ----

    private static TargetRef TargetFor(StartupLocation loc, string name) => new()
    {
        Type = TargetType.RegistryValue, Hive = loc.Hive, View = StartupLocation.View, Key = loc.ApprovedKey, ValueName = name,
    };

    /// <summary>대상이 F-06이 다루는 StartupApproved 값인지 확인한다. 알려진 위치가 아니면 거부한다.</summary>
    private static bool TryResolve(TargetRef target, out StartupLocation? loc, out string? name)
    {
        loc = null;
        name = null;
        if (target.Type != TargetType.RegistryValue || target.Hive is null || target.Key is null
            || string.IsNullOrEmpty(target.ValueName) || target.ValueName.Contains('|') || target.View != StartupLocation.View)
            return false;

        loc = StartupLocation.Find(target.Hive, target.Key);
        name = target.ValueName;
        return loc is not null;
    }

    /// <summary>변경 단계용: 대상 확인에 더해 항목 범위가 대상 위치와 같고, 컨텍스트가 그 범위를 처리할 수 있어야 한다.</summary>
    private static bool TryResolveForHost(TargetRef target, ChangeScope scope, MutationContext ctx,
        out StartupLocation? loc, out string? name, out ErrorInfo? error)
    {
        error = null;
        if (!TryResolve(target, out loc, out name) || loc!.Scope != scope || ctx.Scope != scope)
            error = new ErrorInfo(ErrorCodes.NotPermittedInHost);
        else if (scope == ChangeScope.Machine && ctx.Host != HostKind.Elevated)
            error = new ErrorInfo(ErrorCodes.NotPermittedInHost);
        return error is null;
    }

    private static TargetState ReadApproved(IRegistryReader reg, StartupLocation loc, string name) =>
        State(reg.GetValue(loc.Hive, StartupLocation.View, loc.ApprovedKey, name));

    private static TargetState State(RegValue v) =>
        v.Exists ? new TargetState { Exists = true, Kind = v.Kind, Data = Convert.ToBase64String(v.Bytes ?? []) } : new TargetState { Exists = false };

    private static TargetState State(byte[] bytes) => new() { Exists = true, Kind = RegBinary, Data = Convert.ToBase64String(bytes) };

    /// <summary>첫 바이트의 최하위 비트가 1이면 사용 안 함(02/06 = 사용, 03/07 = 사용 안 함). 값이 없으면 사용.</summary>
    internal static bool IsDisabled(TargetState state)
    {
        if (state.Exists != true || string.IsNullOrEmpty(state.Data)) return false;
        var bytes = Convert.FromBase64String(state.Data);
        return bytes.Length > 0 && (bytes[0] & 1) == 1;
    }

    /// <summary>작업 관리자와 같은 형식: DWORD 3 + 비활성화 시각(FILETIME).</summary>
    internal static byte[] DisabledBytes(DateTimeOffset when)
    {
        var bytes = new byte[ApprovedLength];
        bytes[0] = 3;
        if (when != default) BitConverter.TryWriteBytes(bytes.AsSpan(4), when.UtcDateTime.ToFileTimeUtc());
        return bytes;
    }

    private static ApplyOutcome Failed(ErrorInfo error) => new(false, null, null, 0, 0, 0, false, error);

    private static RollbackOutcome RollbackFailed(ErrorInfo error) => new(RollbackStatus.Failed, null, error);

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}
