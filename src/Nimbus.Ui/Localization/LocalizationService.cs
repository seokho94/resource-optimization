using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace Nimbus.Ui.Localization;

/// <summary>
/// resx 문자열을 키로 조회하고, 언어를 바꾸면 바인딩을 갱신하는 서비스.
/// XAML에서는 <c>{Binding [Key], Source={x:Static loc:LocalizationService.Instance}}</c>로 쓴다.
/// </summary>
public sealed class LocalizationService : INotifyPropertyChanged
{
    public static readonly CultureInfo Korean = CultureInfo.GetCultureInfo("ko-KR");
    public static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    /// <summary>앱 전체가 공유하는 인스턴스. 테스트는 생성자를 직접 호출한다.</summary>
    public static LocalizationService Instance { get; } = new();

    private readonly ResourceManager _resources;
    private CultureInfo _culture;

    public LocalizationService()
        : this(new ResourceManager("Nimbus.Ui.Resources.Strings", typeof(LocalizationService).Assembly), DefaultCulture())
    {
    }

    public LocalizationService(ResourceManager resources, CultureInfo culture)
    {
        _resources = resources;
        _culture = culture;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public CultureInfo Culture
    {
        get => _culture;
        set
        {
            if (Equals(_culture, value))
            {
                return;
            }
            _culture = value;
            // 인덱서 바인딩 전체 갱신("Item[]")
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Culture)));
        }
    }

    /// <summary>키에 해당하는 현재 언어의 문자열. 없으면 키를 그대로 돌려준다.</summary>
    public string this[string key] => _resources.GetString(key, _culture) ?? key;

    /// <summary>지정한 언어로 조회한다(언어 선택 목록처럼 현재 언어와 무관하게 표시할 때).</summary>
    public string GetString(string key, CultureInfo culture) => _resources.GetString(key, culture) ?? key;

    private static CultureInfo DefaultCulture() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ko" ? Korean : English;
}