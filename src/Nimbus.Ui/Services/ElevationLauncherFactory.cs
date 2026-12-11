using System.IO;
using Nimbus.Core.Trust;
using Nimbus.Platform.Windows.Info;
using Nimbus.Platform.Windows.Trust;

namespace Nimbus.Ui.Services;

public static class ElevationLauncherFactory
{
    public const string WorkerFileName = "Nimbus.Elevated.exe";

    /// <summary>Release: <c>%ProgramFiles%\Nimbus\Nimbus.Elevated.exe</c>를 허용 목록으로 검증. Debug: 빌드 출력 폴더의 작업자 허용.</summary>
    public static ElevationLauncher CreateDefault()
    {
        var inspector = new WindowsProcessInspector();
        IBinaryTrustVerifier verifier;
        string workerPath;
#if DEBUG
        verifier = new DevelopmentTrustVerifier(processInspector: inspector);
        workerPath = FindDevelopmentWorker();
#else
        verifier = new HashAllowlistVerifier(processInspector: inspector);
        workerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Nimbus.Core.NimbusNames.ProductFolderName, WorkerFileName);
#endif
        return new ElevationLauncher(verifier, new ShellExecuteElevatedStarter(), inspector, workerPath);
    }

#if DEBUG
    /// <summary>실행 폴더 옆, 없으면 출력 루트(artifacts) 아래에서 가장 최근에 빌드된 작업자. 없으면 검증 단계에서 실패하도록 실행 폴더 옆 경로를 돌려준다.</summary>
    private static string FindDevelopmentWorker()
    {
        string beside = Path.Combine(AppContext.BaseDirectory, WorkerFileName);
        if (File.Exists(beside))
            return beside;

        string root = DevelopmentTrustVerifier.FindDefaultOutputRoot();
        return Directory.Exists(root)
            ? Directory.EnumerateFiles(root, WorkerFileName, SearchOption.AllDirectories)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault() ?? beside
            : beside;
    }
#endif
}
