using Microsoft.Win32;
using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.NetworkManagement.NetManagement;

namespace Nimbus.Platform.Windows.Safety;

/// <summary>F-22 관리되는 PC 신호 조회. 모두 읽기 전용이고 관리자 권한이 필요 없다. 실패는 예외로 알린다(P-6은 호출자가 적용).</summary>
public sealed unsafe class WindowsManagementProbe : IManagementProbe
{
    private const string EnrollmentsKey = @"SOFTWARE\Microsoft\Enrollments";
    private const string GroupPolicyHistoryKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Group Policy\History";

    // DSREG_JOIN_TYPE.DSREG_DEVICE_JOIN. 하이브리드 가입도 이 값이다. DSREG_WORKPLACE_JOIN(개인 기기 등록)은 관리 신호로 보지 않는다.
    private const int DsregDeviceJoin = 1;

    public bool IsDomainJoined()
    {
        PWSTR name = default;
        NETSETUP_JOIN_STATUS status;
        uint rc = PInvoke.NetGetJoinInformation(default, &name, &status);
        if (rc != 0)
            throw new InvalidOperationException($"NetGetJoinInformation 실패: {rc}");
        try
        {
            return status == NETSETUP_JOIN_STATUS.NetSetupDomainName;
        }
        finally
        {
            if (name.Value is not null)
                PInvoke.NetApiBufferFree(name.Value);
        }
    }

    public bool IsEntraJoined()
    {
        DSREG_JOIN_INFO* info = null;
        HRESULT hr = PInvoke.NetGetAadJoinInformation(default, &info);
        if (hr.Failed)
            throw new InvalidOperationException($"NetGetAadJoinInformation 실패: 0x{hr.Value:X8}");
        if (info is null)
            return false; // 가입 정보 없음(S_OK, 널) = 가입 안 됨.
        try
        {
            return (int)info->joinType == DsregDeviceJoin;
        }
        finally
        {
            PInvoke.NetFreeAadJoinInformation(info);
        }
    }

    public bool HasMdmEnrollment()
    {
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using RegistryKey? enrollments = baseKey.OpenSubKey(EnrollmentsKey);
        if (enrollments is null)
            return false;

        foreach (string name in enrollments.GetSubKeyNames())
        {
            using RegistryKey? sub = enrollments.OpenSubKey(name);
            // 등록 항목은 EnrollmentType과 ProviderID가 함께 있다. 기본 템플릿 키(Context·Ownership 등)에는 없다.
            if (sub is not null && sub.GetValue("EnrollmentType") is not null && sub.GetValue("ProviderID") is not null)
                return true;
        }
        return false;
    }

    public bool HasGroupPolicyHistory()
    {
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using RegistryKey? history = baseKey.OpenSubKey(GroupPolicyHistoryKey);
        return history is not null && history.GetSubKeyNames().Length > 0;
    }
}
