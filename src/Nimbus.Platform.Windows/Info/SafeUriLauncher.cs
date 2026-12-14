using System.Runtime.InteropServices;

namespace Nimbus.Platform.Windows.Info;

/// <summary>기본 브라우저로 https 안내 문서를 연다. 다른 스킴·파일 경로는 거부해 임의 실행 경로가 되지 않게 한다.</summary>
public static partial class SafeUriLauncher
{
    private const int SwShowNormal = 1;
    private const int ShellExecuteSuccessAbove = 32;

    [LibraryImport("shell32.dll", EntryPoint = "ShellExecuteW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint ShellExecute(nint hwnd, string? operation, string file, string? parameters, string? directory, int show);

    /// <summary>https 주소만 연다. 열었으면 true.</summary>
    public static bool TryOpenHttps(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Scheme != Uri.UriSchemeHttps)
            return false;
        return ShellExecute(0, "open", uri.AbsoluteUri, null, null, SwShowNormal) > ShellExecuteSuccessAbove;
    }
}
