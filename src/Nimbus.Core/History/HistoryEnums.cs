using System.Text.Json.Serialization;
using Nimbus.Core.Serialization;

namespace Nimbus.Core.History;

/// <summary>세션이 속한 저장 범위. user=LocalAppData, machine=ProgramData.</summary>
[JsonConverter(typeof(StrictCamelCaseEnumConverter<SessionScope>))]
public enum SessionScope { User, Machine }

/// <summary>세션을 시작한 실행 주체.</summary>
[JsonConverter(typeof(StrictCamelCaseEnumConverter<SessionTrigger>))]
public enum SessionTrigger { Manual, OneClick, Scheduled, Rollback, Recovery, Uninstall }

[JsonConverter(typeof(StrictCamelCaseEnumConverter<SessionKind>))]
public enum SessionKind { Apply, Rollback }

[JsonConverter(typeof(StrictCamelCaseEnumConverter<RiskLevel>))]
public enum RiskLevel { Low, Medium, High }

/// <summary>롤백 가능 여부. full=완전, partial=부분(F-12 앱 업데이트), none=삭제형.</summary>
[JsonConverter(typeof(StrictCamelCaseEnumConverter<RollbackKind>))]
public enum RollbackKind { Full, Partial, None }

[JsonConverter(typeof(StrictCamelCaseEnumConverter<RequiredPrivilege>))]
public enum RequiredPrivilege { User, Admin }

/// <summary>항목 상태 머신(architecture.md 4.2).</summary>
[JsonConverter(typeof(StrictCamelCaseEnumConverter<ItemState>))]
public enum ItemState
{
    Planned,
    Skipped,
    Prepared,
    Applied,
    Verified,
    Compensating,
    RolledBack,
    NeedsAttention,
    Failed,
}

[JsonConverter(typeof(StrictCamelCaseEnumConverter<TargetType>))]
public enum TargetType
{
    RegistryValue,
    RegistryKey,
    Service,
    ScheduledTask,
    PowerScheme,
    SystemParameter,
    AppPackage,
    FileSet,
}

[JsonConverter(typeof(StrictCamelCaseEnumConverter<RestorePointStatus>))]
public enum RestorePointStatus { Created, ReusedRecent, Disabled, Failed, SkippedByUser }

/// <summary>저널 이벤트. sessionEnded가 없는 저널은 중단된 세션이다.</summary>
[JsonConverter(typeof(StrictCamelCaseEnumConverter<JournalEvent>))]
public enum JournalEvent
{
    SessionStarted,
    Prepared,
    Applied,
    Verified,
    Skipped,
    Failed,
    RolledBack,
    NeedsAttention,
    SessionEnded,
}
