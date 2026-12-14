// 설계 근거: docs/design/modules.md 3.8절(F-25). 프리셋은 항목별 목표 값 표다. 글꼴 다듬기·UserPreferencesMask는 어떤 프리셋에도 없다.
using Nimbus.Core.Platform;

namespace Nimbus.Modules.Performance;

/// <summary>F-25가 다루는 항목 하나. SPI 항목이거나(Spi 있음) 투명 효과 레지스트리 값이다.</summary>
public sealed record VisualEffectSetting(string Id, SystemParameterKind? Spi);

public enum VisualEffectsPreset { Default, Balanced, Performance }

public static class VisualEffectsPresets
{
    public const string TransparencyId = "transparency";
    public const string PresetOption = "preset";

    public static readonly IReadOnlyList<VisualEffectSetting> Settings =
    [
        new("clientAreaAnimation", SystemParameterKind.ClientAreaAnimation),
        new("animation", SystemParameterKind.Animation),
        new("dropShadow", SystemParameterKind.DropShadow),
        new("dragFullWindows", SystemParameterKind.DragFullWindows),
        new("uiEffects", SystemParameterKind.UiEffects),
        new(TransparencyId, null),
    ];

    /// <summary>프리셋이 정한 항목별 켬(true)/끔(false). 기본은 Windows 기본값(모두 켬)이다.</summary>
    public static IReadOnlyDictionary<string, bool> Definition(VisualEffectsPreset preset) => preset switch
    {
        VisualEffectsPreset.Default => Settings.ToDictionary(s => s.Id, _ => true),
        VisualEffectsPreset.Balanced => With(["clientAreaAnimation", "animation", TransparencyId]),
        VisualEffectsPreset.Performance => With(["clientAreaAnimation", "animation", TransparencyId, "dropShadow", "dragFullWindows"]),
        _ => throw new ArgumentOutOfRangeException(nameof(preset)),
    };

    public static VisualEffectsPreset Parse(string? text) => text?.ToLowerInvariant() switch
    {
        "default" => VisualEffectsPreset.Default,
        "performance" => VisualEffectsPreset.Performance,
        _ => VisualEffectsPreset.Balanced,
    };

    private static Dictionary<string, bool> With(string[] off) => Settings.ToDictionary(s => s.Id, s => !off.Contains(s.Id));

    /// <summary>항목별 켬/끔이 어느 프리셋과 정확히 같은지. 어느 것과도 다르면 null(사용자가 직접 바꾼 상태).</summary>
    public static VisualEffectsPreset? Detect(IReadOnlyDictionary<string, bool> current)
    {
        foreach (var preset in Enum.GetValues<VisualEffectsPreset>())
        {
            var definition = Definition(preset);
            if (definition.All(d => current.TryGetValue(d.Key, out var on) && on == d.Value))
                return preset;
        }

        return null;
    }
}
