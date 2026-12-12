using Nimbus.Core.Platform;
using global::Windows.Win32;
using global::Windows.Win32.UI.WindowsAndMessaging;

namespace Nimbus.Platform.Windows.Info;

/// <summary>
/// SystemParametersInfoW로 시각 효과 5개를 읽고 쓴다(modules.md 3.8절 F-25). 쓰기는 SPIF_UPDATEINIFILE | SPIF_SENDCHANGE.
/// 다루는 항목은 <see cref="SystemParameterKind"/>에 있는 것뿐이다(글꼴 다듬기·UserPreferencesMask 쓰기는 금지).
/// </summary>
public sealed unsafe class WindowsSystemParameters : ISystemParameters
{
    private const SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS Persist =
        SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_UPDATEINIFILE | SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_SENDCHANGE;

    public bool Get(SystemParameterKind kind)
    {
        if (kind == SystemParameterKind.Animation)
        {
            var info = new ANIMATIONINFO { cbSize = (uint)sizeof(ANIMATIONINFO) };
            Check(PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETANIMATION, info.cbSize, &info, 0));
            return info.iMinAnimate != 0;
        }

        // 나머지는 모두 BOOL 하나를 pvParam으로 돌려준다.
        int value = 0;
        Check(PInvoke.SystemParametersInfo(GetAction(kind), 0, &value, 0));
        return value != 0;
    }

    public void Set(SystemParameterKind kind, bool enabled)
    {
        if (kind == SystemParameterKind.Animation)
        {
            var info = new ANIMATIONINFO { cbSize = (uint)sizeof(ANIMATIONINFO), iMinAnimate = enabled ? 1 : 0 };
            Check(PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETANIMATION, info.cbSize, &info, Persist));
            return;
        }

        // DRAGFULLWINDOWS는 uiParam으로, CLIENTAREAANIMATION·DROPSHADOW·UIEFFECTS는 pvParam 값 자체로 BOOL을 받는다.
        var flag = enabled ? 1u : 0u;
        var ok = kind == SystemParameterKind.DragFullWindows
            ? PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETDRAGFULLWINDOWS, flag, null, Persist)
            : PInvoke.SystemParametersInfo(SetAction(kind), 0, (void*)(nuint)flag, Persist);
        Check(ok);
    }

    public bool IsRemoteSession() => PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_REMOTESESSION) != 0;

    private static SYSTEM_PARAMETERS_INFO_ACTION GetAction(SystemParameterKind kind) => kind switch
    {
        SystemParameterKind.ClientAreaAnimation => SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION,
        SystemParameterKind.DropShadow => SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETDROPSHADOW,
        SystemParameterKind.DragFullWindows => SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETDRAGFULLWINDOWS,
        SystemParameterKind.UiEffects => SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETUIEFFECTS,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static SYSTEM_PARAMETERS_INFO_ACTION SetAction(SystemParameterKind kind) => kind switch
    {
        SystemParameterKind.ClientAreaAnimation => SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETCLIENTAREAANIMATION,
        SystemParameterKind.DropShadow => SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETDROPSHADOW,
        SystemParameterKind.UiEffects => SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETUIEFFECTS,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private static void Check(global::Windows.Win32.Foundation.BOOL ok)
    {
        if (!ok) throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
    }
}
