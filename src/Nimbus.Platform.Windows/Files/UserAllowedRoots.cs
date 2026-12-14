using Nimbus.Core.Paths;

namespace Nimbus.Platform.Windows.Files;

/// <summary>사용자 범위 허용 루트의 실제 경로 해석(AllowedRootCatalog 문서의 환경 변수 표기를 확장). 시스템 범위 루트는 상승 작업자 몫이라 넣지 않는다.</summary>
public static class UserAllowedRoots
{
    public static AllowedRootSet Resolve()
    {
        string local = FromEnvironment("LOCALAPPDATA", Environment.SpecialFolder.LocalApplicationData);
        string roaming = FromEnvironment("APPDATA", Environment.SpecialFolder.ApplicationData);
        string temp = Path.GetTempPath();
        var map = new Dictionary<AllowedRootId, IReadOnlyList<string>>();
        void Add(AllowedRootId id, params string[] paths)
        {
            var valid = paths.Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathRooted(p)).Select(Path.GetFullPath).ToArray();
            if (valid.Length > 0)
                map[id] = valid;
        }

        Add(AllowedRootId.UserTemp, Path.TrimEndingDirectorySeparator(temp));
        Add(AllowedRootId.WerUser,
            Path.Combine(local, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(local, @"Microsoft\Windows\WER\ReportQueue"));
        Add(AllowedRootId.ExplorerCache, Path.Combine(local, @"Microsoft\Windows\Explorer"));
        Add(AllowedRootId.LocalAppData, local);
        Add(AllowedRootId.RoamingAppData, roaming);
        return AllowedRootSet.Create(map);
    }

    /// <summary>환경 변수가 있으면 그 값을 쓴다(로그온 때 설정된 값. 측정 스크립트가 폴더를 샌드박스로 돌릴 수 있다). 없으면 알려진 폴더.</summary>
    private static string FromEnvironment(string variable, Environment.SpecialFolder fallback)
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(value) ? Environment.GetFolderPath(fallback) : value;
    }
}
