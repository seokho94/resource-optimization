using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nimbus.Storage;
using Nimbus.Ui.ViewModels;

namespace Nimbus.Ui.Services;

/// <summary>사용자 설정. 이 PC의 로컬 파일에만 저장하며 어디로도 전송하지 않는다(ADR-001).</summary>
public sealed record UserSettings
{
    public const int CurrentVersion = 1;

    public int SchemaVersion { get; init; } = CurrentVersion;

    /// <summary>S-01 온보딩을 마쳤는지. false면 첫 실행으로 본다.</summary>
    public bool OnboardingCompleted { get; init; }

    /// <summary>F-28 텔레메트리 동의. 기본은 '보내지 않음'.</summary>
    public bool TelemetryConsent { get; init; }

    /// <summary>선택한 언어(문화권 이름, 예: "ko-KR"). null이면 시스템 기본을 따른다.</summary>
    public string? Language { get; init; }

    public AppTheme Theme { get; init; } = AppTheme.System;

    /// <summary>정리한 파일을 영구 삭제하지 않고 휴지통으로 보낸다. 기본 켜짐.</summary>
    public bool UseRecycleBin { get; init; } = true;

    /// <summary>정리 전에 시스템 복원 지점을 만든다. 기본 켜짐.</summary>
    public bool CreateRestorePoint { get; init; } = true;
}

public interface IUserSettingsStore
{
    /// <summary>파일이 없거나 읽을 수 없으면 기본값(첫 실행, 동의 없음)을 돌려준다.</summary>
    UserSettings Load();

    void Save(UserSettings settings);
}

/// <summary>%LocalAppData%\Nimbus\settings.json 에 원자적으로 저장한다.</summary>
public sealed class JsonUserSettingsStore(string path) : IUserSettingsStore
{
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), NimbusPaths.ProductFolder, "settings.json");

    public UserSettings Load()
    {
        try
        {
            if (!File.Exists(path))
            {
                return new UserSettings();
            }
            var settings = JsonSerializer.Deserialize(File.ReadAllText(path), UserSettingsJsonContext.Default.UserSettings);
            // 상위 버전·손상 파일은 동의 없음으로 취급한다(안전한 기본값).
            return settings is { SchemaVersion: <= UserSettings.CurrentVersion } ? settings : new UserSettings();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new UserSettings();
        }
    }

    public void Save(UserSettings settings)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(settings, UserSettingsJsonContext.Default.UserSettings);
        AtomicFile.WriteAllBytes(path, bytes);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(UserSettings))]
internal sealed partial class UserSettingsJsonContext : JsonSerializerContext;
