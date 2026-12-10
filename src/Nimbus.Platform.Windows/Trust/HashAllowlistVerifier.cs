using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using Nimbus.Core;
using Nimbus.Core.Platform;
using Nimbus.Core.Trust;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace Nimbus.Platform.Windows.Trust;

/// <summary>
/// 코드 서명 없는 배포의 신뢰 판정: 허용 경로 + 관리자 전용 ACL + trust-manifest.json SHA-256.
/// 검증한 파일은 FILE_SHARE_READ로 열어 둔 핸들을 결과에 담아 확인과 실행 사이 교체(TOCTOU)를 막는다.
/// 설계: docs/design/decisions/adr-001-unsigned-trust-model.md 3.1·3.3·3.4절(W-1~W-5, P-6·P-7).
/// </summary>
public sealed unsafe class HashAllowlistVerifier : IBinaryTrustVerifier
{
    public const string ManifestFileName = "trust-manifest.json";

    private readonly string _installRoot;
    private readonly IAdminOnlyAclChecker _aclChecker;
    private readonly IProcessInspector _processInspector;

    /// <param name="installRoot">허용 설치 폴더. 기본은 <c>%ProgramFiles%\Nimbus</c>.</param>
    public HashAllowlistVerifier(string? installRoot = null, IAdminOnlyAclChecker? aclChecker = null, IProcessInspector? processInspector = null)
    {
        string root = installRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), NimbusNames.ProductFolderName);
        _installRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        _aclChecker = aclChecker ?? new WindowsAclChecker();
        _processInspector = processInspector ?? new Info.WindowsProcessInspector();
    }

    public TrustResult VerifyFile(string fullPath, TrustPurpose purpose)
    {
        // W-1(어휘 검사): 열기 전에 설치 폴더 아래인지 먼저 본다.
        string path;
        try
        {
            path = Path.GetFullPath(fullPath);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return Fail(TrustFailure.PathNotAllowed);
        }

        if (!IsUnder(path, _installRoot))
            return Fail(TrustFailure.PathNotAllowed, path);

        SafeFileHandle handle;
        try
        {
            handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return Fail(TrustFailure.FileNotFound, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Fail(TrustFailure.FileNotFound, path);
        }

        bool success = false;
        try
        {
            // W-1(핸들 기준): 심볼릭 링크·정션·8.3 이름을 푼 최종 경로로 다시 비교한다.
            string? finalPath = GetFinalPath(handle);
            string? finalRoot = ResolveDirectory(_installRoot);
            if (finalPath is null || finalRoot is null || !IsUnder(finalPath, finalRoot))
                return Fail(TrustFailure.PathNotAllowed, finalPath ?? path);

            // W-2: 파일과 상위 폴더 체인이 관리자 전용이어야 한다.
            if (!_aclChecker.IsAdminOnlyChain(finalPath, finalRoot))
                return Fail(TrustFailure.AclNotAdminOnly, finalPath);

            // W-5: 허용 목록 파일도 같은 검사를 통과하는 위치에 있어야 한다.
            string manifestPath = Path.Combine(finalRoot, ManifestFileName);
            if (!_aclChecker.IsAdminOnlyChain(manifestPath, finalRoot))
                return Fail(TrustFailure.AclNotAdminOnly, finalPath);

            if (!TryLoadManifest(manifestPath, out Dictionary<string, string>? files))
                return Fail(TrustFailure.ManifestInvalid, finalPath);

            string relative = Path.GetRelativePath(finalRoot, finalPath).Replace('/', '\\');
            if (!files.TryGetValue(relative, out string? expectedHash))
                return Fail(TrustFailure.NotInAllowlist, finalPath);

            if (!PurposeAccepts(purpose, relative))
                return Fail(TrustFailure.PurposeMismatch, finalPath);

            // W-3: 열어 둔 핸들에서 해시를 계산한다.
            string actual = ComputeSha256(handle);
            if (!string.Equals(actual, expectedHash, StringComparison.OrdinalIgnoreCase))
                return new TrustResult(false, TrustFailure.HashMismatch, finalPath, actual, null);

            success = true;
            return new TrustResult(true, TrustFailure.None, finalPath, actual, handle); // W-4: 호출자가 핸들을 유지한다.
        }
        finally
        {
            if (!success)
                handle.Dispose();
        }
    }

    public TrustResult VerifyProcess(int processId, TrustPurpose purpose)
    {
        ProcessInfo? info = _processInspector.Query(processId);
        if (info?.ImagePath is null)
            return Fail(TrustFailure.ProcessUnavailable);

        TrustResult result = VerifyFile(info.ImagePath, purpose);
        // 실행 중 프로세스에서는 핸들을 고정할 필요가 없다(이미 실행 중).
        result.PinnedHandle?.Dispose();
        return result with { PinnedHandle = null };
    }

    private static TrustResult Fail(TrustFailure failure, string? path = null) => new(false, failure, path, null, null);

    private static bool IsUnder(string path, string root)
    {
        string prefix = root + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>목적별 기대 파일. UpdateInstaller는 설치 폴더 안 허용 목록 파일이면 모두 허용한다.</summary>
    private static bool PurposeAccepts(TrustPurpose purpose, string relativePath)
    {
        string? expected = purpose switch
        {
            TrustPurpose.ElevatedWorker => "Nimbus.Elevated.exe",
            TrustPurpose.ScheduledCleaner => "Nimbus.Scheduled.exe",
            TrustPurpose.UiClient => "Nimbus.Ui.exe",
            _ => null,
        };
        return expected is null || string.Equals(relativePath, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryLoadManifest(string manifestPath, out Dictionary<string, string> files)
    {
        files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            byte[] bytes = File.ReadAllBytes(manifestPath);
            using JsonDocument doc = JsonDocument.Parse(bytes);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schemaVersion", out JsonElement version)
                || version.ValueKind != JsonValueKind.Number || version.GetInt32() != 1
                || !root.TryGetProperty("files", out JsonElement filesElement)
                || filesElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            foreach (JsonProperty entry in filesElement.EnumerateObject())
            {
                string key = entry.Name.Replace('/', '\\');
                // 설치 폴더 상대 경로만 허용: 절대 경로·.. ·빈 키 거부.
                if (key.Length == 0 || Path.IsPathRooted(key) || key.Contains(':') || key.Split('\\').Contains(".."))
                    return false;
                if (entry.Value.ValueKind != JsonValueKind.String)
                    return false;
                string? hash = entry.Value.GetString();
                if (hash is null || hash.Length != 64 || !IsHex(hash))
                    return false;
                files[key] = hash;
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    private static bool IsHex(string s)
    {
        foreach (char c in s)
        {
            if (!char.IsAsciiHexDigit(c))
                return false;
        }
        return true;
    }

    private static string ComputeSha256(SafeFileHandle handle)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[81920];
        long offset = 0;
        int read;
        while ((read = RandomAccess.Read(handle, buffer, offset)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            offset += read;
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string? GetFinalPath(SafeFileHandle handle)
    {
        bool added = false;
        handle.DangerousAddRef(ref added);
        try
        {
            HANDLE h = new(handle.DangerousGetHandle());
            for (uint capacity = 512; capacity <= 65536; capacity *= 2)
            {
                char[] buffer = new char[capacity];
                fixed (char* p = buffer)
                {
                    uint length = PInvoke.GetFinalPathNameByHandle(h, new PWSTR(p), capacity, GETFINALPATHNAMEBYHANDLE_FLAGS.FILE_NAME_NORMALIZED | GETFINALPATHNAMEBYHANDLE_FLAGS.VOLUME_NAME_DOS);
                    if (length == 0)
                        return null;
                    if (length < capacity)
                        return StripExtendedPrefix(new string(p, 0, (int)length));
                    capacity = Math.Max(capacity, length); // 다음 반복에서 두 배가 되어 필요한 크기(length)를 넘는다.
                }
            }
            return null;
        }
        finally
        {
            if (added)
                handle.DangerousRelease();
        }
    }

    /// <summary>폴더를 열어 최종 경로(링크 해소)를 얻는다. 폴더가 없으면 null.</summary>
    private static string? ResolveDirectory(string directory)
    {
        // 폴더는 FILE_FLAG_BACKUP_SEMANTICS로만 열 수 있다(.NET File.OpenHandle은 폴더를 열지 못한다).
        HANDLE raw;
        fixed (char* p = directory)
        {
            raw = PInvoke.CreateFile(
                new PCWSTR(p), 0,
                FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
                null, FILE_CREATION_DISPOSITION.OPEN_EXISTING, FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS, default);
        }

        if (raw == HANDLE.INVALID_HANDLE_VALUE)
            return null;

        using var h = new SafeFileHandle(raw, ownsHandle: true);
        return GetFinalPath(h) is { } finalPath ? Path.TrimEndingDirectorySeparator(finalPath) : null;
    }

    private static string StripExtendedPrefix(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal))
            return @"\\" + path[8..];
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return path[4..];
        return path;
    }
}
