using Nimbus.Core.Platform;
using Nimbus.Platform.Windows.Trust;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

public class SignatureInspectorTests
{
    private readonly WinVerifyTrustInspector _inspector = new();

    [Fact]
    public void SignedSystemFile_ReturnsMicrosoftPublisher()
    {
        string path = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Assert.True(File.Exists(path));

        SignatureInfo info = _inspector.GetSigner(path);

        Assert.Equal(SignatureStatus.Signed, info.Status);
        Assert.Contains("Microsoft", info.PublisherName);
        Assert.False(string.IsNullOrEmpty(info.Thumbprint));
    }

    [Fact]
    public void CatalogSignedDll_ReturnsMicrosoftPublisher()
    {
        // kernel32.dll은 카탈로그 서명이라 카탈로그 조회 경로를 확인한다.
        SignatureInfo info = _inspector.GetSigner(Path.Combine(Environment.SystemDirectory, "kernel32.dll"));

        Assert.Equal(SignatureStatus.Signed, info.Status);
        Assert.Contains("Microsoft", info.PublisherName);
    }

    [Fact]
    public void UnsignedTempFile_ReturnsUnsigned()
    {
        string path = Path.Combine(Path.GetTempPath(), "NimbusUnsigned_" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllText(path, "not a pe file");
        try
        {
            SignatureInfo info = _inspector.GetSigner(path);

            Assert.Equal(SignatureStatus.Unsigned, info.Status);
            Assert.Null(info.PublisherName);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void MissingFile_IsInvalid()
    {
        SignatureInfo info = _inspector.GetSigner(Path.Combine(Path.GetTempPath(), "nimbus_missing_" + Guid.NewGuid().ToString("N")));

        Assert.Equal(SignatureStatus.Invalid, info.Status);
    }
}
