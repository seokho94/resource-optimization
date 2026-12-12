using Nimbus.Core.Platform;

namespace Nimbus.Testing.Fakes;

/// <summary>SystemParametersInfo 페이크. 항목별 값을 기억하고 쓰기 호출을 기록한다. 기본값은 Windows 기본 상태(모두 켬).</summary>
public sealed class FakeSystemParameters : ISystemParameters
{
    private readonly Dictionary<SystemParameterKind, bool> _values =
        Enum.GetValues<SystemParameterKind>().ToDictionary(k => k, _ => true);

    public bool RemoteSession { get; set; }

    /// <summary>성공한 쓰기 호출 기록("set:DropShadow=0").</summary>
    public List<string> WriteLog { get; } = [];

    public bool Get(SystemParameterKind kind) => _values[kind];

    public void Set(SystemParameterKind kind, bool enabled)
    {
        _values[kind] = enabled;
        WriteLog.Add($"set:{kind}={(enabled ? 1 : 0)}");
    }

    public bool IsRemoteSession() => RemoteSession;

    /// <summary>시험 준비용. 쓰기 기록을 남기지 않고 값을 정한다.</summary>
    public FakeSystemParameters Seed(SystemParameterKind kind, bool enabled)
    {
        _values[kind] = enabled;
        return this;
    }

    public IReadOnlyList<string> Snapshot() =>
        [.. _values.OrderBy(p => p.Key).Select(p => $"{p.Key}={(p.Value ? 1 : 0)}")];
}
