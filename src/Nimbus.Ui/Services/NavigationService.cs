using Nimbus.Ui.ViewModels;

namespace Nimbus.Ui.Services;

/// <summary>페이지 전환 서비스. 셸과 각 페이지가 같은 인스턴스로 현재 페이지를 바꾸고 알림을 받는다.</summary>
public interface INavigationService
{
    PageId Current { get; }

    event Action<PageId>? Navigated;

    void Navigate(PageId page);
}

public sealed class NavigationService : INavigationService
{
    public PageId Current { get; private set; } = PageId.Home;

    public event Action<PageId>? Navigated;

    public void Navigate(PageId page)
    {
        if (Current == page)
        {
            return;
        }
        Current = page;
        Navigated?.Invoke(page);
    }
}
