// 설계 근거: docs/design/modules.md 2.3절(Selection · ChangeSet · PlannedChange).
// 작업 요구의 'ChangePlan'은 문서의 ChangeSet 이름을 따른다(0.3절 대응표).
using Nimbus.Engine.Abstractions;

namespace Nimbus.Engine.Model;

public enum SelectionSource { Manual, OneClick, Scheduled, Policy }

/// <summary>A-6.1: 삭제형만 None, 설정 변경 Attempt, 서비스 Mandatory.</summary>
public enum RestorePointRequirement { None, Attempt, Mandatory }

public enum PolicyDecision { Allowed, AllowedWithConfirmation, Denied }

public sealed record Selection(
    IReadOnlyList<string> SelectedTargetIds,
    IReadOnlyDictionary<string, string> Options,
    SelectionSource Source);

public sealed record ChangeSet(
    string ChangeSetId,
    string ModuleId,
    IReadOnlyList<PlannedChange> Changes,
    IReadOnlyList<ExcludedItem> Excluded,
    string PlanHash,
    bool RequiresElevation,
    RestorePointRequirement RestorePoint,
    long EstimatedBytes,
    string? DefinitionsVersion);

public sealed record PlannedChange(
    string ItemId,
    string ModuleId,
    string Operation,
    TargetRef Target,
    TargetState? ExpectedBefore,
    TargetState? Desired,
    ChangeScope Scope,
    RiskLevel Risk,
    RollbackKind Rollback,
    PolicyDecision Policy,
    string ScanFingerprint,
    IReadOnlyDictionary<string, string> Parameters);

/// <summary>정책 거부·보호 목록·관리되는 PC 잠금. 사유 코드: "L1.MicrosoftTask", "C8.ManagedPc", "L4.UserExclusion" 등.</summary>
public sealed record ExcludedItem(string TargetId, string ReasonCode);
