using System.Diagnostics;
using System.Windows;

namespace Nimbus.Ui.Services;

/// <summary>클립보드 쓰기. 화면은 이 인터페이스로만 복사하므로 테스트에서 가짜로 바꿀 수 있다.</summary>
public interface IClipboardService
{
    void SetText(string text);
}

/// <summary>고정된 링크(Store 등)를 연다. 실행·설치는 하지 않는다.</summary>
public interface ILinkLauncher
{
    void Open(string uri);
}

public sealed class WpfClipboardService : IClipboardService
{
    public void SetText(string text) => Clipboard.SetText(text);
}

/// <summary>ms-windows-store / https 링크만 셸로 연다.</summary>
public sealed class ShellLinkLauncher : ILinkLauncher
{
    public void Open(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed)
            || parsed.Scheme is not ("ms-windows-store" or "https"))
        {
            throw new ArgumentException("허용되지 않은 링크 형식입니다.", nameof(uri));
        }
#pragma warning disable RS0030 // 허용 스킴(ms-windows-store/https)만 위에서 검증한 링크를 셸에 넘긴다. 실행 파일 경로가 아니다.
        Process.Start(new ProcessStartInfo(parsed.AbsoluteUri) { UseShellExecute = true })?.Dispose();
#pragma warning restore RS0030
    }
}
