using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.System.Services;

namespace Nimbus.Platform.Windows.Services;

/// <summary>서비스 제어 관리자(SCM)로 서비스 상태와 시작 유형을 읽는다. 읽기 전용 권한만 연다.</summary>
public sealed unsafe class WindowsServiceControl : IServiceControl
{
    public ServiceStatus? Query(string serviceName)
    {
        if (string.IsNullOrWhiteSpace(serviceName) || serviceName.Length > 256 || serviceName.AsSpan().IndexOfAny('\\', '/') >= 0)
            return null;

        using var scm = PInvoke.OpenSCManager(null, null, (uint)PInvoke.SC_MANAGER_CONNECT);
        if (scm.IsInvalid)
            return null;

        using var service = PInvoke.OpenService(scm, serviceName, (uint)(PInvoke.SERVICE_QUERY_STATUS | PInvoke.SERVICE_QUERY_CONFIG));
        if (service.IsInvalid)
            return null;

        return new ServiceStatus(serviceName, ReadState(service), ReadStartType(service));
    }

    private static ServiceRunState ReadState(CloseServiceHandleSafeHandle service)
    {
        SERVICE_STATUS_PROCESS status;
        uint needed;
        if (!PInvoke.QueryServiceStatusEx(new SC_HANDLE(service.DangerousGetHandle()), SC_STATUS_TYPE.SC_STATUS_PROCESS_INFO, (byte*)&status, (uint)sizeof(SERVICE_STATUS_PROCESS), &needed))
            return ServiceRunState.Unknown;

        return MapState((uint)status.dwCurrentState);
    }

    internal static ServiceRunState MapState(uint state) => state switch
    {
        1 => ServiceRunState.Stopped,
        2 => ServiceRunState.StartPending,
        3 => ServiceRunState.StopPending,
        4 => ServiceRunState.Running,
        5 => ServiceRunState.ContinuePending,
        6 => ServiceRunState.PausePending,
        7 => ServiceRunState.Paused,
        _ => ServiceRunState.Unknown,
    };

    internal static ServiceStartType MapStartType(uint start, bool delayed) => start switch
    {
        0 => ServiceStartType.Boot,
        1 => ServiceStartType.System,
        2 => delayed ? ServiceStartType.AutomaticDelayed : ServiceStartType.Automatic,
        3 => ServiceStartType.Manual,
        4 => ServiceStartType.Disabled,
        _ => ServiceStartType.Unknown,
    };

    private static ServiceStartType ReadStartType(CloseServiceHandleSafeHandle service)
    {
        uint needed;
        PInvoke.QueryServiceConfig(service, null, 0, out needed);
        if (needed == 0 || needed > 8192)
            return ServiceStartType.Unknown;

        var buffer = new byte[needed];
        fixed (byte* p = buffer)
        {
            if (!PInvoke.QueryServiceConfig(service, (QUERY_SERVICE_CONFIGW*)p, needed, out needed))
                return ServiceStartType.Unknown;

            var start = (uint)((QUERY_SERVICE_CONFIGW*)p)->dwStartType;
            return MapStartType(start, start == 2 && ReadDelayed(service));
        }
    }

    private static bool ReadDelayed(CloseServiceHandleSafeHandle service)
    {
        SERVICE_DELAYED_AUTO_START_INFO info;
        uint needed;
        return PInvoke.QueryServiceConfig2W(service, SERVICE_CONFIG.SERVICE_CONFIG_DELAYED_AUTO_START_INFO,
            (byte*)&info, (uint)sizeof(SERVICE_DELAYED_AUTO_START_INFO), out needed) && info.fDelayedAutostart;
    }
}
