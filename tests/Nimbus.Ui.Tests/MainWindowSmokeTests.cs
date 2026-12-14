using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using Nimbus.Core.Licensing;
using Nimbus.Definitions;
using Nimbus.Engine.Abstractions;
using Nimbus.Core.Contracts;
using Nimbus.Engine.Model;
using Nimbus.Ui.Services.Orchestration;
using Nimbus.Storage;
using Nimbus.Testing.Fakes;
using Nimbus.Ui.Services;
using Nimbus.Ui.ViewModels;
using Nimbus.Ui.Views;
using Xunit;

namespace Nimbus.Ui.Tests;

/// <summary>
/// 단위 테스트가 모두 통과해도 XAML 바인딩 오류로 앱이 시작하자마자 죽은 일을 막는다(m1-report 위험 3).
/// 실제 구성(AppComposition·ShellComposition)의 ShellViewModel로 MainWindow를 만들고 모든 PageId를 돌며 레이아웃한다.
/// </summary>
public sealed class MainWindowSmokeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nimbus-smoke-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class NoopChannel : IElevatedBatchChannel
    {
        public Task<ElevatedBatchResult> ApplyBatchAsync(ApplyBatchPayload payload, Action<IpcProgress>? onProgress, CancellationToken ct) =>
            Task.FromResult(new ElevatedBatchResult(ElevatedBatchStatus.Completed, new IpcResponse { Seq = 1, Ok = true }));
    }

    private ShellViewModel CreateShell(INavigationService navigation, bool onboardingCompleted)
    {
        var env = new ModuleTestEnvironment();
        var app = AppComposition.Create(new AppCompositionInputs(
            env.CreateScanContext, _ => env.CreateMutationContext(), env.CreatePreviewContext(),
            new HistoryStore(Path.Combine(_root, "history")), new NoopChannel(), env.Clock,
            new DefinitionBootstrapResult(DefinitionSource.Builtin, false, []), new EmptyHistoryService()));
        return ShellComposition.Create(app, new EmptyHomeStatusSource(), navigation,
            new MemorySettingsStore { Current = new Nimbus.Ui.Services.UserSettings { OnboardingCompleted = onboardingCompleted } },
            new NoopThemeApplier(), new LocalLicenseProvider());
    }

    [Fact]
    public void Onboarding_window_lays_out_without_binding_errors()
    {
        var errors = StaHarness.Invoke(() => StaHarness.Collect("온보딩", () =>
        {
            var window = new MainWindow { DataContext = CreateShell(new NavigationService(), onboardingCompleted: false) };
            StaHarness.Layout(window);
        }));

        Assert.Empty(errors);
    }

    [Fact]
    public void Every_PageId_lays_out_without_binding_errors()
    {
        // PageId 전체를 순회하므로 M2에서 페이지가 추가되면 이 테스트가 자동으로 새 페이지도 돈다.
        var errors = StaHarness.Invoke(() =>
        {
            var navigation = new NavigationService();
            MainWindow? window = null;
            var all = new List<string>(StaHarness.Collect("초기", () =>
            {
                window = new MainWindow { DataContext = CreateShell(navigation, onboardingCompleted: true) };
                StaHarness.Layout(window);
            }));
            foreach (PageId page in Enum.GetValues<PageId>())
            {
                all.AddRange(StaHarness.Collect($"PageId.{page}", () =>
                {
                    // 같은 페이지로의 이동은 무시되므로 다른 페이지를 거쳐 매번 실제 전환이 일어나게 한다.
                    navigation.Navigate(page == PageId.Settings ? PageId.Home : PageId.Settings);
                    navigation.Navigate(page);
                    StaHarness.Layout(window!);
                }));
            }
            return all;
        });

        Assert.Empty(errors);
    }

    /// <summary>검사가 실제로 실패를 잡는지 확인한다: 읽기 전용 속성에 Run.Text TwoWay 바인딩(실제로 앱을 죽인 유형).</summary>
    [Fact]
    public void Violation_sample_Run_Text_TwoWay_binding_is_reported()
    {
        const string xaml = """
            <TextBlock xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <Run Text="{Binding ReadOnlyText, Mode=TwoWay}" />
            </TextBlock>
            """;

        var errors = StaHarness.Invoke(() => StaHarness.Collect("위반 샘플", () =>
        {
            var block = (TextBlock)XamlReader.Parse(xaml);
            block.DataContext = new ReadOnlyHolder();
            StaHarness.Layout(block);
        }));

        Assert.NotEmpty(errors);
    }

    /// <summary>존재하지 않는 속성 바인딩도 수신기가 잡는지(경고 수준 수집 확인).</summary>
    [Fact]
    public void Violation_sample_missing_property_binding_is_reported()
    {
        var errors = StaHarness.Invoke(() => StaHarness.Collect("없는 속성", () =>
        {
            var block = new TextBlock { DataContext = new ReadOnlyHolder() };
            block.SetBinding(TextBlock.TextProperty, new Binding("NoSuchProperty"));
            StaHarness.Layout(block);
        }));

        Assert.NotEmpty(errors);
    }

    private sealed class ReadOnlyHolder
    {
        public string ReadOnlyText => "읽기 전용";
    }
}
