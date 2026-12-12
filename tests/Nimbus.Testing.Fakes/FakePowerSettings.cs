using Nimbus.Core.Platform;

namespace Nimbus.Testing.Fakes;

/// <summary>전원 설정 페이크. 구성표·오버레이를 기억하고 호출을 기록한다. 구성표 생성·복제·값 쓰기는 인터페이스에 없다.</summary>
public sealed class FakePowerSettings : IPowerSettings
{
    public static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    public static readonly Guid HighPerformance = new("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
    public static readonly Guid PowerSaver = new("a1841308-3541-4fab-bc81-f71556f20b4a");

    public bool ModernStandby { get; set; }
    public Guid ActiveScheme { get; set; } = Balanced;
    public List<Guid> Schemes { get; } = [Balanced, HighPerformance, PowerSaver];

    /// <summary>null이면 오버레이 API를 쓸 수 없는 기기.</summary>
    public Guid? Overlay { get; set; } = Guid.Empty;

    /// <summary>true면 오버레이 읽기는 되지만 쓰기가 실패한다.</summary>
    public bool OverlayWriteFails { get; set; }

    /// <summary>성공한 쓰기 호출 기록("scheme=...", "overlay=...").</summary>
    public List<string> WriteLog { get; } = [];

    /// <summary>모든 호출(읽기 포함) 기록. 금지 API가 불리지 않았는지 확인하는 데 쓴다.</summary>
    public List<string> CallLog { get; } = [];

    public bool IsModernStandby() => Log("IsModernStandby", ModernStandby);

    public Guid GetActiveScheme() => Log("GetActiveScheme", ActiveScheme);

    public void SetActiveScheme(Guid scheme)
    {
        CallLog.Add("SetActiveScheme");
        ActiveScheme = scheme;
        WriteLog.Add($"scheme={scheme}");
    }

    public IReadOnlyList<Guid> EnumerateSchemes() => Log("EnumerateSchemes", (IReadOnlyList<Guid>)[.. Schemes]);

    public Guid? GetOverlay() => Log("GetOverlay", Overlay);

    public bool TrySetOverlay(Guid overlay)
    {
        CallLog.Add("TrySetOverlay");
        if (Overlay is null || OverlayWriteFails) return false;
        Overlay = overlay;
        WriteLog.Add($"overlay={overlay}");
        return true;
    }

    public IReadOnlyList<string> Snapshot() => [$"scheme={ActiveScheme}", $"overlay={Overlay}"];

    private T Log<T>(string name, T value)
    {
        CallLog.Add(name);
        return value;
    }
}
