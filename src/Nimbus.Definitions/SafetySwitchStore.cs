// 설계 근거: security-and-release.md 6.2·6.3절(원격 구성 킬 스위치·규칙 철회)을 개인용(ADR-001, 서버 없음)으로 옮긴 로컬 안전 스위치.
// %ProgramData%\Nimbus\safety.json: 꺼진 모듈·철회된 정리 규칙만 담는다('끄는 방향'만). 알 수 없는 필드는 거부한다.
using System.Text.Json;
using Nimbus.Core.Safety;
using Nimbus.Core.Trust;

namespace Nimbus.Definitions;

public sealed record SafetyDisabledModule(string ModuleId, string? Reason = null);

public sealed record SafetyRevokedRule(string RuleId, string? Definition = null, string? Reason = null);

/// <summary>safety.json 내용. 끄기·철회 목록뿐이며 켜기·URL·실행 필드는 없다.</summary>
public sealed record SafetySwitchFile(
    int SchemaVersion,
    long Sequence,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<SafetyDisabledModule> DisabledModules,
    IReadOnlyList<SafetyRevokedRule> RevokedRules)
{
    public const int CurrentSchemaVersion = 1;
}

/// <summary>
/// safety.json을 읽어 <see cref="ISafetyGate"/>를 제공한다. 손상·알 수 없는 필드·sequence 역행·관리자 전용 ACL 위반이면
/// 이전에 받아들인 상태를 유지한다(넓히는 방향으로 실패하지 않음). 만료(expiresAt)된 파일도 끈 항목은 계속 적용한다(6.2절).
/// </summary>
public sealed class SafetySwitchStore : ISafetyGate
{
    public const string HighWaterName = "safety-switch";

    private readonly string _path;
    private readonly IHighWaterStore? _highWater;
    private readonly IAdminOnlyAclChecker? _acl;
    private readonly object _gate = new();
    private volatile SafetyState _state = SafetyState.Empty(readable: true);
    private SafetySwitchFile? _applied;

    /// <param name="highWater">지금까지 받아들인 최고 sequence 기록(프로세스를 넘어 역행을 막는다). 없으면 프로세스 안에서만 막는다.</param>
    /// <param name="acl">주어지면 파일과 상위 폴더가 관리자 전용 쓰기가 아닐 때 파일을 거부한다.</param>
    public SafetySwitchStore(string path, IHighWaterStore? highWater = null, IAdminOnlyAclChecker? acl = null)
    {
        _path = path;
        _highWater = highWater;
        _acl = acl;
        Refresh();
    }

    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Nimbus", "safety.json");

    /// <summary>기본 경로(%ProgramData%\Nimbus\safety.json)와 같은 폴더의 최고 sequence 기록(safety-highwater.json)을 쓰는 저장소.</summary>
    public static SafetySwitchStore CreateDefault(IAdminOnlyAclChecker? acl = null) =>
        new(DefaultPath(), new FileHighWaterStore(Path.Combine(Path.GetDirectoryName(DefaultPath())!, "safety-highwater.json")), acl);

    public bool IsReadable => _state.Readable;

    public long Sequence => _applied?.Sequence ?? 0;

    public bool IsModuleDisabled(string moduleId) => _state.Modules.Contains(moduleId);

    public bool IsRuleRevoked(string ruleId) => _state.Rules.Contains(ruleId);

    public void Refresh()
    {
        lock (_gate)
        {
            if (!File.Exists(_path))
            {
                // 파일이 없으면 끈 것이 없다. 이미 받아들인 상태가 있으면 지워도 풀리지 않는다(해제는 새 sequence 파일로만).
                if (_applied is null)
                    _state = SafetyState.Empty(readable: true);
                return;
            }

            SafetySwitchFile? file = TryRead();
            if (file is null || !AcceptSequence(file.Sequence))
            {
                // 이전 정상 상태가 없으면 믿을 수 없다. 있으면 그대로 둔다.
                if (_applied is null)
                    _state = SafetyState.Empty(readable: false);
                return;
            }

            _applied = file;
            _state = new SafetyState(
                true,
                new HashSet<string>(file.DisabledModules.Select(m => m.ModuleId), StringComparer.Ordinal),
                new HashSet<string>(file.RevokedRules.Select(r => r.RuleId), StringComparer.Ordinal));
        }
    }

    private bool AcceptSequence(long sequence)
    {
        if (_applied is not null && sequence < _applied.Sequence)
            return false;
        try
        {
            if (_highWater?.Get(HighWaterName) is { } recorded)
            {
                if (!long.TryParse(recorded, out long high) || sequence < high)
                    return false;
            }

            if (_highWater is not null && (_applied is null || sequence > _applied.Sequence))
                _highWater.Set(HighWaterName, sequence.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    private SafetySwitchFile? TryRead()
    {
        try
        {
            string full = Path.GetFullPath(_path);
            if (_acl is not null && !_acl.IsAdminOnlyChain(full, Path.GetDirectoryName(full)!))
                return null;

            SafetySwitchFile? file = JsonSerializer.Deserialize(File.ReadAllBytes(full), DefinitionsJsonContext.Default.SafetySwitchFile);
            return file is { SchemaVersion: SafetySwitchFile.CurrentSchemaVersion, Sequence: >= 0 } && IsWellFormed(file) ? file : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool IsWellFormed(SafetySwitchFile f) =>
        f.DisabledModules.All(m => !string.IsNullOrWhiteSpace(m.ModuleId))
        && f.RevokedRules.All(r => !string.IsNullOrWhiteSpace(r.RuleId));

    private sealed record SafetyState(bool Readable, HashSet<string> Modules, HashSet<string> Rules)
    {
        public static SafetyState Empty(bool readable) => new(readable, [], []);
    }
}
