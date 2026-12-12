using System.ComponentModel;
using System.Runtime.InteropServices;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Platform.Windows.Services;

/// <summary>
/// 서비스 구성을 읽고 시작 유형만 바꾼다(F-17 wuauserv 복구). 시작·중지는 아직 지원하지 않는다.
/// 호출자는 L1·F-17 규칙(<c>RiskyRestoreRules</c>)을 통과한 요청만 넘겨야 한다. 권한이 없으면 <see cref="UnauthorizedAccessException"/>.
/// </summary>
public sealed partial class WindowsServiceManager : IServiceReader, IServiceController
{
    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceChangeConfig = 0x0002;
    private const uint ServiceNoChange = 0xFFFFFFFF;
    private const int ErrorAccessDenied = 5;

    public ServiceConfig? QueryConfig(string serviceName)
    {
        ServiceStatus? status = new WindowsServiceControl().Query(serviceName);
        if (status is null)
            return null;

        var (type, delayed) = status.StartType switch
        {
            ServiceStartType.Boot => ("Boot", false),
            ServiceStartType.System => ("System", false),
            ServiceStartType.Automatic => ("Automatic", false),
            ServiceStartType.AutomaticDelayed => ("Automatic", true),
            ServiceStartType.Manual => ("Manual", false),
            ServiceStartType.Disabled => ("Disabled", false),
            _ => ("Unknown", false),
        };
        return new ServiceConfig(type, delayed, false, status.State == ServiceRunState.Running, "");
    }

    public void ChangeStartType(string serviceName, string startType)
    {
        uint start = startType switch
        {
            "Manual" => 3,
            "Automatic" => 2,
            "Disabled" => 4,
            _ => throw new ArgumentException("지원하지 않는 시작 유형입니다.", nameof(startType)),
        };

        nint scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == 0)
            throw Fail();
        try
        {
            nint service = OpenServiceW(scm, serviceName, ServiceChangeConfig);
            if (service == 0)
                throw Fail();
            try
            {
                if (ChangeServiceConfigW(service, ServiceNoChange, start, ServiceNoChange, null, null, 0, null, null, null, null) == 0)
                    throw Fail();
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    public void Start(string serviceName) => throw new NotSupportedException("서비스 시작은 아직 지원하지 않습니다.");

    public void Stop(string serviceName) => throw new NotSupportedException("서비스 중지는 아직 지원하지 않습니다.");

    private static Exception Fail()
    {
        int error = Marshal.GetLastPInvokeError();
        return error == ErrorAccessDenied ? new UnauthorizedAccessException() : new Win32Exception(error);
    }

    [LibraryImport("advapi32.dll", EntryPoint = "OpenSCManagerW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [LibraryImport("advapi32.dll", EntryPoint = "OpenServiceW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint OpenServiceW(nint scManager, string serviceName, uint desiredAccess);

    [LibraryImport("advapi32.dll", EntryPoint = "ChangeServiceConfigW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int ChangeServiceConfigW(nint service, uint serviceType, uint startType, uint errorControl,
        string? binaryPathName, string? loadOrderGroup, nint tagId, string? dependencies, string? serviceStartName, string? password, string? displayName);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    private static partial int CloseServiceHandle(nint handle);
}
