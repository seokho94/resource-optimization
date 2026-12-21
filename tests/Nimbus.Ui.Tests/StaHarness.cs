using System.Diagnostics;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;

namespace Nimbus.Ui.Tests;

/// <summary>
/// WPF 창을 만드는 테스트용 STA 스레드 하나(프로세스당 Application은 하나뿐이다)와, 레이아웃을 한 번 돌리며
/// 바인딩 오류(PresentationTraceSources)·예외를 모으는 도구. 창은 화면에 표시하지 않는다.
/// </summary>
internal static class StaHarness
{
    private static readonly Lazy<Dispatcher> Ui = new(Start);

    private static Dispatcher Start()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            // 실제 앱(App.xaml)처럼 Fluent 테마를 켠다. 디자인 시스템 스타일이 Fluent 기본 스타일(AccentButtonStyle 등)을 이어받는다.
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown, ThemeMode = ThemeMode.Light };
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Nimbus.Ui.Tests STA" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    }

    public static T Invoke<T>(Func<T> body) => Ui.Value.Invoke(body);

    /// <summary>바인딩 오류를 모으는 수신기. XAML 바인딩 실패는 예외가 아니라 이 추적 출력으로만 나온다.</summary>
    private sealed class CollectingListener : TraceListener
    {
        private readonly List<string> _messages = [];

        public List<string> Messages
        {
            get
            {
                lock (_messages)
                    return [.. _messages];
            }
        }

        public override void Write(string? message) => Add(message);

        public override void WriteLine(string? message) => Add(message);

        private void Add(string? message)
        {
            if (!string.IsNullOrWhiteSpace(message))
                lock (_messages)
                    _messages.Add(message.Trim());
        }
    }

    /// <summary>본문을 실행하는 동안 바인딩 오류와 예외를 모아 문자열 목록으로 돌려준다. 비어 있으면 정상. 요소 생성(InitializeComponent)도 본문에 넣는다.</summary>
    public static IReadOnlyList<string> Collect(string label, Action body)
    {
        var listener = new CollectingListener();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        var errors = new List<string>();
        try
        {
            body();
        }
        catch (Exception ex) when (ex is InvalidOperationException or XamlParseException or ArgumentException)
        {
            errors.Add($"{label}: 예외 {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            PresentationTraceSources.DataBindingSource.Listeners.Remove(listener);
        }

        errors.AddRange(listener.Messages.Select(m => $"{label}: 바인딩 {m}"));
        return errors;
    }

    /// <summary>요소를 화면에 표시하지 않고 Measure/Arrange를 한 번 돌린다(템플릿·바인딩이 이때 만들어진다).</summary>
    public static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(1280, 720));
        element.Arrange(new Rect(0, 0, 1280, 720));
        element.UpdateLayout();
        // 지연 바인딩이 처리되도록 디스패처의 대기 작업을 비운다.
        element.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }
}
