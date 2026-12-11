using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.System.Restore;

namespace Nimbus.Platform.Windows.Safety;

/// <summary>
/// <c>SRSetRestorePointW</c> 래퍼(F-21). 작업자(관리자) 프로세스에서만 의미가 있다.
/// 설명 문자열은 호출한 코드가 정한다(UI 입력을 쓰지 않는다). 빈도 제한 레지스트리 값은 건드리지 않는다.
/// </summary>
public sealed unsafe class WindowsRestorePointApi : IRestorePointApi
{
    private const uint BeginSystemChange = 100;
    private const uint EndSystemChange = 101;
    private const uint ModifySettings = 12;
    private const int ErrorServiceDisabled = 1058;
    private const int MaxDescriptionLength = 63; // szDescription은 256자까지지만 짧게 유지한다.

    public RestorePointApiResult Begin(string description)
    {
        string text = description.Length > MaxDescriptionLength ? description[..MaxDescriptionLength] : description;
        RESTOREPOINTINFOW info = default;
        info.dwEventType = (RESTOREPOINTINFO_EVENT_TYPE)BeginSystemChange;
        info.dwRestorePtType = (RESTOREPOINTINFO_TYPE)ModifySettings;
        char* dst = (char*)&info.szDescription;
        for (int i = 0; i < text.Length; i++)
            dst[i] = text[i];
        return Call(&info);
    }

    public RestorePointApiResult End(long sequenceNumber)
    {
        RESTOREPOINTINFOW info = default;
        info.dwEventType = (RESTOREPOINTINFO_EVENT_TYPE)EndSystemChange;
        info.dwRestorePtType = (RESTOREPOINTINFO_TYPE)ModifySettings;
        info.llSequenceNumber = sequenceNumber;
        return Call(&info);
    }

    private static RestorePointApiResult Call(RESTOREPOINTINFOW* info)
    {
        STATEMGRSTATUS status = default;
        bool ok = PInvoke.SRSetRestorePoint(info, &status);
        if (!ok)
        {
            int error = (int)status.nStatus;
            return error == ErrorServiceDisabled
                ? new RestorePointApiResult(RestorePointApiStatus.SystemProtectionDisabled, 0, error)
                : new RestorePointApiResult(RestorePointApiStatus.Failed, 0, error);
        }

        // 성공이지만 순번 0이면 24시간 빈도 제한으로 건너뛴 것이다(BEGIN에서만 해당).
        if ((uint)info->dwEventType == BeginSystemChange && status.llSequenceNumber == 0)
            return new RestorePointApiResult(RestorePointApiStatus.FrequencyLimited, 0, 0);
        return new RestorePointApiResult(RestorePointApiStatus.Created, status.llSequenceNumber, 0);
    }
}
