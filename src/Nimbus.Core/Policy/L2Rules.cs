using Nimbus.Core.Paths;

namespace Nimbus.Core.Policy;

/// <summary>L2 컴파일 허용 목록 중 코드에 고정된 부분: 레지스트리 키 접두어와 정의 파일 경로 규칙(V-2·V-3)용 이름 목록.</summary>
public static class L2Rules
{
    /// <summary>쓰기를 허용하는 레지스트리 키 접두어(하이브 포함 정규화 형태).</summary>
    private static readonly string[][] AllowedRegistryPrefixes =
    [
        ["HKCU", "Software", "Microsoft", "Windows", "CurrentVersion"],
        ["HKCU", "Control Panel", "International", "User Profile"],
        ["HKCU", "Software", "Microsoft", "GameBar"], // F-26 AutoGameModeEnabled
        ["HKLM", "SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "Explorer", "StartupApproved"],
    ];

    /// <summary>LocalAppData·RoamingAppData 규칙의 마지막 세그먼트로 허용되는 캐시 폴더 이름(V-2).</summary>
    public static IReadOnlySet<string> AllowedLeafNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Cache", "Cache_Data", "Code Cache", "GPUCache", "cache2", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache",
        "GrShaderCache", "ShaderCache", "Temp", "CrashDumps",
    };

    /// <summary>정의 파일 경로에 한 세그먼트라도 있으면 거부하는 개인 데이터 이름(V-3).</summary>
    public static IReadOnlySet<string> DeniedSegmentNames { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Cookies", "Network", "Local Storage", "Session Storage", "IndexedDB", "databases", "Login Data", "Web Data",
        "History", "Bookmarks", "Extensions", "Sync Data", "Wallet", "storage", "Documents", "Desktop", "OneDrive",
    };

    /// <summary>레지스트리 키가 L2 허용 접두어 아래에 있으면 참(접두어 키 자체 제외).</summary>
    public static bool IsAllowedRegistryKey(string key)
    {
        var normalized = RegistryKeyNormalizer.Normalize(key);
        if (!normalized.IsValid)
        {
            return false;
        }

        var segments = Segments.Split(normalized.Key!);
        foreach (var prefix in AllowedRegistryPrefixes)
        {
            if ((segments.Length > prefix.Length || (segments.Length == prefix.Length && IsExactKeyAllowed(prefix))) && Segments.StartsWith(segments, prefix))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>접두어 키 자체에 값을 쓰는 것을 허용하는 접두어. HttpAcceptLanguageOptOut(F-10)이 User Profile 키, AutoGameModeEnabled(F-26)가 GameBar 키 바로 아래에 있다.</summary>
    private static bool IsExactKeyAllowed(string[] prefix) => prefix[^1] is "User Profile" or "GameBar";

    public static bool IsPersonalDataRoot(AllowedRootId root) => root is AllowedRootId.LocalAppData or AllowedRootId.RoamingAppData;
}
