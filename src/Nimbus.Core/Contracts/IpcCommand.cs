using System.Text.Json.Serialization;
using Nimbus.Core.Serialization;

namespace Nimbus.Core.Contracts;

/// <summary>
/// UI → 상승 작업자 명령 화이트리스트(architecture.md 3.2.5). 이 목록에 없는 문자열은 역직렬화 단계에서 거부된다.
/// 경로를 인수로 받는 명령은 없으며, 대상은 작업자가 허용 루트·보호 목록으로 다시 검증한다.
/// </summary>
[JsonConverter(typeof(StrictEnumConverter<IpcCommand>))]
public enum IpcCommand
{
    /// <summary>F-21. 설명 문자열은 작업자가 만든다.</summary>
    CreateRestorePoint,
    EndRestorePoint,
    /// <summary>시스템 범위 모듈 항목 일괄 적용.</summary>
    ApplyBatch,
    RollbackItems,
    /// <summary>F-02, F-03. 허용 루트 고정.</summary>
    CleanSystemTemp,
    CleanWer,
    CleanUpdateDownload,
    CleanDeliveryOptimization,
    StartComponentCleanup,
    /// <summary>F-06, F-07.</summary>
    SetStartupApprovedMachine,
    SetTaskEnabled,
    /// <summary>F-23. /O 외 옵션 없음.</summary>
    RunDefragOptimize,
    SetScheduledDefragEnabled,
    /// <summary>F-17. WU·Defender 기본값 복원만.</summary>
    RestoreRiskySetting,
    /// <summary>F-19.</summary>
    RegisterScheduledCleanup,
    /// <summary>NFR-R5. 중단된 서비스 상태 복구.</summary>
    ProcessRecoveryFlags,
    /// <summary>읽기 전용 조회.</summary>
    QueryElevatedInfo,
    /// <summary>7장. 서명·버전 검증 후 기준본 갱신.</summary>
    InstallDefinitions,
}
