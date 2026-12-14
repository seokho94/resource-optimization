using Nimbus.Engine.Abstractions;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Nimbus.Platform.Windows.Notifications;

/// <summary>
/// 알림 센터 토스트(F-19 정리 완료). Native AOT와 호환되도록 WinRT 프로젝션·COM 활성화 없이 Shell_NotifyIcon 풍선 알림(NIF_INFO)을 쓴다.
/// Windows 10·11은 이 알림을 토스트로 표시하고 알림 센터에 남긴다. 메시지 전용 창 하나와 트레이 아이콘 하나를 잠깐 만들었다 지운다.
/// 실패는 삼킨다(정리 결과가 알림 때문에 바뀌면 안 된다).
/// </summary>
public sealed unsafe class WindowsToastNotifier : IToastNotifier
{
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(4);

    public void Show(string title, string message)
    {
        HWND window = default;
        bool added = false;
        NOTIFYICONDATAW data = default;
        try
        {
            window = PInvoke.CreateWindowEx(0, "STATIC", "NimbusToast", 0, 0, 0, 0, 0, HWND.HWND_MESSAGE, null, null, null);
            if (window.IsNull)
                return;

            data.cbSize = (uint)sizeof(NOTIFYICONDATAW);
            data.hWnd = window;
            data.uID = 1;
            data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_INFO;
            data.hIcon = PInvoke.LoadIcon(default, PInvoke.IDI_APPLICATION);
            data.dwInfoFlags = NOTIFY_ICON_INFOTIP_FLAGS.NIIF_INFO;
            Copy(data.szTip.AsSpan(), "Nimbus");
            Copy(data.szInfoTitle.AsSpan(), title);
            Copy(data.szInfo.AsSpan(), message);

            added = PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in data);
            if (added)
                Thread.Sleep(Linger);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // 알림 실패는 무시한다.
        }
        finally
        {
            if (added)
                PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in data);
            if (!window.IsNull)
                PInvoke.DestroyWindow(window);
        }
    }

    private static void Copy(Span<char> destination, string text)
    {
        int length = Math.Min(text.Length, destination.Length - 1);
        text.AsSpan(0, length).CopyTo(destination);
        destination[length] = '\0';
    }
}
