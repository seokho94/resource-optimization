using System.Globalization;
using System.Text;
using System.Text.Json;
using Nimbus.Core.History;
using Nimbus.Core.Platform;
using Nimbus.Core.Serialization;

namespace Nimbus.Storage;

/// <summary>
/// 한 범위(사용자/시스템)의 이력 저장소. 루트는 생성자로 주입한다.
/// 세션 JSON은 원자 교체, 저널 JSONL은 항목마다 append + flush.
/// </summary>
public sealed class HistoryStore
{
    private readonly string _root;
    private readonly HistoryStoreOptions _options;
    private readonly IHistoryDirectoryProvisioner? _provisioner;

    /// <param name="root">history 폴더 경로.</param>
    /// <param name="provisioner">시스템 범위에서 관리자 전용 ACL 폴더 생성을 위임할 대상. 사용자 범위는 null.</param>
    public HistoryStore(string root, IHistoryDirectoryProvisioner? provisioner = null, HistoryStoreOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = root;
        _provisioner = provisioner;
        _options = options ?? new HistoryStoreOptions();
    }

    public string Root => _root;

    public static HistoryStore CreateUserScope(HistoryStoreOptions? options = null) =>
        new(NimbusPaths.UserHistoryRoot(), null, options);

    public static HistoryStore CreateMachineScope(IHistoryDirectoryProvisioner provisioner, HistoryStoreOptions? options = null) =>
        new(NimbusPaths.MachineHistoryRoot(), provisioner, options);

    // ---- 세션 ----

    public string SessionPath(SessionRecord session) =>
        Path.Combine(_root, NimbusPaths.SessionsFolder,
            session.StartedAt.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            ValidateId(session.SessionId) + ".json");

    public void SaveSession(SessionRecord session)
    {
        EnsureRoot();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(session, NimbusJsonContext.Default.SessionRecord);
        AtomicFile.WriteAllBytes(SessionPath(session), bytes, _options.BeforeAtomicCommit);
    }

    public SessionRecord ReadSession(string path) =>
        HistoryJson.ReadSession(File.ReadAllText(path, Encoding.UTF8));

    public IReadOnlyList<string> ListSessionFiles()
    {
        var dir = Path.Combine(_root, NimbusPaths.SessionsFolder);
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories).ToList()
            : [];
    }

    // ---- 저널 ----

    public string JournalPath(string sessionId) =>
        Path.Combine(_root, NimbusPaths.JournalFolder, ValidateId(sessionId) + ".jsonl");

    public void AppendJournal(string sessionId, JournalRecord record)
    {
        EnsureRoot();
        var path = JournalPath(sessionId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var line = JsonSerializer.Serialize(record, NimbusJsonContext.Default.JournalRecord);
        var bytes = Encoding.UTF8.GetBytes(line + "\n");

        using var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 4096, FileOptions.WriteThrough);
        var length = fs.Length;
        var payload = bytes;
        if (length > 0)
        {
            // 전원 차단으로 개행 없이 끊긴 꼬리에 새 레코드가 붙지 않도록 줄을 먼저 닫는다.
            fs.Seek(length - 1, SeekOrigin.Begin);
            if (fs.ReadByte() != '\n')
            {
                payload = new byte[bytes.Length + 1];
                payload[0] = (byte)'\n';
                bytes.CopyTo(payload, 1);
            }
        }

        fs.Seek(0, SeekOrigin.End);
        fs.Write(payload);
        fs.Flush(flushToDisk: true);
    }

    public JournalReadResult ReadJournal(string sessionId)
    {
        var path = JournalPath(sessionId);
        if (!File.Exists(path))
        {
            return new JournalReadResult([], []);
        }

        byte[] data;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var ms = new MemoryStream())
        {
            fs.CopyTo(ms);
            data = ms.ToArray();
        }

        var lines = new UTF8Encoding(false, false).GetString(data).Split('\n');
        var records = new List<JournalRecord>();
        var warnings = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Length == 0)
            {
                continue;
            }

            try
            {
                var rec = JsonSerializer.Deserialize(line, NimbusJsonContext.Default.JournalRecord)
                    ?? throw new JsonException("null 레코드");
                records.Add(rec);
            }
            catch (JsonException ex)
            {
                var isLast = lines.Skip(i + 1).All(l => l.Trim().Length == 0);
                warnings.Add(isLast
                    ? $"저널 {sessionId}의 마지막 줄({i + 1})이 손상되어 무시했습니다: {ex.Message}"
                    : $"저널 {sessionId}의 {i + 1}번째 줄이 손상되어 건너뛰었습니다: {ex.Message}");
            }
        }

        return new JournalReadResult(records, warnings);
    }

    /// <summary>세션 확정 후 저널을 지운다.</summary>
    public void DeleteJournal(string sessionId)
    {
        var path = JournalPath(sessionId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>sessionEnded 없이 남은 저널의 세션 ID 목록(중단된 세션).</summary>
    public IReadOnlyList<string> FindInterruptedJournals()
    {
        var dir = Path.Combine(_root, NimbusPaths.JournalFolder);
        if (!Directory.Exists(dir))
        {
            return [];
        }

        var result = new List<string>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.jsonl"))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (!ReadJournal(id).Records.Any(r => r.Event == JournalEvent.SessionEnded))
            {
                result.Add(id);
            }
        }

        return result;
    }

    // ---- 복구 필요 플래그 ----

    private string RecoveryFlagPath(string sessionId) =>
        Path.Combine(_root, NimbusPaths.RecoveryFolder, ValidateId(sessionId) + ".flag");

    /// <summary>중단 세션에 복구 필요 플래그를 세운다. 이미 있으면 그대로 둔다(멱등).</summary>
    public void MarkRecoveryNeeded(string sessionId)
    {
        EnsureRoot();
        var path = RecoveryFlagPath(sessionId);
        if (File.Exists(path))
        {
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(_options.TimeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture));
        AtomicFile.WriteAllBytes(path, bytes, _options.BeforeAtomicCommit);
    }

    public bool IsRecoveryNeeded(string sessionId) => File.Exists(RecoveryFlagPath(sessionId));

    public IReadOnlyList<string> ListRecoveryFlags()
    {
        var dir = Path.Combine(_root, NimbusPaths.RecoveryFolder);
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.flag").Select(f => Path.GetFileNameWithoutExtension(f)).ToList()
            : [];
    }

    /// <summary>사용자가 복구를 처리(롤백 또는 무시)한 뒤 플래그를 지운다.</summary>
    public void ClearRecoveryFlag(string sessionId)
    {
        var path = RecoveryFlagPath(sessionId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    // ---- 보존 ----

    /// <summary>
    /// 기간·개수 초과 세션을 삭제한다. 읽을 수 없는 파일은 corrupt\로 옮긴다.
    /// 롤백 가능한 verified 항목이 있는 가장 최근 세션은 '모든 설정 되돌리기' 기준본이라 기간이 지나도 삭제하지 않는다
    /// (baseline.json 요약 형태 대신 원본 세션을 유지하는 단순화).
    /// </summary>
    public RetentionResult ApplyRetention()
    {
        var now = _options.TimeProvider.GetUtcNow();
        var sessions = new List<(string Path, SessionRecord Rec)>();
        var quarantined = new List<string>();
        foreach (var file in ListSessionFiles())
        {
            try
            {
                sessions.Add((file, ReadSession(file)));
            }
            catch (NotSupportedException)
            {
                // 상위 버전 기록은 수정하지 않는다. 보존 정리에서도 제외한다.
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                quarantined.Add(Quarantine(file));
            }
        }

        var ordered = sessions.OrderByDescending(s => s.Rec.StartedAt).ToList();
        var baseline = ordered.FirstOrDefault(s => s.Rec.Items.Any(i =>
            i.State == ItemState.Verified && i.RollbackKind != RollbackKind.None));

        var deleted = new List<string>();
        for (var index = 0; index < ordered.Count; index++)
        {
            var (path, rec) = ordered[index];
            var expired = now - rec.StartedAt > _options.Retention.MaxAge;
            var overCount = index >= _options.Retention.MaxSessions;
            if (!(expired || overCount) || ReferenceEquals(rec, baseline.Rec))
            {
                continue;
            }

            File.Delete(path);
            deleted.Add(rec.SessionId);
            var dayDir = Path.GetDirectoryName(path)!;
            if (!Directory.EnumerateFileSystemEntries(dayDir).Any())
            {
                Directory.Delete(dayDir);
            }
        }

        return new RetentionResult(deleted, quarantined);
    }

    private string Quarantine(string file)
    {
        var dir = Path.Combine(_root, NimbusPaths.CorruptFolder);
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, Path.GetFileName(file));
        if (File.Exists(dest))
        {
            dest = Path.Combine(dir, $"{Path.GetFileNameWithoutExtension(file)}.{Guid.NewGuid():N}.json");
        }

        File.Move(file, dest);
        return dest;
    }

    private void EnsureRoot()
    {
        if (Directory.Exists(_root))
        {
            return;
        }

        if (_provisioner is not null)
        {
            _provisioner.EnsureSecureDirectory(_root);
        }
        else
        {
            Directory.CreateDirectory(_root);
        }
    }

    private static string ValidateId(string id)
    {
        if (string.IsNullOrEmpty(id) || !id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            throw new ArgumentException($"잘못된 세션 ID: '{id}'", nameof(id));
        }

        return id;
    }
}
