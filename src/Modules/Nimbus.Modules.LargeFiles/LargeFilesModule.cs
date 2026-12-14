// 설계 근거: docs/design/modules.md 3.6절(F-14). 스캔은 LargeFileScanner, 적용은 휴지통 이동(IRecycleBin) 하나뿐이다.
// 영구 삭제 경로는 없다: 이 프로젝트는 파일 쓰기 인터페이스(MutationContext의 파일 삭제 객체)를 쓰지 않는다(Architecture 테스트가 검사).
// 이력에는 경로 없이 FileSetState(개수·바이트)만 남는다. 경로·크기·수정 시각은 스캔 결과와 PlannedChange.Parameters(메모리)에만 있다.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;
using Nimbus.Engine.Model;

namespace Nimbus.Modules.LargeFiles;

[Module("F-14", "largeFiles", ModuleCategory.Storage, ElevationRequirement.None, RiskLevel.Low, RollbackKind.None, 400,
    Scopes = ScopeSupport.User, AllowedHosts = HostKind.Ui)]
public sealed class LargeFilesModule : IOptimizationModule
{
    public const string RecycleOperation = "RecycleFile";
    public const string CloudOnlyBadge = "CloudOnly";
    public const string NotRecyclableBadge = "NotRecyclable";
    public const string SkippedCloudOnly = "F14.CloudOnly";
    public const string SkippedNotRecyclable = "F14.NotRecyclable";

    /// <summary>적용 때 '영구 삭제'가 될 상황이라 취소했다(PreDeleteItem E_ABORT).</summary>
    public const string PermanentDeleteAborted = "PermanentDeleteAborted";

    internal const string PathKey = "path";
    internal const string SizeKey = "size";
    internal const string LastWriteKey = "lastWriteTicks";

    public ModuleDescriptor Descriptor { get; } = new(
        "F-14", "largeFiles", ModuleCategory.Storage, ScopeSupport.User, ElevationRequirement.None,
        RiskLevel.Low, RollbackKind.None, HostKind.Ui, false, false,
        TimeSpan.FromHours(24), 400); // ScanTimeout 없음: 점진 표시·사용자 중단

    /// <summary>스캔 옵션(루트·최소 크기). 기본은 사용자 프로필, 500MB, 상위 100개.</summary>
    public LargeFileScanOptions Options { get; init; } = new();

    /// <summary>'방금 옮긴 파일 되돌리기'용 휴지통 항목 목록. 메모리에만 두고 저장하지 않는다.</summary>
    public RecycledFileLog Recycled { get; } = new();

    // ---- Scan ----

    public async Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct)
    {
        var scanner = new LargeFileScanner(ctx.LargeFiles, ctx.Clock);
        var progress = new Progress<LargeFileSnapshot>(s =>
            ctx.Progress.Report(new ScanProgress(Descriptor.Id, (int)Math.Min(s.TotalFiles, int.MaxValue), null, null)));
        var snapshot = await Task.Run(() => scanner.Scan(Options, progress, ct), CancellationToken.None);

        var volumes = new Dictionary<string, VolumeTrashInfo>(StringComparer.OrdinalIgnoreCase);
        var items = new List<ScanItem>();
        foreach (var file in snapshot.TopFiles)
        {
            var drive = Path.GetPathRoot(file.FullPath) ?? file.FullPath;
            if (!volumes.TryGetValue(drive, out var volume))
                volumes[drive] = volume = ctx.LargeFiles.GetVolume(file.FullPath);

            var badges = new List<string>();
            if (file.CloudOnly)
                badges.Add(CloudOnlyBadge);
            if (!volume.CanRecycle)
                badges.Add(NotRecyclableBadge);

            items.Add(new ScanItem(
                TargetId: TargetIdOf(file.FullPath),
                Target: TargetOf(file.FullPath),
                DisplayNameKey: new ResourceKey("largeFiles.item"),
                DisplayNameLiteral: Path.GetFileName(file.FullPath),
                DescriptionId: null,
                Scope: ChangeScope.User,
                Risk: RiskLevel.Low,
                Rollback: RollbackKind.None,
                DefaultSelected: false, // 사용자가 직접 고른다.
                Current: Counts(1, file.Size),
                Proposed: Counts(0, 0),
                EstimatedBytes: file.CloudOnly ? 0 : file.Size,
                ItemCount: 1,
                Badges: badges,
                Fingerprint: Hash($"{file.FullPath}|{file.Size}|{file.LastWriteUtc.Ticks}"),
                Details: new Dictionary<string, string>
                {
                    [PathKey] = file.FullPath,
                    [SizeKey] = file.Size.ToString(CultureInfo.InvariantCulture),
                    [LastWriteKey] = file.LastWriteUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                    ["group"] = file.Group.ToString(),
                }));
        }

        var status = snapshot.Cancelled ? ScanStatus.Cancelled : snapshot.SkippedAccessDenied > 0 ? ScanStatus.Partial : ScanStatus.Completed;
        return new ScanResult(ScanResult.CurrentSchemaVersion, Descriptor.Id, ctx.Clock.UtcNow, ctx.Environment.OsBuild,
            ctx.Definitions.Version, status, items, new ScanCoverage(snapshot.SkippedAccessDenied + snapshot.SkippedReparsePoints, false, null), []);
    }

    // ---- Plan ----

    public ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct)
    {
        var changes = new List<PlannedChange>();
        var excluded = new List<ExcludedItem>();
        long estimated = 0;
        foreach (var item in scan.Items.Where(i => selection.SelectedTargetIds.Contains(i.TargetId)))
        {
            if (item.Badges.Contains(CloudOnlyBadge))
            {
                excluded.Add(new ExcludedItem(item.TargetId, SkippedCloudOnly)); // 다운로드 유발 방지
                continue;
            }

            if (item.Badges.Contains(NotRecyclableBadge))
            {
                excluded.Add(new ExcludedItem(item.TargetId, SkippedNotRecyclable));
                continue;
            }

            var verdict = ctx.Policy.Evaluator.Evaluate(item.Target, item.Scope, item.Risk);
            if (verdict.Decision == PolicyDecision.Denied)
            {
                excluded.Add(new ExcludedItem(item.TargetId, verdict.ReasonCode ?? "L2.Denied"));
                continue;
            }

            estimated += item.EstimatedBytes ?? 0;
            var parameters = new Dictionary<string, string>
            {
                [PathKey] = item.Details![PathKey],
                [SizeKey] = item.Details[SizeKey],
                [LastWriteKey] = item.Details[LastWriteKey],
            };
            changes.Add(new PlannedChange($"i-{changes.Count + 1:D4}", Descriptor.Id, RecycleOperation, item.Target, item.Current, item.Proposed,
                item.Scope, item.Risk, RollbackKind.None, verdict.Decision, item.Fingerprint, parameters));
        }

        var planHash = Hash(string.Join('\n', changes.Select(c => c.ItemId + "|" + c.ScanFingerprint)));
        return ValueTask.FromResult(new ChangeSet($"cs-{planHash[..12]}", Descriptor.Id, changes, excluded, planHash,
            false, RestorePointRequirement.None, estimated, scan.DefinitionsVersion));
    }

    // ---- 상태 읽기 · Capture ----

    /// <summary>대상 참조에는 경로가 없어(이력에 경로를 남기지 않으므로) 상태를 되짚을 수 없다.</summary>
    public Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct) => Task.FromResult<TargetState?>(null);

    public Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change, ctx))
            throw new InvalidOperationException(ErrorCodes.NotPermittedInHost);

        var state = change.ExpectedBefore ?? Counts(1, 0);
        return Task.FromResult(new BackupRecord(state, [], ctx.Clock.UtcNow, BackupHash.Compute(state)));
    }

    // ---- Apply ----

    public Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change, ctx) || !TryParse(change, out var path, out var size, out var lastWrite))
            return Task.FromResult(Failed(ErrorCodes.NotPermittedInHost));

        var now = ctx.LargeFiles.Probe(path);
        if (now is null)
        {
            // 멱등(M-3): 이미 옮겼으면 성공으로 본다.
            return Task.FromResult(Recycled.Contains(path)
                ? new ApplyOutcome(true, Counts(0, 0), size, 0, 0, 0, false, null)
                : Failed(ErrorCodes.TargetGone));
        }

        if (now.Value.IsDirectory || now.Value.Size != size || now.Value.LastWriteUtc.Ticks != lastWrite)
            return Task.FromResult(Failed(ErrorCodes.TargetChanged));

        if (LargeFileScanner.IsCloudOnly(now.Value.Attributes) || (now.Value.Attributes & FileAttributes.ReparsePoint) != 0)
            return Task.FromResult(Failed(ErrorCodes.Protected));

        if (!ctx.LargeFiles.GetVolume(path).CanRecycle)
            return Task.FromResult(Failed(ErrorCodes.Precondition, NotRecyclableBadge)); // 영구 삭제로 대체하지 않는다.

        var result = ctx.RecycleBin.MoveToRecycleBin(path);
        if (result.AbortedPermanentDelete)
            return Task.FromResult(Failed(ErrorCodes.Precondition, PermanentDeleteAborted));
        if (!result.Succeeded)
            return Task.FromResult(Failed(ErrorCodes.AccessDenied));

        Recycled.Add(path, result.RecycledPath!);
        return Task.FromResult(new ApplyOutcome(true, Counts(0, 0), size, 1, 0, 0, false, null));
    }

    public Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct)
    {
        if (!AllowedHere(change, ctx) || !TryParse(change, out var path, out _, out _))
            return Task.FromResult(new VerifyOutcome(VerifyStatus.NotVerifiable, null, ErrorCodes.NotPermittedInHost));

        // 원래 경로에 파일이 없고 휴지통 항목(psiNewlyCreated)이 기록돼 있어야 한다.
        var gone = ctx.LargeFiles.Probe(path) is null && Recycled.Contains(path);
        return Task.FromResult(new VerifyOutcome(gone ? VerifyStatus.Matched : VerifyStatus.Mismatch, gone ? Counts(0, 0) : before.State, null));
    }

    /// <summary>앱 안 롤백은 없다. 휴지통에서 복원한다(RollbackKind.None).</summary>
    public Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct) =>
        Task.FromResult(new RollbackOutcome(RollbackStatus.NotRollbackable, null, null));

    // ---- 도우미 ----

    private bool AllowedHere(PlannedChange change, MutationContext ctx) =>
        change.ModuleId == Descriptor.Id && change.Scope == ChangeScope.User && ctx.Scope == ChangeScope.User && Descriptor.IsAllowedOn(ctx.Host);

    private static bool TryParse(PlannedChange change, out string path, out long size, out long lastWriteTicks)
    {
        path = "";
        size = lastWriteTicks = 0;
        var p = change.Parameters;
        if (!p.TryGetValue(PathKey, out var raw) || !Path.IsPathFullyQualified(raw))
            return false;

        path = raw;
        return long.TryParse(p.GetValueOrDefault(SizeKey), NumberStyles.None, CultureInfo.InvariantCulture, out size)
            && long.TryParse(p.GetValueOrDefault(LastWriteKey), NumberStyles.None, CultureInfo.InvariantCulture, out lastWriteTicks);
    }

    /// <summary>경로 문자열 대신 해시로 식별한다(이력에 경로가 남지 않게).</summary>
    private static string TargetIdOf(string path) => "file:" + Hash(path.ToUpperInvariant())[..16];

    private static TargetRef TargetOf(string path) => new() { Type = TargetType.FileSet, Key = "largeFiles." + Hash(path.ToUpperInvariant())[..16] };

    private static TargetState Counts(long count, long bytes) => new() { FileCount = count, TotalBytes = bytes };

    private static ApplyOutcome Failed(string code, string? detail = null) => new(false, null, null, 0, 0, 0, false, new ErrorInfo(code, DetailCode: detail));

    private static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}

/// <summary>이번 실행 중 휴지통으로 옮긴 파일(원래 경로 → 휴지통 항목 경로). 메모리에만 둔다.</summary>
public sealed class RecycledFileLog
{
    private readonly Dictionary<string, string> _items = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> Items => _items;

    public void Add(string originalPath, string recycledPath) => _items[originalPath] = recycledPath;

    public bool Contains(string originalPath) => _items.ContainsKey(originalPath);

    public void Clear() => _items.Clear();
}
