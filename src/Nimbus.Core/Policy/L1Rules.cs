using Nimbus.Core.Paths;

namespace Nimbus.Core.Policy;

/// <summary>
/// L1 컴파일 거부 규칙(architecture 6.2). 코드로만 바뀌며 정의 파일·설정으로 풀 수 없다. 모든 메서드는 순수 함수이고 대소문자를 무시한다.
/// 입력은 정규화된 경로·키여야 한다(그렇지 않으면 안전하게 거부로 처리한다).
/// </summary>
public static class L1Rules
{
    /// <summary>하위 전체를 거부하는 경로 세그먼트열(드라이브 이후 어느 위치에서든 일치).</summary>
    private static readonly string[][] DeniedPathSubtrees =
    [
        [@"Windows", "SoftwareDistribution", "DataStore"],
        [@"Windows", "Prefetch"],
        [@"Windows", "Installer"],
        [@"Windows", "WinSxS"],
        [@"Windows", "servicing"],
        [@"Windows", "System32", "config"],
        [@"Windows", "System32", "drivers", "etc"],
        [@"Windows", "System32", "LogFiles", "Firewall"],
        ["Windows.old"],
        ["System Volume Information"],
    ];

    /// <summary>해당 폴더 자체만 거부하는 경로(그 아래 허용 루트 하위는 별도 규칙).</summary>
    private static readonly string[][] DeniedPathExact =
    [
        ["Windows"],
        [@"Windows", "SoftwareDistribution"],
        [@"Windows", "System32"],
    ];

    /// <summary>브라우저 개인 데이터 리프 거부 목록: 세그먼트 어디에든 있으면 거부.</summary>
    private static readonly HashSet<string> DeniedLeafNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cookies", "Login Data", "Web Data", "History", "Local Storage", "IndexedDB", "Session Storage",
        "Extensions", "Bookmarks", "cookies.sqlite", "places.sqlite", "logins.json", "key4.db",
    };

    /// <summary>하이브 이후 세그먼트 접두어. 일치하면 그 키와 모든 하위 키를 거부한다.</summary>
    private static readonly string[][] DeniedRegistryPrefixes =
    [
        [@"SOFTWARE", "Microsoft", "Windows Defender"],
        [@"SOFTWARE", "Policies", "Microsoft", "Windows Defender"],
        [@"SOFTWARE", "Policies", "Microsoft", "Windows Defender Security Center"],
        [@"SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "WindowsUpdate"],
        [@"SOFTWARE", "Policies", "Microsoft", "Windows", "WindowsUpdate"],
        [@"SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "AppHost"],
        [@"SOFTWARE", "Policies", "Microsoft", "Windows", "System"],
        [@"SOFTWARE", "Policies", "Microsoft", "WindowsFirewall"],
        [@"SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "RunOnce"],
        [@"SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "RunOnceEx"],
        [@"SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "RunServices"],
        [@"SOFTWARE", "Microsoft", "Windows", "CurrentVersion", "RunServicesOnce"],
        [@"SOFTWARE", "Microsoft", "Windows NT", "CurrentVersion", "Winlogon"],
        [@"SOFTWARE", "Microsoft", "Windows NT", "CurrentVersion", "Windows"],
        [@"SOFTWARE", "Microsoft", "Windows NT", "CurrentVersion", "Image File Execution Options"],
        [@"SOFTWARE", "Microsoft", "Active Setup"],
        [@"SYSTEM", "CurrentControlSet", "Control", "DeviceGuard"],
        [@"SYSTEM", "CurrentControlSet", "Control", "CI"],
        [@"SYSTEM", "CurrentControlSet", "Control", "Lsa"],
    ];

    private static readonly string[] ServicesKeyPrefix = ["SYSTEM", "CurrentControlSet", "Services"];

    private static readonly HashSet<string> DeniedServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "wuauserv", "bits", "WaaSMedicSvc", "UsoSvc", "WinDefend", "WdNisSvc", "WdNisDrv", "WdFilter", "WdBoot", "Sense",
        "SecurityHealthService", "wscsvc", "mpssvc", "BFE", "SharedAccess", "CryptSvc", "DiagTrack", "dmwappushservice",
        "TrustedInstaller", "EventLog", "RpcSs", NimbusNames.ServiceName,
    };

    private static readonly string[] DeniedCommandFragments = ["/ResetBase", @"SoftwareDistribution\DataStore"];

    /// <summary>파일 경로(정규화 전 입력도 가능)가 L1 거부 대상이면 참. 정규화 실패도 거부로 본다.</summary>
    public static bool IsDeniedPath(string path)
    {
        var normalized = PathNormalizer.Normalize(path);
        if (!normalized.IsValid)
        {
            return true;
        }

        var segments = PathNormalizer.GetSegments(normalized.Path!);
        foreach (var subtree in DeniedPathSubtrees)
        {
            if (Segments.IndexOfSequence(segments, subtree) >= 0)
            {
                return true;
            }
        }

        foreach (var exact in DeniedPathExact)
        {
            var index = Segments.IndexOfSequence(segments, exact);
            if (index >= 0 && index + exact.Length == segments.Length)
            {
                return true;
            }
        }

        foreach (var segment in segments)
        {
            if (DeniedLeafNames.Contains(segment))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>레지스트리 키가 L1 거부 대상이면 참. 정규화 실패도 거부로 본다.</summary>
    public static bool IsDeniedRegistryKey(string key)
    {
        var normalized = RegistryKeyNormalizer.Normalize(key);
        if (!normalized.IsValid)
        {
            return true;
        }

        var sub = RegistryKeyNormalizer.GetSubKeySegments(normalized.Key!);
        foreach (var prefix in DeniedRegistryPrefixes)
        {
            if (Segments.StartsWith(sub, prefix))
            {
                return true;
            }
        }

        if (Segments.StartsWith(sub, ServicesKeyPrefix) && sub.Length > ServicesKeyPrefix.Length)
        {
            return IsDeniedService(sub[ServicesKeyPrefix.Length]);
        }

        return false;
    }

    public static bool IsDeniedService(string serviceName) =>
        string.IsNullOrWhiteSpace(serviceName) || DeniedServices.Contains(serviceName.Trim());

    /// <summary>
    /// 예약 작업 경로(<c>\폴더\이름</c>)가 L1 거부 대상이면 참: <c>\Microsoft\</c> 아래 전부와 제품 자신의 폴더.
    /// <c>/</c>·앞 구분자 생략·<c>..</c>는 정규화하며 <c>..</c>·빈 경로는 거부한다.
    /// </summary>
    public static bool IsDeniedScheduledTask(string taskPath)
    {
        if (string.IsNullOrWhiteSpace(taskPath))
        {
            return true;
        }

        var parts = new List<string>();
        foreach (var part in taskPath.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim();
            if (p is "." or ".." || p.Length == 0)
            {
                return true;
            }

            parts.Add(p);
        }

        if (parts.Count == 0)
        {
            return true;
        }

        return string.Equals(parts[0], "Microsoft", StringComparison.OrdinalIgnoreCase)
            || string.Equals(parts[0], NimbusNames.ScheduledTaskFolder.TrimStart('\\'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>F-23이 켜기만 허용하는 예약 조각 모음 작업(modules.md 3.8절). \Microsoft\ 아래에서 유일한 예외다.</summary>
    public const string ScheduledDefragTaskPath = @"\Microsoft\Windows\Defrag\ScheduledDefrag";

    public static bool IsScheduledDefragTask(string taskPath) =>
        string.Equals(taskPath?.Trim(), ScheduledDefragTaskPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 예약 작업 사용 상태 변경이 L1에서 거부되는지. 거부 대상 작업은 항상 거부하되, <c>ScheduledDefrag</c>를 켜는 요청만 예외로 허용한다.
    /// 끄기 요청은 거부한다.
    /// </summary>
    public static bool IsDeniedTaskStateChange(string taskPath, bool enable) =>
        IsScheduledDefragTask(taskPath) ? !enable : IsDeniedScheduledTask(taskPath);

    /// <summary>defrag.exe 인수 하나가 금지된 전통 조각 모음 옵션(<c>/D</c>)이면 참.</summary>
    public static bool IsDeniedDefragArgument(string argument) =>
        string.Equals(argument?.Trim(), "/D", StringComparison.OrdinalIgnoreCase);

    /// <summary>명령줄에 금지 조각(<c>/ResetBase</c> 등)이 있으면 참.</summary>
    public static bool IsDeniedCommandLine(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return true;
        }

        foreach (var fragment in DeniedCommandFragments)
        {
            if (commandLine.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
