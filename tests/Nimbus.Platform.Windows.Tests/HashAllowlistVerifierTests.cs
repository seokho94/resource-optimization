using System.Security.Cryptography;
using System.Text;
using Nimbus.Core.Trust;
using Nimbus.Platform.Windows.Trust;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

public sealed class HashAllowlistVerifierTests : IDisposable
{
    private const string ZeroHash = "0000000000000000000000000000000000000000000000000000000000000000";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "NimbusTrust_" + Guid.NewGuid().ToString("N"), "Nimbus");

    public HashAllowlistVerifierTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);

    private sealed class FakeAcl(bool adminOnly) : IAdminOnlyAclChecker
    {
        public bool IsAdminOnlyChain(string fullPath, string stopAtDirectory) => adminOnly;
    }

    private string WriteFile(string name, string content)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, content);
        return path;
    }

    private static string Sha256(string content) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private void WriteManifest(params (string Name, string Hash)[] files)
    {
        string entries = string.Join(",", files.Select(f => $"\"{f.Name}\":\"{f.Hash}\""));
        File.WriteAllText(Path.Combine(_root, "trust-manifest.json"), $"{{\"schemaVersion\":1,\"buildId\":\"t\",\"files\":{{{entries}}}}}");
    }

    private HashAllowlistVerifier Verifier(bool adminOnly) => new(_root, new FakeAcl(adminOnly));

    [Fact]
    public void MatchingHash_InAdminOnlyRoot_IsTrusted_AndPinsHandle()
    {
        string path = WriteFile("Nimbus.Elevated.exe", "worker-binary");
        WriteManifest(("Nimbus.Elevated.exe", Sha256("worker-binary")));

        TrustResult result = Verifier(adminOnly: true).VerifyFile(path, TrustPurpose.ElevatedWorker);

        Assert.True(result.IsTrusted);
        Assert.Equal(TrustFailure.None, result.Failure);
        Assert.NotNull(result.PinnedHandle);
        // 핸들이 열려 있는 동안 다른 쓰기 접근은 막혀야 한다(확인과 실행 사이 교체 방지).
        Assert.ThrowsAny<IOException>(() => File.OpenHandle(path, FileMode.Open, FileAccess.Write, FileShare.None));
        result.PinnedHandle!.Dispose();
    }

    [Fact]
    public void HashMismatch_IsRejected()
    {
        string path = WriteFile("Nimbus.Elevated.exe", "tampered");
        WriteManifest(("Nimbus.Elevated.exe", Sha256("original")));

        TrustResult result = Verifier(adminOnly: true).VerifyFile(path, TrustPurpose.ElevatedWorker);

        Assert.False(result.IsTrusted);
        Assert.Equal(TrustFailure.HashMismatch, result.Failure);
        Assert.Null(result.PinnedHandle);
    }

    [Fact]
    public void PathOutsideAllowedRoot_IsRejected()
    {
        string outside = Path.Combine(Path.GetTempPath(), "NimbusOutside_" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllText(outside, "x");
        try
        {
            WriteManifest(("Nimbus.Elevated.exe", Sha256("x")));
            TrustResult result = Verifier(adminOnly: true).VerifyFile(outside, TrustPurpose.ElevatedWorker);

            Assert.False(result.IsTrusted);
            Assert.Equal(TrustFailure.PathNotAllowed, result.Failure);
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void DotDotEscape_IsRejected()
    {
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(_root)!, "evil.exe"), "x");

        TrustResult result = Verifier(adminOnly: true).VerifyFile(Path.Combine(_root, "..", "evil.exe"), TrustPurpose.UpdateInstaller);

        Assert.Equal(TrustFailure.PathNotAllowed, result.Failure);
    }

    [Fact]
    public void SiblingFolderWithSamePrefix_IsRejected()
    {
        // ...\Nimbus 와 ...\NimbusEvil 은 접두 문자열이 같지만 다른 폴더다.
        string evilDir = _root + "Evil";
        Directory.CreateDirectory(evilDir);
        string path = Path.Combine(evilDir, "Nimbus.Elevated.exe");
        File.WriteAllText(path, "x");

        Assert.Equal(TrustFailure.PathNotAllowed, Verifier(true).VerifyFile(path, TrustPurpose.ElevatedWorker).Failure);
    }

    [Fact]
    public void UserWritableAcl_IsRejected_WithRealChecker()
    {
        // 임시 폴더는 현재 사용자가 소유·쓰기 가능하므로 실제 ACL 검사기는 거부해야 한다.
        string path = WriteFile("Nimbus.Elevated.exe", "worker-binary");
        WriteManifest(("Nimbus.Elevated.exe", Sha256("worker-binary")));

        var verifier = new HashAllowlistVerifier(_root, new WindowsAclChecker());
        TrustResult result = verifier.VerifyFile(path, TrustPurpose.ElevatedWorker);

        Assert.False(result.IsTrusted);
        Assert.Equal(TrustFailure.AclNotAdminOnly, result.Failure);
    }

    [Fact]
    public void UserWritableAcl_IsRejected_EvenIfHashMatches()
    {
        string path = WriteFile("Nimbus.Elevated.exe", "worker-binary");
        WriteManifest(("Nimbus.Elevated.exe", Sha256("worker-binary")));

        TrustResult result = Verifier(adminOnly: false).VerifyFile(path, TrustPurpose.ElevatedWorker);

        Assert.Equal(TrustFailure.AclNotAdminOnly, result.Failure);
    }

    [Fact]
    public void FileNotInManifest_IsRejected()
    {
        string path = WriteFile("Other.exe", "x");
        WriteManifest(("Nimbus.Elevated.exe", Sha256("x")));

        Assert.Equal(TrustFailure.NotInAllowlist, Verifier(true).VerifyFile(path, TrustPurpose.UpdateInstaller).Failure);
    }

    [Fact]
    public void WrongPurpose_IsRejected()
    {
        string path = WriteFile("Nimbus.Scheduled.exe", "x");
        WriteManifest(("Nimbus.Scheduled.exe", Sha256("x")));

        Assert.Equal(TrustFailure.PurposeMismatch, Verifier(true).VerifyFile(path, TrustPurpose.ElevatedWorker).Failure);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"schemaVersion\":2,\"files\":{}}")]
    [InlineData("{\"schemaVersion\":1,\"files\":{\"..\\\\evil.exe\":\"" + ZeroHash + "\"}}")]
    [InlineData("{\"schemaVersion\":1,\"files\":{\"C:\\\\evil.exe\":\"" + ZeroHash + "\"}}")]
    [InlineData("{\"schemaVersion\":1,\"files\":{\"a.exe\":\"short\"}}")]
    public void InvalidManifest_IsRejected(string manifest)
    {
        string path = WriteFile("a.exe", "x");
        File.WriteAllText(Path.Combine(_root, "trust-manifest.json"), manifest);

        Assert.Equal(TrustFailure.ManifestInvalid, Verifier(true).VerifyFile(path, TrustPurpose.UpdateInstaller).Failure);
    }

    [Fact]
    public void MissingFile_IsReported()
    {
        WriteManifest();

        Assert.Equal(TrustFailure.FileNotFound,
            Verifier(true).VerifyFile(Path.Combine(_root, "none.exe"), TrustPurpose.UpdateInstaller).Failure);
    }
}
