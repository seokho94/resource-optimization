> **기준 시점: 2026-12 (작성일 2026-12-09). 레지스트리 경로·API 동작은 이 시점의 공개 문서와 RO-4 조사 기준이며, 0주차 PoC(tech-stack.md 8.4절)와 VM 통합 테스트(5장)로 확인한다. `[가정]` 표시는 아직 확인 근거가 없어 가정으로 둔 항목이다.**

# 최적화 모듈 상세 설계: Windows PC 최적화 서비스

- 작업: RO-9 (상위: RO-2 PC 최적화 서비스 시스템 설계, 선행: RO-8 시스템 아키텍처)
- 입력 자료: [시스템 아키텍처(RO-8)](./architecture.md), [기능 명세서(RO-6)](../planning/feature-spec.md), [Windows 최적화 기법 조사(RO-4)](../research/optimization-techniques.md)
- 참조 표기: `F-06`, `C5`, `NFR-R7`은 feature-spec.md의 ID, `A-4.1`은 architecture.md 4.1절, `P-4`·`AD-2`는 architecture.md의 설계 원칙·결정, `L1`~`L4`는 architecture.md 6.2절 보호 목록 계층, `T-2.6`은 optimization-techniques.md 2.6절을 뜻한다.
- 코드는 C#(.NET 10, Native AOT 호환)으로 적는다. 시그니처 수준의 설계이며 구현 시 이름은 바뀔 수 있지만 **계약(입력·출력·금지 사항)은 이 문서를 따른다.**

---

## 0. 범위와 용어

### 0.1 이 문서가 다루는 모듈

| 절 | 모듈(프로젝트) | 기능 ID | 릴리스 | 주 호스트 |
|---|---|---|---|---|
| 3.1 | 정크 파일 정리 (`Nimbus.Modules.Cleanup`) | F-02, F-03, F-04, F-05 | MVP | UI(사용자 범위) + Elevated(시스템 범위) + Scheduled |
| 3.2 | 시작 프로그램·예약 작업 (`Nimbus.Modules.Startup`) | F-06, F-07 (+F-08 설명 매칭) | MVP | UI + Elevated |
| 3.3 | 서비스 프리셋 (`Nimbus.Modules.Services`) | F-09 | **v1.x** (작업 요청으로 상세를 미리 정의) | Elevated |
| 3.4 | 프라이버시 설정 (`Nimbus.Modules.Privacy`) | F-10 | MVP | UI |
| 3.5 | 앱 업데이트 — WinGet (`Nimbus.Modules.AppUpdate`) | F-12 | MVP | UI 전용 |
| 3.6 | 대용량 파일 탐색 (`Nimbus.Modules.Storage`) | F-14 | MVP | UI 전용 |
| 3.7 | 시스템 상태 수집 (`Nimbus.Modules.Health`) | F-16, F-17, F-22 | MVP | UI (+Elevated 조회·F-17 복원) |
| 3.8 | 성능 설정 (`Nimbus.Modules.Performance`) | F-23, F-24, F-25, F-26 | MVP | UI + Elevated |

`Nimbus.Modules.Services`와 `Nimbus.Modules.Storage`는 architecture.md 8장 폴더 구조에 없던 프로젝트다. F-14는 정리 규칙을 쓰지 않는 조회 기능이라 Cleanup과 분리하고, F-09는 v1.x에서 별도 프로젝트로 추가한다(프로젝트 참조 규칙은 다른 Modules와 같다).

### 0.2 모듈이 아닌 MVP 기능

feature-spec.md 5.1절의 MVP 25개 중 아래는 '모듈'이 아니라 엔진·호스트·UI 기능이다. 이 문서에서는 모듈과 맞닿는 계약만 다룬다.

| 기능 | 담당 | 이 문서와의 관계 |
|---|---|---|
| F-01 원클릭 스캔/정리 | UI 오케스트레이터 | 모든 모듈의 `ScanAsync`를 병렬 호출하고 `ModuleDescriptor.ExecutionOrder`로 적용 순서를 정한다(1.1절) |
| F-18 효과 리포트 | UI | `ApplyOutcome.FreedBytesEstimate`와 세션의 여유 공간 전후 값, 3.7절 부팅 시간 수집기를 쓴다 |
| F-19 예약 자동 실행 | `Nimbus.Scheduled` 호스트 | `ModuleDescriptor.Schedulable == true`이고 위험도 '하'인 정리 규칙만 실행(3.1.8절) |
| F-20 변경 이력·롤백, F-21 복원 지점 | 트랜잭션 실행기 | `ChangeRecord`·`RollbackToken`(2장)과 `ReadStateAsync`(외부 변경 감지)로 연결 |
| F-27, F-28, F-29 | UI | 모듈과 무관 |

### 0.3 architecture.md 4.1과의 이름 대응

이 문서는 A-4.1의 인터페이스를 구체화한다. 작업 요구 이름에 맞춰 일부 타입 이름을 바꿨고, **A-4.1의 이름은 이 표의 오른쪽 이름으로 읽는다.**

| architecture.md 4.1 | 이 문서 | 바뀐 점 |
|---|---|---|
| `Preview(...)` (동기) | `PreviewAsync(...)` | 비동기 시그니처로 통일. **OS 호출 금지 규칙은 그대로**(컨텍스트에 플랫폼 객체가 없음) |
| `ChangePlan` | `ChangeSet` | 이름만 변경 |
| `PlanItem` | `PlannedChange` | 이름만 변경 |
| `BackupRecord` | `BackupRecord` | 같음. `ChangeRecord.Before`로 들어간다 |
| `RollbackAsync(BackupRecord, ExpectedState, ...)` | `RollbackAsync(RollbackRequest, ...)` | 요청에 `RollbackToken`을 넣어 호스트가 변경 전 값을 **자기 저장소에서** 다시 읽게 함(1.4절) |
| (없음) | `ReadStateAsync(TargetRef, ...)` | 롤백 충돌 확인, 외부 변경 감지(A-6.3.4), 중단 세션 판정(A-6.3.3)에 공통으로 쓰는 읽기 전용 메서드 추가 |

---

## 1. 공통 모듈 인터페이스

### 1.1 모듈 기술자와 열거형

```csharp
namespace Nimbus.Engine.Abstractions;

public enum ModuleCategory { Cleanup, Startup, Services, Privacy, AppUpdate, Storage, Health, Performance }

public enum RiskLevel { Low, Medium, High }                      // feature-spec '하/중/상'

public enum ElevationRequirement { None, Partial, Required }     // feature-spec '불필요/일부/필요'

public enum ChangeScope { User, Machine }                        // 항목 단위 범위. Machine이면 Nimbus.Elevated에서 실행

[Flags] public enum ScopeSupport { User = 1, Machine = 2, Both = User | Machine }

public enum RollbackKind { Full, Partial, None }                 // 가능 / 부분(F-12) / 불가(삭제형)

[Flags] public enum HostKind { Ui = 1, Elevated = 2, Scheduled = 4, Service = 8 }

public sealed record ModuleDescriptor(
    string Id,                          // "F-06" — 이력·IPC·정의 파일에서 쓰는 안정 ID
    string Key,                         // "startup.approved" — 로그·리소스 키 접두어
    ModuleCategory Category,
    ScopeSupport Scopes,
    ElevationRequirement Elevation,
    RiskLevel MaxRisk,                  // 모듈이 만들 수 있는 항목 중 최고 위험도
    RollbackKind Rollback,              // 대표 롤백 종류(항목별 값은 ScanItem.Rollback)
    HostKind AllowedHosts,
    bool Schedulable,                   // F-19 예약 실행 허용 여부(삭제형 '하'만 true 가능)
    bool LockedOnManagedPc,             // C8: 관리되는 PC에서 변경 항목 잠금
    TimeSpan ScanTimeout,               // 기본 60초(F-01)
    int ExecutionOrder);                // F-01 상세 5: 정크(100) → 프라이버시(200) → 시작 프로그램(300) → 기타(400)
```

- 기술자는 `[Module]` 특성 + 소스 생성기(`Nimbus.Engine.Generators`)로 컴파일 시점에 등록한다(AD-2). 호스트는 `AllowedHosts`에 자신이 없는 모듈을 열거조차 하지 않는다.
- `Schedulable == true`이면서 `MaxRisk != Low`인 기술자는 **소스 생성기가 컴파일 오류**를 낸다(F-19 인수 조건).

### 1.2 IOptimizationModule

```csharp
namespace Nimbus.Engine.Abstractions;

public interface IOptimizationModule
{
    ModuleDescriptor Descriptor { get; }

    // 작업 요구 이름으로 노출하는 편의 멤버(기술자에서 파생)
    string Id => Descriptor.Id;
    ModuleCategory Category => Descriptor.Category;
    ElevationRequirement RequiresElevation => Descriptor.Elevation;
    RiskLevel RiskLevel => Descriptor.MaxRisk;

    /// 읽기 전용. ScanContext에는 쓰기 객체가 없다(P-4, C1).
    Task<ScanResult> ScanAsync(ScanContext ctx, CancellationToken ct);

    /// 순수 함수. PreviewContext에는 OS 접근 객체가 없다. 정책 평가·위험도·planHash 계산만 한다.
    ValueTask<ChangeSet> PreviewAsync(ScanResult scan, Selection selection, PreviewContext ctx, CancellationToken ct);

    /// 대상 하나의 현재 상태를 읽는다(읽기 전용). 롤백 충돌 확인·외부 변경 감지·중단 세션 판정에 쓴다.
    Task<TargetState?> ReadStateAsync(TargetRef target, ScanContext ctx, CancellationToken ct);

    /// 변경 전 값 캡처. 상태를 바꾸지 않는다. 반환값은 실행기가 저널에 flush한 뒤에만 Apply가 호출된다(C5).
    Task<BackupRecord> CaptureAsync(PlannedChange change, MutationContext ctx, CancellationToken ct);

    /// 변경 적용. 예상 가능한 실패는 예외가 아니라 ApplyOutcome으로 반환한다.
    Task<ApplyOutcome> ApplyAsync(PlannedChange change, MutationContext ctx, CancellationToken ct);

    /// 값을 다시 읽어 기대값과 비교한다. 삭제형은 대상 부재·처리 건수로 확인한다.
    Task<VerifyOutcome> VerifyAsync(PlannedChange change, BackupRecord before, MutationContext ctx, CancellationToken ct);

    /// 변경 전 값으로 되돌린다. RollbackKind.None 모듈은 NotRollbackable을 즉시 반환한다.
    Task<RollbackOutcome> RollbackAsync(RollbackRequest request, MutationContext ctx, CancellationToken ct);
}
```

### 1.3 단계별 컨텍스트와 플랫폼 추상화

모든 OS 접근은 아래 인터페이스를 거친다. 실제 구현은 `Nimbus.Platform.Windows`(CsWin32), 테스트 구현은 `App.Testing.Fakes`(5.1절)에 있다. **읽기 인터페이스와 쓰기 인터페이스를 타입으로 분리**해 Scan 단계에서 쓰기를 컴파일 수준에서 막는다(P-4).

```csharp
namespace Nimbus.Engine.Abstractions;

public class ScanContext
{
    public required HostKind Host { get; init; }
    public required IFileSystemReader Files { get; init; }
    public required IRegistryReader Registry { get; init; }
    public required IServiceReader Services { get; init; }
    public required ITaskSchedulerReader Tasks { get; init; }
    public required ISignatureInspector Signatures { get; init; }   // WinVerifyTrust + 카탈로그 서명자
    public required IProcessInspector Processes { get; init; }      // 실행 중 여부(이미지 경로 기준), 종료 기능 없음
    public required IEventLogReader EventLog { get; init; }
    public required IEnvironmentInfo Environment { get; init; }     // OS 빌드, 에디션, 아키텍처, 사용자 SID, 알려진 폴더
    public required IDefinitionSet Definitions { get; init; }       // 서명 검증된 정의 파일(4장)
    public required IClock Clock { get; init; }
    public required IProgress<ScanProgress> Progress { get; init; }
    public required ILogger Log { get; init; }
}

public sealed class MutationContext : ScanContext
{
    public required string SessionId { get; init; }
    public required ChangeScope Scope { get; init; }                // 이 컨텍스트로 처리할 수 있는 범위(호스트가 고정)
    public required IFileSystemWriter FileWriter { get; init; }     // 핸들 기반 삭제(A-3.4)만 제공, 경로 문자열 삭제 API 없음
    public required IRegistryWriter RegistryWriter { get; init; }   // 허용 키 접두어(L2) 밖이면 PolicyViolationException
    public required IServiceController ServiceController { get; init; }
    public required ITaskSchedulerWriter TaskWriter { get; init; }
    public required IRecoveryFlagStore RecoveryFlags { get; init; } // A-6.3.2 복구 플래그
    public required IArtifactStore Artifacts { get; init; }         // backup\<sessionId>\<itemId>.(reg|xml)
}

public sealed class PreviewContext
{
    public required IPolicyEvaluator Policy { get; init; }          // L1~L4 + 관리되는 PC(A-6.2)
    public required ManagedPcState ManagedPc { get; init; }
    public required EditionInfo Edition { get; init; }
    public required UserSettings Settings { get; init; }            // userExclusions, recycleBinMinAgeDays 등
    public required IClock Clock { get; init; }
}
```

| 추상화 | 주요 메서드(요약) | 실제 구현의 Win32 API |
|---|---|---|
| `IFileSystemReader` | `EnumerateAsync(root, options)` → `FileEntry{RelativePath, Size, LastWriteUtc, Attributes, IsReparsePoint, LinkCount}`, `GetVolumeFreeSpace` | `NtQueryDirectoryFile`/`GetFileInformationByHandleEx`(핸들 기준 탐색), `GetDiskFreeSpaceExW` |
| `IFileSystemWriter` | `DeleteUnderRoot(AllowedRootId, FileEntry, expectedLastWrite)` → `DeleteResult{Deleted, Locked, AccessDenied, Changed, Gone}` | `CreateFileW(FILE_FLAG_OPEN_REPARSE_POINT|BACKUP_SEMANTICS)` → `GetFinalPathNameByHandleW` → `SetFileInformationByHandle(FileDispositionInfoEx, DELETE|POSIX_SEMANTICS)` |
| `IRegistryReader`/`Writer` | `GetValue(hive, view, key, name)` → `RegValue{Exists, Kind, Bytes}`, `SetValue`, `DeleteValue`, `ExportKey` | `RegOpenKeyExW(KEY_WOW64_64KEY|32KEY)`, `RegQueryValueExW`, `RegSetValueExW`, `RegDeleteValueW` |
| `IServiceReader`/`IServiceController` | `QueryConfig`, `QueryDelayedAutoStart`, `QueryTriggers`, `QueryStatus`, `ChangeStartType`, `Stop`, `Start` | `QueryServiceConfigW`, `QueryServiceConfig2W`, `ChangeServiceConfigW`, `ChangeServiceConfig2W`, `ControlService`, `StartServiceW` |
| `ITaskSchedulerReader`/`Writer` | `Enumerate(includeHidden)`, `GetXml`, `GetEnabled`, `SetEnabled` | COM `ITaskService`, `ITaskFolder::GetTasks(TASK_ENUM_HIDDEN)`, `IRegisteredTask::get_Xml`/`put_Enabled` |
| `ISignatureInspector` | `GetSigner(path)` → `SignerInfo{Subject, Thumbprint, IsMicrosoft, IsCatalogSigned}` | `WinVerifyTrust`(`WTD_REVOKE_NONE`, 캐시), `CryptCATAdminCalcHashFromFileHandle2` |
| `IEventLogReader` | `Query(channel, xpath, max)` | `EvtQuery`/`EvtNext`/`EvtRender` |

### 1.4 모듈 구현 규칙

| # | 규칙 | 검사 방법 |
|---|---|---|
| M-1 | `ScanAsync`·`ReadStateAsync`·`CaptureAsync`는 어떤 상태도 바꾸지 않는다 | 쓰기 시 예외를 던지는 기록형 페이크로 단위 테스트, VM 스냅숏 비교(5.2절) |
| M-2 | 모듈은 경로·키 문자열을 직접 만들어 쓰지 않고 `TargetRef` + 허용 루트 ID로만 대상을 지정한다. 실제 경로 해석은 플랫폼 계층이 L2 검사와 함께 한다 | 분석기 규칙: Modules.* 에서 `System.IO.File*`·`Microsoft.Win32.Registry` 직접 호출 금지 |
| M-3 | `ApplyAsync`는 같은 `PlannedChange`로 두 번 호출돼도 결과가 같다(멱등). 중단 세션 재시도에 필요 | 왕복 테스트에서 Apply 2회 호출 |
| M-4 | 예상 가능한 실패(잠김, 권한 거부, 대상 없음, 정책 잠금)는 `ErrorInfo`로 반환하고 예외를 던지지 않는다. 예외는 실행기가 `Compensating`으로 처리한다(A-4.2) | 단위 테스트 |
| M-5 | `Process.Kill`, `TerminateProcess`, 서비스 강제 종료(`taskkill` 등) 사용 금지 | 분석기 규칙(A-6.4) |
| M-6 | 모듈 간 직접 참조 금지. 공유 로직(서명자 판정, 설명 DB 매칭)은 `Nimbus.Engine`의 서비스로 둔다 | 프로젝트 참조 규칙(A-8) |
| M-7 | 사용자 노출 문자열은 리소스 키만 반환한다(C12). 모듈은 번역된 문자열을 만들지 않는다 | `ScanItem.DisplayNameKey` 타입이 `ResourceKey` |
| M-8 | `RollbackAsync`는 `request.Before`만 기준으로 삼는다. UI가 보낸 값을 시스템 범위에 쓰지 않는다(1.4.1) | IPC 테스트 |

#### 1.4.1 롤백 토큰 해석 규칙

- UI는 롤백 시 `RollbackToken`만 보낸다. **시스템 범위 항목**은 `Nimbus.Elevated`가 토큰의 `SessionId`·`ItemId`로 `%ProgramData%\Nimbus\history\`의 자기 저장본을 열고, 저장본의 SHA-256이 `token.BeforeSha256`과 같고 `TargetKey`가 같을 때만 `RollbackRequest`를 만든다. 다르면 `E_TOKEN_MISMATCH`로 거부한다(A-3.2.4 'UI가 보낸 변경 전 값 조작' 대응).
- 사용자 범위 항목은 UI 엔진이 `%LocalAppData%\Nimbus\history\`에서 같은 방식으로 해석한다.

---

## 2. 공통 데이터 모델

### 2.1 대상 참조와 상태

`TargetRef`는 '무엇을'(식별자), `TargetState`는 '어떤 값인지'(스냅숏)다. 둘 다 `System.Text.Json` 다형 직렬화(`$type` 판별자, 소스 생성기)로 이력·IPC·스캔 캐시에서 같은 형식을 쓴다. `TargetState` 하위 타입은 A-5.3.3 백업 레코드 표와 1:1로 대응한다.

```csharp
namespace Nimbus.Core.Model;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RegistryValueTarget), "registryValue")]
[JsonDerivedType(typeof(StartupEntryTarget), "startupEntry")]
[JsonDerivedType(typeof(ScheduledTaskTarget), "scheduledTask")]
[JsonDerivedType(typeof(ServiceTarget), "service")]
[JsonDerivedType(typeof(FileSetTarget), "fileSet")]
[JsonDerivedType(typeof(FileTarget), "file")]
[JsonDerivedType(typeof(AppPackageTarget), "appPackage")]
[JsonDerivedType(typeof(PowerSchemeTarget), "powerScheme")]
[JsonDerivedType(typeof(SystemParameterTarget), "systemParameter")]
[JsonDerivedType(typeof(InfoTarget), "info")]
public abstract record TargetRef
{
    /// 이력·외부 변경 감지에서 같은 대상을 찾는 정규화 키. 예: "reg:HKCU:64:software\\...\\run|exampleupdater"
    public abstract string Key { get; }
}

public sealed record RegistryValueTarget(RegistryHive Hive, RegistryViewKind View, string KeyPath, string ValueName) : TargetRef { /* Key 계산 */ }
public sealed record StartupEntryTarget(StartupLocation Location, string EntryName, RegistryValueTarget ApprovedValue) : TargetRef { /* … */ }
public sealed record ScheduledTaskTarget(string TaskPath) : TargetRef { /* … */ }
public sealed record ServiceTarget(string ServiceName) : TargetRef { /* … */ }
public sealed record FileSetTarget(string RuleId, AllowedRootId Root, string? ProfileId) : TargetRef { /* … */ }   // 정리 규칙 단위
public sealed record FileTarget(string FullPath, long Size, DateTime LastWriteUtc) : TargetRef { /* … */ }         // F-14 전용, 이력에 저장 안 함
public sealed record AppPackageTarget(string PackageId, string SourceId, PackageScope InstalledScope) : TargetRef { /* … */ }
public sealed record PowerSchemeTarget(PowerTargetKind Kind) : TargetRef { /* ActiveScheme | OverlayAc | OverlayDc */ }
public sealed record SystemParameterTarget(string SpiName) : TargetRef { /* "SPI_SETCLIENTAREAANIMATION" … */ }
public sealed record InfoTarget(string TileId) : TargetRef { /* F-16 읽기 전용 */ }

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(RegistryValueState), "registryValue")]
[JsonDerivedType(typeof(ScheduledTaskState), "scheduledTask")]
[JsonDerivedType(typeof(ServiceState), "service")]
[JsonDerivedType(typeof(FileSetState), "fileSet")]
[JsonDerivedType(typeof(AppPackageState), "appPackage")]
[JsonDerivedType(typeof(PowerSchemeState), "powerScheme")]
[JsonDerivedType(typeof(SystemParameterState), "systemParameter")]
public abstract record TargetState;

public sealed record RegistryValueState(bool Exists, RegistryValueKind? Kind, byte[]? Data) : TargetState;
public sealed record ScheduledTaskState(bool Enabled, string? XmlSha256) : TargetState;
public sealed record ServiceState(ServiceStartType StartType, bool DelayedAutoStart, bool HasTriggers, bool WasRunning, string ImagePathSha256) : TargetState;
public sealed record FileSetState(int FileCount, long TotalBytes) : TargetState;           // 경로 목록 없음(A-5.3.1)
public sealed record AppPackageState(string Version, PackageScope Scope, string InstallerType, string? Locale) : TargetState;
public sealed record PowerSchemeState(Guid SchemeOrOverlay) : TargetState;
public sealed record SystemParameterState(uint UintValue, bool? BoolValue) : TargetState;
```

### 2.2 ScanResult · ScanItem

```csharp
namespace Nimbus.Core.Model;

public enum ScanStatus { Completed, Partial, TimedOut, Cancelled, NotApplicable, Failed }

public sealed record ScanResult(
    int SchemaVersion,                          // 1
    string ModuleId,
    DateTimeOffset ScannedAt,
    string OsBuild,                             // "26200.1234"
    string? DefinitionsVersion,                 // "cleanup-rules@2026.12.01"
    ScanStatus Status,
    IReadOnlyList<ScanItem> Items,
    ScanCoverage Coverage,
    IReadOnlyList<ScanIssue> Issues);           // 시간 초과·접근 거부 요약, 사용자 문구 키 포함

public sealed record ScanCoverage(
    int SkippedPathCount,                       // F-01 '접근할 수 없어 제외한 경로 n개'
    bool ElevatedPartIncluded,                  // 시스템 범위 크기를 실제로 셌는지
    long? ElevatedOnlyEstimateBytes);           // '관리자 권한이 있으면 추가로 약 n GB 확인 가능'

public sealed record ScanItem(
    string TargetId,                            // 모듈 안에서 안정적인 ID. 예: "rule:browser.chrome.cache|Default"
    TargetRef Target,
    ResourceKey DisplayNameKey,                 // 또는 동적 이름(앱 이름 등)은 DisplayNameLiteral 사용
    string? DisplayNameLiteral,
    string? DescriptionId,                      // F-08 설명 DB 항목 ID
    ChangeScope Scope,
    RiskLevel Risk,
    RollbackKind Rollback,
    bool DefaultSelected,                       // C3: Risk == Low일 때만 true 가능(Preview에서 재검사)
    TargetState? Current,
    TargetState? Proposed,                      // 적용 시 바뀔 값. 삭제형은 null
    long? EstimatedBytes,
    int? ItemCount,
    IReadOnlyList<ItemBadge> Badges,            // Irreversible, Shield, DoNotDisable, Updater, FileMissing, OrgPolicy, Unverified …
    string Fingerprint);                        // Apply 시점 재열거 결과와 비교하는 해시(대상 개수·크기·현재 값)
```

- `ScanItem`에는 개별 파일 경로를 넣지 않는다(A-5.5). 예외는 F-14로, 결과를 메모리에서만 다루고 스캔 캐시·이력에 저장하지 않는다.
- `Fingerprint`는 `SHA-256(Target.Key | Current 직렬화 | EstimatedBytes 버킷(10MB 단위) | ItemCount)`이다. 크기 버킷을 써서 임시 파일 몇 개가 늘어난 정도로 계획 전체가 무효화되지 않게 한다.

### 2.3 Selection · ChangeSet · PlannedChange

```csharp
namespace Nimbus.Core.Model;

public sealed record Selection(
    IReadOnlyList<string> SelectedTargetIds,
    IReadOnlyDictionary<string, string> Options,      // 예: "recycleBin.minAgeDays" = "7", "visualFx.preset" = "balanced"
    SelectionSource Source);                          // Manual | OneClick | Scheduled | Policy(v2, B-2)

public enum RestorePointRequirement { None, Attempt, Mandatory }   // A-6.1: 삭제형만 None, 설정 변경 Attempt, 서비스 Mandatory

public sealed record ChangeSet(
    string ChangeSetId,                               // ULID
    string ModuleId,
    IReadOnlyList<PlannedChange> Changes,
    IReadOnlyList<ExcludedItem> Excluded,             // 정책 거부·보호 목록·관리되는 PC 잠금(사유 코드 포함)
    string PlanHash,                                  // SHA-256(정렬된 Changes의 ItemId|Target.Key|Desired|ScanFingerprint)
    bool RequiresElevation,
    RestorePointRequirement RestorePoint,
    long EstimatedBytes,
    string? DefinitionsVersion);

public sealed record PlannedChange(
    string ItemId,                                    // 세션 안 고유: "i-0003"
    string ModuleId,
    string Operation,                                 // 모듈별 열거 문자열: "DeleteFileSet", "SetStartupApproved", "SetTaskEnabled" …
    TargetRef Target,
    TargetState? ExpectedBefore,                      // 스캔 시점 값(Capture 값과 다르면 Preview 갱신)
    TargetState? Desired,                             // 삭제형은 null
    ChangeScope Scope,
    RiskLevel Risk,
    RollbackKind Rollback,
    PolicyDecision Policy,                            // Allowed | AllowedWithConfirmation (Denied는 Excluded로 감)
    string ScanFingerprint,
    IReadOnlyDictionary<string, string> Parameters);  // 예: minAgeHours. 시스템 범위에서는 작업자가 정의 파일 기준본으로 재검증

public sealed record ExcludedItem(string TargetId, string ReasonCode);   // "L1.MicrosoftTask", "C8.ManagedPc", "L4.UserExclusion" …
```

### 2.4 ChangeRecord · BackupRecord · RollbackToken

`ChangeRecord`는 A-5.3.1 세션 파일 `items[]`의 메모리 모델이다. 필드 이름은 JSON 직렬화 시 camelCase로 세션 파일과 같다.

```csharp
namespace Nimbus.Core.History;

public enum ItemState { Planned, Skipped, Prepared, Applied, Verified, Compensating, RolledBack, Failed, NeedsAttention }  // A-4.2

public sealed record BackupRecord(
    TargetState State,                                // A-5.3.3 대상 유형별 값
    IReadOnlyList<BackupArtifact> Artifacts,          // .reg / 작업 XML 등 큰 데이터
    DateTimeOffset CapturedAt,
    string Sha256);                                   // State + Artifacts 해시의 정규화 JSON에 대한 SHA-256

public sealed record BackupArtifact(string RelativePath, string Kind, string Sha256);   // "backup/<sessionId>/i-0007.xml", "taskXml"

public sealed record ChangeRecord(
    string SessionId,
    string ItemId,
    string ModuleId,
    string Operation,
    TargetRef Target,
    string DisplayName,                               // 기록 시점의 표시 이름(앱이 제거돼도 이력에서 보이게)
    RiskLevel Risk,
    RollbackKind Rollback,
    ChangeScope Scope,
    BackupRecord? Before,                             // 삭제형은 FileSetState만
    TargetState? After,                               // Apply 후 Verify에서 읽은 값
    ItemState State,
    ErrorInfo? Error,
    DateTimeOffset? AppliedAt,
    RollbackToken? RollbackToken);                    // Rollback == None이면 null

public sealed record RollbackToken(
    string SessionId,
    string ItemId,
    string ModuleId,
    ChangeScope Scope,                                // Machine이면 Nimbus.Elevated가 해석
    string TargetKey,                                 // TargetRef.Key
    string BeforeSha256,                              // BackupRecord.Sha256
    RollbackKind Kind,
    DateTimeOffset IssuedAt);

public enum ConflictResolution { StopOnConflict, OverwriteConfirmedByUser }

public sealed record RollbackRequest(
    RollbackToken Token,
    BackupRecord Before,                              // 호스트가 자기 저장소에서 읽은 값(1.4.1)
    TargetState? ExpectedAfter,                       // ChangeRecord.After
    ConflictResolution Conflict,
    string RollbackSessionId);                        // 롤백도 새 세션으로 기록(F-20 상세 3)
```

### 2.5 결과 타입과 오류 코드

```csharp
namespace Nimbus.Core.Model;

public sealed record ApplyOutcome(
    bool Success,
    TargetState? After,
    long? FreedBytesEstimate,         // 삭제형: 지운 파일 크기 합(리포트는 여유 공간 차이를 우선, F-02)
    int ProcessedCount,
    int SkippedCount,                 // 잠김·권한 거부·변경됨
    long SkippedBytes,
    bool RebootRequired,
    ErrorInfo? Error);

public enum VerifyStatus { Matched, Mismatch, NotVerifiable }
public sealed record VerifyOutcome(VerifyStatus Status, TargetState? Observed, string? DetailCode);

public enum RollbackStatus { RolledBack, AlreadyAtBefore, Conflict, NotRollbackable, TargetGone, Failed }
public sealed record RollbackOutcome(RollbackStatus Status, TargetState? Observed, ErrorInfo? Error);

public sealed record ErrorInfo(string Code, int? Win32Error, int? HResult, string? DetailCode);
```

| 오류 코드 | 의미 | 기본 처리 |
|---|---|---|
| `E_ACCESS_DENIED` | 권한 거부(UAC 거부 포함) | 항목 `Skipped`, '권한 없음으로 건너뜀'(C6) |
| `E_LOCKED` | 파일·값이 사용 중 | 해당 파일만 건너뜀, 건수·크기 집계 |
| `E_TARGET_GONE` | 스캔 이후 대상이 사라짐 | `Skipped`, 롤백이면 `TargetGone` |
| `E_TARGET_CHANGED` | `Fingerprint`/`ExpectedBefore` 불일치 | 해당 항목만 Preview 갱신 요청 |
| `E_POLICY_LOCKED` | 그룹 정책·MDM으로 고정 | `Skipped`, '정책으로 고정됨' |
| `E_PROTECTED` | L1~L3 보호 대상(작업자 재검증에서 걸림) | `Skipped`, 보안 로그에 기록 |
| `E_PRECONDITION` | 재부팅 대기, 앱 실행 중, WinGet 없음 등 | 항목 비활성화 또는 대기 |
| `E_NOT_PERMITTED_IN_HOST` | 호스트가 처리할 수 없는 범위 | 실행기 버그로 간주, `Failed` |
| `E_JOURNAL_WRITE` | 저널 flush 실패 | 적용 안 함(C5), `Failed` |
| `E_TIMEOUT` | 외부 도구(DISM, defrag) 시간 초과 | 도구 종료 코드와 함께 `Failed` |
| `E_TOKEN_MISMATCH` | 롤백 토큰과 저장본 불일치 | 롤백 거부 |
| `E_EXTERNAL_TOOL` | 외부 도구 비정상 종료 | 종료 코드 기록 |

---

## 3. 모듈별 상세

각 모듈은 같은 순서로 적는다: **대상(경로·키·API) → 스캔 → 적용 → 롤백 → 보호 규칙 → 예외 처리 → 테스트.** 공통 규칙(C1~C12, 1.4절 M-1~M-8, A-3.4 파일 삭제 안전 규칙)은 반복하지 않는다.

### 3.1 정크 파일 정리 (F-02 · F-03 · F-04 · F-05)

#### 3.1.1 구성

하나의 프로젝트 안에 기능 ID별 모듈 4개를 두고, 파일 열거·삭제는 공통 `FileCleanupEngine`이 맡는다.

| 모듈 | 기술자 | 대상 지정 방식 |
|---|---|---|
| `TempCleanupModule` | F-02, Both, Partial, Low, None, Ui+Elevated+Scheduled, Schedulable, 순서 110 | 정리 규칙(4장)의 `moduleId: "F-02"` 규칙 |
| `UpdateCacheModule` | F-03, Machine, Required, Medium(구성 요소 정리) / Low(다운로드·DO), None, Elevated+Scheduled, Schedulable(DISM 제외), LockedOnManagedPc, 순서 120 | 고정 명령(`CleanUpdateDownload`, `CleanDeliveryOptimization`, `StartComponentCleanup`) — 규칙으로 바꿀 수 없음 |
| `RecycleBinModule` | F-04, User, None, Medium, None, Ui+Scheduled, Schedulable(경과분만), 순서 130 | 고정(본인 SID 휴지통) |
| `BrowserCacheModule` | F-05, User, None, Low, None, Ui+Scheduled, Schedulable, 순서 140 | 정리 규칙의 `moduleId: "F-05"` 규칙 + 프로필 탐지 |

- `UpdateCacheModule`의 구성 요소 정리 항목은 위험도 '중'이라 예약 대상에서 뺀다. 휴지통 '전체 비우기'도 위험도 '중'·예약 불가다. 기술자의 `Schedulable`은 모듈 단위이고, 항목 단위 예약 가능 여부는 `ScanItem.Risk == Low` + 규칙의 `schedulable`로 다시 거른다.

#### 3.1.2 대상 경로·API

| 하위 항목 | 허용 루트 ID(L2) | 실제 경로 | 범위 | 기본 선택 | 사용 API·도구 |
|---|---|---|---|---|---|
| F-02 사용자 임시 | `UserTemp` | `%TEMP%`(`GetTempPath2W`) | User | 예 | 핸들 기반 열거·삭제 |
| F-02 시스템 임시 | `WindowsTemp` | `%WINDIR%\Temp` | Machine | 예 | 같음(작업자) |
| F-02 WER(사용자) | `WerUser` | `%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive`, `ReportQueue` | User | 예 | 같음 |
| F-02 WER(시스템) | `WerMachine` | `%ProgramData%\Microsoft\Windows\WER\ReportArchive`, `ReportQueue` | Machine | 예 | 같음 |
| F-02 썸네일 캐시 | `ExplorerCache` | `%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db`, `iconcache_*.db` 제외 | User | 아니오 | 같음. 탐색기가 잡고 있는 파일은 잠김으로 건너뜀 |
| F-02 메모리 덤프 | `MemoryDump` | `%WINDIR%\MEMORY.DMP`, `%WINDIR%\Minidump\*.dmp` | Machine | 아니오 | 같음 |
| F-02 앱 캐시(규칙 추가분) | `LocalAppData`, `RoamingAppData` | 규칙의 상대 경로(4.4절 리프 제한) | User | 규칙값 | 같음 |
| F-03 다운로드 원본 | `UpdateDownload` | `%WINDIR%\SoftwareDistribution\Download` | Machine | 예 | 서비스 중지(`wuauserv`, `bits`) → 핸들 기반 삭제 → 원래 상태 재시작 |
| F-03 전송 최적화 캐시 | (없음, 명령) | OS가 관리 | Machine | 예 | `%WINDIR%\System32\WindowsPowerShell\v1.0\powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Restricted -Command "Delete-DeliveryOptimizationCache -Force"` (절대 경로, 고정 인수) `[가정]` AOT 작업자에서 PowerShell 호스팅 대신 프로세스 실행 — PoC에서 DO COM 대체 수단 확인 |
| F-03 구성 요소 저장소 | (없음, 명령) | WinSxS | Machine | 아니오 | `%WINDIR%\System32\Dism.exe /English /Online /Cleanup-Image /AnalyzeComponentStore` → 권장 시 `... /StartComponentCleanup` (**`/ResetBase` 문자열은 코드에 존재 금지**) |
| F-04 휴지통 | `RecycleBinSelf` | 고정 볼륨마다 `X:\$Recycle.Bin\<사용자 SID>\` | User | 경과분 예 / 전체 아니오 | `$I` 파싱 + 핸들 기반 삭제(경과분), `SHEmptyRecycleBinW`(전체), `SHQueryRecycleBinW`(집계) |
| F-05 브라우저 캐시 | `LocalAppData` | Chrome·Edge `User Data\<프로필>\Cache\Cache_Data`, `Code Cache`, `GPUCache` / Firefox `Mozilla\Firefox\Profiles\<프로필>\cache2` | User | 예 | 규칙 + 프로필 탐지 |
| F-05 쿠키·기록 | — | — | — | 아니오 | **직접 삭제하지 않음.** 브라우저 '인터넷 사용 기록 삭제' 화면 열기만(`chrome://settings/clearBrowserData` 등을 해당 브라우저 실행 파일 인수로) |

#### 3.1.3 스캔 로직

1. 규칙 로드: `ctx.Definitions.CleanupRules`에서 모듈 ID·현재 OS 빌드·`app.detect` 조건이 맞는 규칙만 고른다. 시스템 범위 규칙은 UI 스캔에서도 같은 규칙을 쓰되, **크기 계산만** 하고 접근 거부 시 `ElevatedOnlyEstimateBytes`를 '측정 불가'로 둔다.
2. 프로필 탐지(F-05):
   - Chromium(Chrome, Edge): `User Data\Local State`(JSON)의 `profile.info_cache` 키 목록을 읽는다. 파일이 없거나 파싱 실패 시 `Default`, `Profile *` 폴더 열거로 대체.
   - Firefox: `%APPDATA%\Mozilla\Firefox\profiles.ini`의 `[Profile*]` `Path`(상대 경로면 같은 이름 폴더를 `%LOCALAPPDATA%\Mozilla\Firefox\Profiles\` 아래에서 찾음).
3. 열거: 루트 디렉터리를 `FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS`로 열고 핸들 기준 하위 탐색. 재분석 지점(심볼릭 링크·정션·마운트 지점)은 **들어가지도 세지도 않는다**. `NumberOfLinks > 1` 파일은 집계에서 뺀다.
4. 필터: 규칙의 `minAgeHours`(`LastWriteTime`과 `CreationTime` 중 **늦은 값** 기준 — 복사로 만든 파일의 오래된 수정 시각 보호), `include`/`exclude` 패턴, `maxDepth`.
5. 휴지통(F-04): 고정 볼륨(`GetDriveTypeW == DRIVE_FIXED`)마다 본인 SID 폴더의 `$I*` 파일을 읽는다. `$I` 형식: 버전(8바이트, 1 또는 2) → 원본 크기(8) → 삭제 시각 FILETIME(8) → 경로(v2는 길이 4바이트 + UTF-16). 삭제 시각이 `recycleBinMinAgeDays`보다 오래된 쌍(`$I`+`$R`)만 '경과분'으로 집계. 전체 크기는 `SHQueryRecycleBinW`로 교차 확인.
6. F-03 사전 조건: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` 키, `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending` 키 중 하나라도 있으면 F-03 항목 전부 `E_PRECONDITION`(선택 불가). `wuauserv`가 실행 중이고 WUA `IUpdateInstaller.IsBusy`가 true면 같은 처리.
7. F-03 구성 요소 저장소는 스캔에서 DISM을 실행하지 않는다(수십 초~수 분 소요, 상승 필요). '분석은 적용 시 실행'으로 표시하고 크기는 '정리 후 확인'으로 둔다.
8. 브라우저 실행 여부: 해당 브라우저 실행 파일 이미지 경로와 일치하는 프로세스가 있는지 `IProcessInspector`로 확인(Chromium은 `User Data\lockfile` 존재 보조 확인). 실행 중이면 항목에 `AppRunning` 배지.
9. 결과: 규칙(·프로필)마다 `ScanItem` 1개 — `FileSetTarget(ruleId, root, profileId)`, `EstimatedBytes`, `ItemCount`, `Badges=[Irreversible]`.

#### 3.1.4 적용 로직

`FileCleanupEngine.DeleteAsync(FileSetTarget, MutationContext)` 공통 순서:

1. `CaptureAsync`: 다시 열거해 `FileSetState(count, bytes)`만 기록(경로 목록 없음).
2. 각 파일: 핸들로 열기(`DELETE | FILE_READ_ATTRIBUTES`, 공유 `READ|WRITE|DELETE`, 재분석 지점 열지 않음) → 재분석 지점·하드 링크 재확인 → `GetFinalPathNameByHandleW` 결과가 허용 루트 안인지 확인 → 경과일 필터 재확인(스캔 이후 수정된 파일 보호) → `FileDispositionInfoEx(DELETE | POSIX_SEMANTICS | IGNORE_READONLY_ATTRIBUTE)`.
   - `ERROR_SHARING_VIOLATION`·`ERROR_LOCK_VIOLATION` → `E_LOCKED`로 집계, `ERROR_ACCESS_DENIED` → 건너뜀.
3. 빈 하위 디렉터리는 규칙의 `deleteEmptyDirectories == true`일 때만, 같은 핸들 규칙으로 지운다. **루트 디렉터리 자체는 지우지 않는다.**
4. 볼륨 여유 공간 전후는 실행기가 세션 단위로 기록한다(F-02 확보 용량 규칙).

모듈별 추가 순서:

| 모듈 | 추가 적용 규칙 |
|---|---|
| F-03 다운로드 원본 | A-6.3.2 원자 그룹: ① `wuauserv`·`bits`의 시작 유형·실행 상태 읽기 → ② `RecoveryFlags.Write(pending-<sessionId>.json)` flush → ③ `ControlService(STOP)` 후 최대 30초 `SERVICE_STOPPED` 대기(실패 시 ⑥으로) → ④ `UpdateDownload` 루트 삭제 → ⑤ `finally`: 원래 실행 중이던 서비스만 `StartServiceW` → ⑥ 플래그 삭제. 시작 유형은 **바꾸지 않는다** |
| F-03 DO 캐시 | 위 명령 실행, 제한 10분. 종료 코드 0이 아니면 `E_EXTERNAL_TOOL` |
| F-03 구성 요소 | `/AnalyzeComponentStore` 출력(영어 고정 `/English`)에서 `Component Store Cleanup Recommended : Yes`일 때만 `/StartComponentCleanup` 실행. 제한 30분, 초과 시 프로세스는 강제 종료하지 않고 '백그라운드에서 계속됨'으로 기록 `[가정]`(DISM 강제 종료 시 서비싱 상태 위험) |
| F-04 경과분 | `$R`(파일 또는 디렉터리) → `$I` 순서로 쌍 삭제. `$R`이 디렉터리면 하위를 같은 핸들 규칙으로 삭제 |
| F-04 전체 | 확인 대화 상자 후 `SHEmptyRecycleBinW(NULL, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND)`. 볼륨 루트 인수 `NULL` = 모든 볼륨의 **본인** 휴지통 |
| F-05 | 적용 직전 브라우저 실행 여부를 다시 확인해 실행 중이면 해당 프로필 항목만 `E_PRECONDITION`('브라우저를 닫아 주세요'). 사용자가 닫을 때까지 UI가 대기·건너뛰기 선택 제공 |

#### 3.1.5 롤백 로직

- 모든 정크 정리 항목은 `RollbackKind.None`이다. `RollbackAsync`는 상태를 읽지도 않고 `NotRollbackable`을 반환하며, 이력 화면은 롤백 버튼 대신 '삭제된 파일은 되돌릴 수 없습니다'를 표시한다(F-20 예외).
- 되돌릴 수 없는 대신 **사전 보호**로 위험을 줄인다: 경과일 필터, 기본 선택 제한, 적용 직전 재확인(2단계), 재분석 지점·하드 링크 배제.
- 예외: F-03 다운로드 원본의 **서비스 실행 상태**는 원자 그룹 안에서 `finally` + 복구 플래그로 반드시 원복한다(롤백이 아니라 보상). 다음 실행 시 플래그가 남아 있으면 `ProcessRecoveryFlags`(A-6.3.3).

#### 3.1.6 보호 규칙(제외 대상)

| 구분 | 규칙 | 계층 |
|---|---|---|
| 경로 | 허용 루트 밖, 재분석 지점 아래, 하드 링크 파일 | L2, A-3.4 |
| 고정 금지 | `SoftwareDistribution\DataStore`, `SoftwareDistribution` 루트 자체, `Windows.old`(v1.x F-32 전까지), `%WINDIR%\Prefetch`, `%WINDIR%\Installer`, `WinSxS` 직접 삭제 | L1 |
| 명령 | `DISM /ResetBase`, `cleanmgr` 의존(장기적으로 축소될 수 있어 사용 안 함, T-3.2) | L1 |
| 임시 파일 | 마지막 수정·생성 후 24시간(사용자)/7일(시스템) 안의 파일. 실행 중인 설치 프로그램의 작업 폴더(`%TEMP%` 바로 아래 폴더 중 내부 파일이 24시간 안에 수정된 폴더는 폴더 전체 제외) | 규칙 + 엔진 |
| 썸네일 | `iconcache_*.db`(아이콘 캐시, 지우면 탐색기 아이콘 깨짐 보고) | 규칙 `exclude` |
| 브라우저 | `Network\Cookies`, `Login Data`, `Web Data`, `History`, `Local Storage`, `IndexedDB`, `Session Storage`, `Extensions`, `Bookmarks`, Firefox `cookies.sqlite`·`places.sqlite`·`logins.json`·`key4.db` — 규칙으로도 지정 불가 | L1 리프 거부 목록(4.4절) |
| 휴지통 | 다른 사용자 SID 폴더, 이동식·네트워크 드라이브 휴지통 | L2 |
| 사용자 지정 | `settings.json`의 `userExclusions` 경로 | L4 |
| 관리되는 PC | F-03 전체 잠금(업데이트 관련, C8) | 정책 |

#### 3.1.7 예외 처리

feature-spec 2.2절 예외 표를 그대로 따르며, 구현 매핑은 다음과 같다.

| 상황 | 감지 | 결과 |
|---|---|---|
| 재부팅 대기·업데이트 설치 중 | 3.1.3-6 | F-03 항목 `E_PRECONDITION`, 선택 불가 |
| `wuauserv`/`bits` 중지 실패(30초) | `QueryServiceStatus` | 삭제 건너뜀, `finally`에서 상태 확인 후 그대로 둠 |
| 서비스 중지 후 작업자 비정상 종료 | 복구 플래그 잔존 | 다음 UI 실행 시 `ProcessRecoveryFlags` 안내(A-6.3.3) |
| DISM 실패·시간 초과 | 종료 코드·타이머 | `E_EXTERNAL_TOOL`/`E_TIMEOUT`, 'PC에는 영향이 없습니다' |
| 브라우저 실행 중 | 3.1.3-8, 적용 직전 재확인 | 해당 브라우저만 건너뜀, 강제 종료 없음(M-5) |
| 잠김·권한 거부 | 삭제 결과 | `SkippedCount`·`SkippedBytes` 집계 |
| 여유 공간이 오히려 감소 | 세션 여유 공간 전후 | 확보 용량 0 표시, 음수 금지 |
| 정의 파일 로드 실패 | 로더 | 이전 버전 → 내장 기본값(P-6) |
| `$I` 파일 손상 | 파싱 실패 | 해당 쌍은 '경과분'에서 제외(전체 비우기에는 포함) |

#### 3.1.8 예약 실행(F-19) 연동

- `Nimbus.Scheduled`는 `scheduler.json`(시스템 범위는 `%ProgramData%`)의 선택 항목 중 `ScanItem.Risk == Low` && 규칙 `schedulable == true`인 것만 Preview에 넣는다. 구성 요소 정리·휴지통 전체·쿠키는 데이터 구조상 선택할 수 없다.
- 예약 실행은 `Selection.Source = Scheduled`, 프로세스 우선순위 `BELOW_NORMAL_PRIORITY_CLASS` + I/O 우선순위 Very Low(`PROCESS_MODE_BACKGROUND_BEGIN`)로 실행, 30분 제한.

##### 3.1.8.1 구현 메모(작업 스케줄러 등록·점검·토스트, RO-91)

- **등록**: `ScheduledCleanupService`(`src/Nimbus.Scheduled`)가 `scheduler.json`의 일정(`ScheduleSpec`: 매일/매주+요일/매월+일자, 시각)을 작업 XML(`ScheduledTaskSnapshot.BuildXml`)로 만들어 `\Nimbus\ScheduledCleanup` 하나에 등록한다. 조건은 전원 연결 시에만(`DisallowStartIfOnBatteries`), 유휴(`RunOnlyIfIdle`), 놓친 시간 후 가능한 빨리(`StartWhenAvailable`), 실행 제한 `PT30M`. 실행 파일은 `%ProgramFiles%\Nimbus\Nimbus.Scheduled.exe`(`ScheduledCleanupTask.ExecutablePath()`)이고 인수는 없다.
- **권한 분기**: 사용자 범위 항목만이면 UI가 `WindowsTaskScheduler.Register`(ITaskService COM, 현재 사용자 대화형 토큰, 일반 권한)로 등록한다. 시스템 범위 항목이 있으면 `IElevatedScheduleRegistrar`(UI의 IPC 클라이언트, S11에서 연결)가 `RegisterScheduledCleanup`을 보내고, 작업자(`CommandDispatcher`)가 `HighestAvailable` 작업으로 등록한다. 페이로드(`RegisterScheduledCleanupPayload`)는 일정·사용 여부만 있고, 작업 경로·실행 파일 경로는 작업자의 고정 값이다. 알 수 없는 필드(`path` 등)는 역직렬화에서 거부된다.
- **앱 실행 시 점검**(`CheckAsync`): 등록된 작업 XML을 의미 필드(실행 파일·조건·트리거·권한)로 요약해 저장된 설정에서 만든 기대값과 비교한다. 작업 스케줄러가 돌려주는 XML은 서식이 달라 문자열 비교를 쓰지 않는다. 다르거나 알아볼 수 없거나 작업이 없으면 `ExternalChange`. `scheduler-state.json`의 연속 건너뜀이 3 이상이면 `RepeatedSkipNotice`.
- **라이선스**: `ILicenseProvider` 상태가 Pro가 아니면 작업을 지우지 않고 `SetEnabled(false)`로 끄고, `LicenseNoticeRaised` 플래그(scheduler-state.json)를 세워 안내를 1회만 낸다. Pro로 돌아오면 플래그를 지운다. 지금은 `LocalLicenseProvider`가 항상 Pro라 분기는 페이크 테스트로만 확인한다.
- **무결성 실패**: 실행 전 `IBinaryTrustVerifier`(`TrustPurpose.ScheduledCleaner`) 검증에 실패하면 정리하지 않고 `IntegrityFailures`를 올려 기록한다(RO-90).
- **토스트 방식 선택(AOT)**: 정리 완료(`Outcome=Completed`) 1회당 알림 1건(`IToastNotifier`). 건너뜀·무결성 실패·시간 초과·실패에는 보내지 않는다.

  | 방식 | 판단 |
  |---|---|
  | WinRT `ToastNotificationManager`(CsWinRT 프로젝션) | Native AOT 지원이 제한적이고 패키지가 추가되며, 비패키지 앱은 AUMID·시작 메뉴 바로 가기 등록이 필요해 설치 구성이 늘어난다. 채택 안 함 |
  | PowerShell·외부 프로세스 호출 | 무인 실행기가 셸을 띄우는 것은 공격 표면이라 금지(ADR-001의 고정 경로·무인수 원칙) |
  | `Shell_NotifyIcon` 풍선 알림(`NIF_INFO`) | **채택.** CsWin32 P/Invoke뿐이라 AOT 호환, 추가 패키지·등록 없음. Windows 10·11이 토스트로 표시하고 알림 센터에 남긴다. 메시지 전용 창 1개와 임시 트레이 아이콘을 만들어 약 4초 뒤 지운다 |

  구현은 `WindowsToastNotifier`(Platform.Windows). 알림 실패는 삼켜 정리 결과에 영향이 없다. **미확인**: 실제 토스트 표시·알림 센터 보관은 자동 테스트로 확인하지 못했다(사람 확인 항목: Debug 빌드로 `Nimbus.Scheduled.exe --ignore-conditions` 실행). Platform.Windows는 `Shell_NotifyIcon`의 구조체 때문에 `CsWin32PlatformTarget=x64`를 쓴다.
- **테스트**: `tests/Nimbus.Scheduled.Tests/ScheduledCleanupServiceTests.cs`(등록·외부 변경·라이선스, `FakeTaskScheduler`), `ScheduledCleanerTests.cs`(토스트 1건), `tests/Nimbus.Elevated.Tests/RegisterScheduledCleanupTests.cs`(고정 경로).

#### 3.1.9 테스트 방법

| 종류 | 내용 |
|---|---|
| 단위(페이크 FS) | ① 24시간 안 수정 파일·생성 시각이 최근인 파일이 남는다 ② 잠긴 파일(페이크가 공유 위반 반환) 건너뜀·집계 ③ 정션·심볼릭 링크 아래 파일이 열거·삭제되지 않는다 ④ 하드 링크 파일 제외 ⑤ 스캔 후 수정된 파일이 Apply에서 남는다 ⑥ 허용 루트 밖 최종 경로(`GetFinalPathName` 페이크가 다른 경로 반환)면 삭제 거부 ⑦ `$I` v1/v2 파서, 손상 파일 |
| 단위(정의 파일) | L1 리프 거부 목록에 걸리는 규칙(`Cookies` 등)이 로드 시 거부, `..`·절대 경로·환경 변수 포함 규칙 거부(4.4절) |
| 단위(F-03) | 서비스 페이크로 중지 실패·재시작 실패·예외 주입 시 `finally`에서 원래 상태 복원, 복구 플래그 쓰기 실패 시 서비스 중지하지 않음 |
| 정적 검사 | 빌드 단계에서 소스·바이너리 문자열에 `ResetBase`, `SoftwareDistribution\DataStore` 없음(F-03 인수 조건) |
| VM 통합 | 픽스처 스크립트로 `%TEMP%`에 오래된/최근/잠긴 파일, 정션(→ `C:\Users\Public\Documents\Fixture`), 하드 링크 생성 → 정리 → 정션 대상·최근 파일 잔존, 여유 공간 변화 = `FreedBytes` ±1%. F-03 실행 전후 `wuauserv`·`bits` 시작 유형·상태 동일. 재부팅 대기 키 생성 시 선택 불가 |
| VM 통합(브라우저) | Chrome·Edge·Firefox 설치 이미지, 프로필 2개, 쿠키 DB 해시가 정리 전후 동일. 브라우저 실행 중 정리 시 프로세스 생존 |
| 장애 주입 | F-03 삭제 중 작업자 프로세스 종료(`Stop-Process`는 테스트 하네스에서만) → 재시작 후 서비스 원복 100%(NFR-R5) |

#### 3.1.10 구현 메모(사용자 범위: F-02·F-04·F-05, RO-57)

`src/Modules/Nimbus.Modules.Cleanup`에 `TempCleanupModule`(F-02), `RecycleBinModule`(F-04), `BrowserCacheModule`(F-05)가 있고 `FileCleanupModuleBase`가 3.1.3·3.1.4의 공통 순서를 맡는다. 테스트: `tests/Nimbus.Modules.Tests/CleanupModuleTests.cs`(메모리 파일 시스템).

- **범위**: 사용자 범위 규칙(`scope: "user"`)만 다룬다. 시스템 범위 규칙(`temp.system`, WER 시스템, 메모리 덤프)과 F-03은 상승 작업자 작업에서 다룬다. 모듈 기술자는 `Scopes = User`, `AllowedHosts = Ui | Scheduled`이며, 상승 호스트에서 온 적용 요청은 `E_NOT_PERMITTED_IN_HOST`로 거부한다.
- **대상 참조**: `TargetType.FileSet`, `Key` = 허용 루트 이름, `ValueName` = 규칙 ID(휴지통은 `recyclebin.expired`·`recyclebin.all`), `View` = 프로필 폴더 이름. 적용·캡처·확인은 받은 참조를 믿지 않고 지금 정의·스캔으로 다시 만든 대상 목록에 같은 참조가 있을 때만 진행한다(허용 루트 밖 루트, 정의에 없는 규칙, 사라진 프로필은 모두 거부).
- **규칙 출처**: `CleanupRuleCatalog.Current`(처음엔 `BuiltinDefaults`). 호스트는 서명 검증을 마친 정의를 `CleanupRuleCatalog.Use`로 넣으며, `CleanupRulesPolicyChecker`를 통과하지 못하면 이전 집합을 유지한다. 실제 삭제는 `IFileSystemWriter.DeleteUnderRoot`(Windows 구현은 `HandleFileDeleter`)가 맡고, 모듈은 재분석 지점·하드 링크·`..` 경로·폴더를 후보에서 먼저 뺀다.
- **필터**: 경과일은 `LastWriteUtc` 기준이다(`FileEntry`에 생성 시각이 없다. 생성 시각 보호는 읽기 어댑터 확장 때 추가). `%TEMP%` 바로 아래 폴더 중 최근에 바뀐 파일이 든 폴더는 폴더째 남긴다. 빈 폴더 삭제(`deleteEmptyDirectories`)는 쓰기 추상화에 폴더 삭제가 없어 아직 하지 않는다.
- **브라우저 실행 중**: 스캔에서 `AppRunning` 배지(기본 선택 해제), 미리보기에서 `ExcludedItem(Skipped.AppRunning)`, 미리보기 뒤에 브라우저가 열렸다면 적용에서 `E_PRECONDITION`과 건너뜀 집계. 실행 확인은 `IProcessInspector.IsRunning(실행 파일 이름)`과 `requiresClosed.lockFiles`(Chromium `lockfile`) 존재로 한다. 이미지 경로가 아니라 이름을 넘기므로 Windows 어댑터는 파일 이름으로 맞춰야 한다.
- **휴지통**: `$I`/`$R` 쌍을 `RecycleBin` 루트(본인 SID 폴더 기준 상대 경로)에서 읽는다. 삭제 시각은 `$I` 파일의 수정 시각으로 근사하고, 경과일은 미리보기가 `UserSettings.RecycleBinMinAgeDays`를 `PlannedChange.Parameters["minAgeDays"]`로 넘겨 적용 때 쓴다(스캔 추정치는 기본 7일 기준). '전체 비우기'는 `SHEmptyRecycleBinW` 대신 같은 쌍 삭제를 경과일 0으로 실행하는 별도 항목(`recyclebin.all`, 위험도 중, 기본 선택 안 함)이다. `$R`을 하나라도 못 지우면 해당 `$I`도 남긴다. 위험도 중 항목이 있어 기술자 불변식(예약 가능은 Low만)에 따라 모듈 전체를 예약 대상에서 뺐다.
- **프로필 탐지**: `IFileSystemReader`는 파일 내용을 읽지 못하므로 `Local State`·`profiles.ini`를 파싱하지 않고, 기준 폴더 아래 폴더 이름으로 찾는다(Chromium `Default`·`Profile N`, Firefox는 프로필 폴더 전부).
- **미연결**: 이 작업은 모듈과 정의만 만든다. 호스트(UI·예약) 등록과 `CleanupRuleCatalog.Use` 호출, 파일 읽기·쓰기 Windows 어댑터는 후속 작업이다.

##### 브라우저 캐시 경로 근거

| 브라우저 | 경로(`%LOCALAPPDATA%` 기준) | 확인 |
|---|---|---|
| Chrome | `Google\Chrome\User Data\<프로필>\Cache\Cache_Data`, `Code Cache`, `GPUCache` | 2026-12-11 개발 PC에서 폴더 존재 실측(`Default\Cache\Cache_Data`, `Code Cache`, `GPUCache`) |
| Edge | `Microsoft\Edge\User Data\<프로필>\Cache\Cache_Data`, `Code Cache`, `GPUCache` | 2026-12-11 개발 PC에서 폴더 존재 실측 |
| Firefox | `Mozilla\Firefox\Profiles\<프로필>\cache2` | **미확인.** 개발 PC에 Firefox가 없어 실측하지 못했고 공식 문서 페이지(https://support.mozilla.org/en-US/kb/profiles-where-firefox-stores-user-data)는 2026-12-11에 봇 확인 화면이 떠서 내용을 읽지 못했다. 설계 문서의 기존 경로를 그대로 썼으며 VM 통합 테스트(브라우저)에서 확인한다 |

Chromium 문서(https://chromium.googlesource.com/chromium/src/+/main/docs/user_data_dir.md)는 2026-12-11에 접속하지 못했다(DNS 실패). Edge 정책 문서(https://learn.microsoft.com/en-us/deployedge/microsoft-edge-policies/userdatadir)는 기본 경로 문자열을 담고 있지 않다(`edge://version`에서 확인하라고만 안내).

#### 3.1.11 구현 메모(시스템 범위: F-02 시스템 TEMP·WER, F-03, RO-58)

- **F-02 시스템 범위**: `TempCleanupModule` 기술자를 `Scopes = Both`, `AllowedHosts = Ui | Elevated | Scheduled`로 넓혔다. 규칙 `temp.system`(WindowsTemp), `wer.machine`(WerMachine, 정의 파일에 추가, 최소 경과 168시간)은 `ScanItem.Scope = Machine`이다. 호스트별 대상: 상승 작업자는 시스템 범위만, 예약 호스트는 사용자 범위만, UI는 둘 다 만든다(UI의 시스템 항목은 크기 추정용이며 폴더를 못 읽으면 크기 없는 항목 + `E_ACCESS_DENIED` 이슈).
- **UI 직접 실행 차단**: 적용·캡처·확인은 `change.Scope == ctx.Scope`이고 시스템 범위는 반드시 `HostKind.Elevated`, 사용자 범위는 상승 호스트가 아닐 때만 진행한다. 다시 만든 대상의 범위가 변경 요청과 다르면 `E_NOT_PERMITTED_IN_HOST`. UI는 시스템 범위 항목을 `ApplyBatch`로만 보낸다(`ModuleOrchestrator`가 이미 그렇게 나눈다).
- **F-03 `UpdateCacheModule`**: 기술자 `Machine`, `Required`, 위험도 중, `Ui | Elevated`, `LockedOnManagedPc`, 순서 120. 위험도 중(구성 요소 정리) 때문에 예약 불가라 `Scheduled`를 뺐다(3.1.1의 'DISM 제외 예약'은 모듈 단위 불변식과 맞지 않아 보류). 대상 3개는 고정이다: `update.download`(FileSet/UpdateDownload), `update.deliveryoptimization`·`update.componentstore`(SystemParameter, 키 `DeliveryOptimization`·`ComponentStore`). 정책 평가기(`RegistryPolicyEvaluator`)는 이 두 유형을 범위·루트가 맞을 때만 허용한다.
- **서비스 순서(원자 그룹)**: ① `wuauserv`·`bits`의 실행 상태 읽기 → ② 실행 중인 서비스가 있으면 복구 플래그 `pending-<세션>.json`을 먼저 쓴다(쓰기 실패 시 서비스를 건드리지 않고 `E_JOURNAL_WRITE`) → ③ 중지 후 최대 30초 대기(초과 시 `E_TIMEOUT`, 삭제 건너뜀) → ④ `UpdateDownload` 루트 삭제 → ⑤ `finally`에서 원래 실행 중이던 서비스를 다시 시작(삭제 예외·취소·중지 실패 모두 포함) → ⑥ 모두 성공하면 플래그 삭제, 재시작 실패가 있으면 플래그를 남기고 `E_PRECONDITION`/`ServiceRestartFailed`로 실패 보고. 시작 유형은 바꾸지 않는다. 서비스 조작은 `MutationContext`의 `IServiceReader`·`IServiceController`로 한다.
- **외부 명령**: `IExternalToolRunner`(`MutationContext.ToolRunner`)가 고정 열거형 `ExternalTool` 3개(`DeliveryOptimizationClear`, `DismAnalyzeComponentStore`, `DismStartComponentCleanup`)만 실행한다. 모듈은 명령줄 문자열을 만들지 않는다. Windows 구현 `WindowsExternalToolRunner`는 System32 절대 경로·고정 인수를 쓴다.
- **시간 제한**: 배달 최적화 10분, DISM 분석 10분, DISM 정리 30분. 제한 시간이 지나면 `ToolRunResult.TimedOut`을 `E_TIMEOUT`(`StillRunningInBackground`) **실패**로 보고한다. 설계 3.1.4의 '강제 종료하지 않음'을 따라 DISM 정리는 시간이 지나도 프로세스를 끝내지 않고 기다리기만 멈춘다(분석·배달 최적화는 끝낸다). DISM 종료 코드 3010은 성공 + 재부팅 필요, 그 밖의 0 아님은 `E_EXTERNAL_TOOL`.
- **DISM 순서·진행**: 스캔에서는 DISM을 실행하지 않는다. 적용에서 `AnalyzeComponentStore` 출력(영어 고정)의 `Component Store Cleanup Recommended : Yes`일 때만 정리를 실행하고, 단계마다 `ctx.Progress`로 진행을 알린다(0/2, 1/2).
- **재부팅 대기**: `RebootRequired`·`RebootPending` 키(`IRegistryReader.KeyExists`, 기본 구현은 값 이름 유무)가 있으면 F-03 항목 전부 `RebootPending` 배지·기본 선택 해제, 미리보기에서 제외(`Skipped.RebootPending`), 적용에서도 재확인해 `E_PRECONDITION`. 'wuauserv 실행 중 + WUA `IsBusy`' 검사는 WUA COM이 없어 아직 하지 않았다.
- **금지 문자열 검사**: `ForbiddenCommandTests`가 모듈·Platform.Windows·Elevated 소스에 `/ResetBase`와 DataStore 경로가 없음을 확인한다(Core의 L1 거부 목록은 막기 위해 갖고 있어 제외).
- **미연결**: 실제 서비스 제어(`IServiceController`의 Windows 구현은 아직 자리표시자), 파일 어댑터 연결, UI 호스트의 정의 파일 로드는 후속 작업이다. 상승 작업자 레지스트리에는 Cleanup 카탈로그를 등록했다(F-02·F-03이 `ApplyBatch` 대상이 된다).

---

### 3.2 시작 프로그램·예약 작업 (F-06 · F-07, F-08 매칭)

#### 3.2.1 구성

| 모듈 | 기술자 |
|---|---|
| `StartupAppsModule` | F-06, Both, Partial, Low, Full, Ui+Elevated, 순서 300 |
| `ScheduledTasksModule` | F-07, Both, Partial, Medium, Full, Ui+Elevated, 순서 310 |

F-08 설명 DB 매칭은 `Nimbus.Engine`의 `IDescriptionMatcher`(서명자 + 파일 이름 + 제품 이름 → `DescriptionId`)를 두 모듈과 3.3절이 공유한다.

#### 3.2.2 대상 경로·레지스트리 키·API

| 위치(`StartupLocation`) | 실행 항목 출처 | 승인 상태 값(`StartupApproved`) | 범위 |
|---|---|---|---|
| `RunUser` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run` | User |
| `RunMachine64` | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run` (64비트 뷰) | `HKLM\...\Explorer\StartupApproved\Run` | Machine |
| `RunMachine32` | `HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run` | `HKLM\...\Explorer\StartupApproved\Run32` | Machine |
| `StartupFolderUser` | `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\*` | `HKCU\...\Explorer\StartupApproved\StartupFolder` | User |
| `StartupFolderCommon` | `%ProgramData%\Microsoft\Windows\Start Menu\Programs\Startup\*` | `HKLM\...\Explorer\StartupApproved\StartupFolder` | Machine |
| `PackagedStartupTask` | AppX 매니페스트 `uap5:StartupTask`(`PackageManager.FindPackagesForUser` + `Package.GetAppListEntries`) | `HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData\<PFN>\<TaskId>\State` `[가정]` 비공개 값 — PoC 실패 시 **표시만 하고** 변경은 `ms-settings:startupapps` 안내 | User |

- 승인 상태 값은 `REG_BINARY` 12바이트: 첫 DWORD가 상태(관측값 `02`/`06` = 사용, `03`/`07` = 사용 안 함), 뒤 8바이트가 사용 안 함으로 바꾼 시각(FILETIME). 판정은 **첫 바이트의 최하위 비트(홀수 = 사용 안 함)**로 하고 값이 없으면 '사용'으로 본다 `[가정]` PoC로 작업 관리자 표시와 대조.
- 예약 작업: COM `ITaskService::Connect` → 루트 폴더부터 `ITaskFolder::GetFolders`/`GetTasks(TASK_ENUM_HIDDEN)` 재귀. 트리거 `TASK_TRIGGER_LOGON`(9)·`TASK_TRIGGER_BOOT`(8)가 있는 작업은 주 목록, 그 밖은 '기타 예약 작업' 접힌 목록. 작업 정의 XML은 `IRegisteredTask::get_Xml`.
- 게시자: 실행 파일 경로(Run 값의 명령줄을 `CommandLineToArgvW` 규칙으로 파싱, 시작 폴더는 `.lnk`를 `IShellLinkW`로 해석) → `ISignatureInspector`.
- 시작 시 영향: 작업 관리자와 같은 데이터의 공개 API가 없다 `[가정]`. PoC에서 WDI 부팅 성능 데이터 접근 방법을 확인하고, 불가하면 '측정 안 됨'으로 표시한다(추정치로 대체하지 않음, C9).

#### 3.2.3 스캔 로직

1. 위 6개 위치를 모두 읽어 `StartupEntry`를 만든다(실행 키 값은 읽기만). 같은 실행 파일이 여러 위치에 있으면 위치별로 따로 표시한다.
2. 각 항목: 승인 상태 → `Current = RegistryValueState`, 게시자, 파일 존재 여부(`FileMissing` 배지), F-08 매칭(`DescriptionId`와 '권장 끔 / 필요할 때만 켬 / 끄지 마세요' 등급), L3 보호 매칭(`DoNotDisable` 배지), 그룹 정책 배포 여부(`HKCU|HKLM\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run`에 있는 항목 → `OrgPolicy` 배지, 변경 불가).
3. 예약 작업: 경로가 `\Microsoft\`로 시작하는 작업은 **결과에 넣지 않는다**(L1). 나머지는 이름, 경로, 작성자(`RegistrationInfo.Author`), 실행 파일(첫 `IExecAction.Path`), 트리거, 실행 계정(`Principal.UserId`·`RunLevel`), 사용 여부. 업데이터 분류는 F-08 DB의 `category: updater` 또는 실행 파일 이름 패턴(정의 파일)으로.
4. 범위 판정: 작업 보안 설명자에서 현재 사용자에게 쓰기 권한이 있으면 `User`, 없으면 `Machine`(작업자 필요).
5. 부팅 시간 기준값: 3.7절 `BootTimeCollector`가 최근 3회 이벤트 ID 100 `BootTime`을 제공한다(이 모듈은 저장만 요청).

#### 3.2.4 적용 로직

| 작업 | 순서 |
|---|---|
| 시작 프로그램 끄기 | Capture: 승인 값 `RegistryValueState`(없음 포함) → Apply: `03 00 00 00` + 현재 UTC FILETIME 8바이트를 `REG_BINARY`로 쓰기 → Verify: 다시 읽어 첫 바이트 홀수인지 확인 |
| 시작 프로그램 켜기 | Apply: `02 00 00 00` + 0 8바이트 → Verify: 첫 바이트 짝수 |
| 예약 작업 끄기/켜기 | Capture: `ScheduledTaskState(enabled, xmlSha256)` + XML을 `backup\<sessionId>\<itemId>.xml`로 저장 → Apply: `IRegisteredTask::put_Enabled(VARIANT_FALSE/TRUE)` → Verify: `get_Enabled` |

- 실행 키 값·시작 폴더 바로 가기·작업 정의는 **절대 삭제하지 않는다**(F-06 상세 6).
- `DoNotDisable` 항목은 Preview에서 `PolicyDecision.AllowedWithConfirmation`이 되고, UI 확인 없이 Apply에 들어오면 실행기가 거부한다.
- 업데이터 작업을 끌 때 UI가 F-12 이동 링크와 경고를 표시하도록 `ItemBadge.Updater`를 단다.
- 적용 후 '다음 부팅부터 효과' 안내와 부팅 기준값 저장(`cache\boot-baseline.json`)을 실행기가 세션 종료 시 요청한다.

#### 3.2.5 롤백 로직

- 시작 프로그램: `Before.Exists == false`면 승인 값 삭제, 아니면 **같은 종류·같은 바이트**로 쓰기(F-06 인수 조건 2).
- 예약 작업: `put_Enabled(before.Enabled)`. XML은 비교·수동 복구용이며 자동 재등록하지 않는다(A-5.3.3). 롤백 시 작업이 사라졌으면 `TargetGone`, XML의 해시가 현재와 다르면(앱 업데이트로 작업 재등록) 충돌로 보고.
- 충돌 확인: `ReadStateAsync`로 현재 값을 읽어 `ExpectedAfter`와 다르면 `Conflict` → 사용자 확인 후 `OverwriteConfirmedByUser`로 재요청.

#### 3.2.6 보호 규칙(제외 대상)

| 대상 | 처리 | 계층 |
|---|---|---|
| `RunOnce`, `RunServices*`, Winlogon `Userinit`/`Shell`, `AppInit_DLLs`, Active Setup, 셸 확장 | 수집하지 않음 | L1 |
| `\Microsoft\` 아래 예약 작업, TrustedInstaller 소유 작업 | 목록 제외 + `SetTaskEnabled` 명령에서 경로 검사로 거부 | L1 |
| 백신·IME·터치패드·오디오·그래픽 유틸·접근성 도구·국내 금융·보안 에이전트 필수 항목 | '끄지 마세요' 배지, 확인 후 허용 | L3 |
| 그룹 정책으로 배포된 Run 항목, 관리되는 PC의 HKLM 항목 | 변경 불가(C8) | 정책 |
| 우리 제품 자신의 `\Nimbus\ScheduledCleanup` | F-07 목록에서 제외(F-19 화면에서 관리) | L1 |
| 사용자가 제외한 항목(`startupItem` 제외) | 목록에 '제외됨'으로 표시, 선택 불가 | L4 |

#### 3.2.7 예외 처리

| 상황 | 처리 |
|---|---|
| HKLM·공용 시작 폴더·시스템 작업 변경 시 UAC 거부 | 해당 항목 `E_ACCESS_DENIED`, 원래 상태 유지 |
| 실행 파일 없음 | `FileMissing` 배지, 끄기만 허용, 삭제 기능 없음 |
| `StartupApproved` 키 자체가 없음 | 끌 때 키를 만들고, Capture는 `Exists=false` → 롤백 시 값만 삭제(키는 남김) |
| 작업 스케줄러 서비스 응답 없음(`SCHED_E_SERVICE_NOT_RUNNING`) | F-07 스캔 `Failed`, F-06은 정상 |
| 작업 `put_Enabled`가 `E_ACCESS_DENIED`(보호 작업) | `E_PROTECTED`로 건너뜀 |
| 앱이 스스로 다시 켬 | 외부 변경 감지로 알림만(N12) |
| 이벤트 로그 비활성·기록 부족 | 비교 카드 대신 안내(feature-spec 2.3) |

#### 3.2.8 테스트 방법

| 종류 | 내용 |
|---|---|
| 단위(페이크 레지스트리) | 값 없음/`02`/`06`/`03`/`07` 판정, 끄기→롤백 시 바이트 동일, 값 없던 항목 롤백 시 값 삭제, 32·64비트 뷰 구분 |
| 단위(페이크 작업 스케줄러) | `\Microsoft\` 경로가 대소문자·`\\`·후행 공백 변형에도 거부, 작업 사라짐·XML 변경 충돌 |
| 단위(F-08) | 상위 30개 금융·보안 에이전트 픽스처(서명자·파일명·제품명)에 매칭률 100% |
| VM 통합 | 픽스처 앱(테스트 서명된 더미 exe)을 HKCU Run·HKLM Run32·시작 폴더·로그온 작업으로 등록 → 끄기 → 작업 관리자 '시작 앱' 상태를 UI Automation으로 읽어 '사용 안 함' 확인, 실행 키 값 잔존 → 롤백 후 원래 바이트 확인 → 재부팅 후 실제로 실행되지 않음(프로세스 목록) |
| VM 통합(부팅 시간) | 3회 재부팅 자동화 후 효과 리포트 카드 표시(Windows 10·11 각각) |

---

### 3.3 서비스 프리셋 (F-09) — v1.x

> feature-spec 5.2절에 따라 MVP에서 출시하지 않는다. MVP 코드가 이 설계를 막지 않도록 모델·명령 자리를 미리 정한다. IPC 명령 `SetServiceStartType`은 v1.x에서 화이트리스트(A-3.2.5)에 추가한다.

#### 3.3.1 대상·API

| 항목 | 값 |
|---|---|
| 기술자 | F-09, Machine, Required, High, Full, Elevated 전용, LockedOnManagedPc, 순서 400 |
| 열거 | `EnumServicesStatusExW(SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_STATE_ALL)` — 드라이버(`SERVICE_DRIVER`)는 열거하지 않음 |
| 구성 | `QueryServiceConfigW`(시작 유형, 이미지 경로, 계정), `QueryServiceConfig2W`(`SERVICE_CONFIG_DELAYED_AUTO_START_INFO`, `SERVICE_CONFIG_TRIGGER_INFO`, `SERVICE_CONFIG_DESCRIPTION`), `EnumDependentServicesW`, 구성의 `lpDependencies` |
| 서명자 | 이미지 경로(`svchost.exe -k` 그룹이면 `HKLM\SYSTEM\CurrentControlSet\Services\<이름>\Parameters\ServiceDll`) → `ISignatureInspector` |
| 변경 | `ChangeServiceConfigW(dwStartType = SERVICE_DEMAND_START, 나머지 SERVICE_NO_CHANGE)`, `ChangeServiceConfig2W(SERVICE_CONFIG_DELAYED_AUTO_START_INFO, FALSE)` |

#### 3.3.2 스캔 로직

1. Win32 서비스를 열거하고 서명자가 Microsoft인 서비스(`IsMicrosoft` 또는 Windows 카탈로그 서명)는 **결과에 넣지 않는다**.
2. 남은 서비스에서 L1·L3 제외(보안 제품, '끄지 마세요' 에이전트, WSC에 등록된 백신 제품의 서비스)를 빼고, 시작 유형이 자동(지연 포함)인 서비스만 후보로 둔다.
3. 프리셋 판정: F-08 DB의 `servicePreset: "conservativeManual"` 항목과 매칭되면 '보수적' 프리셋 후보, 아니면 '사용자 지정' 목록에만.
4. 의존 관계: 다른 서비스가 이 서비스에 의존하면 보수적 프리셋에서 제외하고 `HasDependents` 배지.

#### 3.3.3 적용 로직

1. `ChangeSet.RestorePoint = Mandatory` — 복원 지점 생성 실패 시 실행기가 세션의 서비스 항목을 전부 `Skipped`(A-6.1).
2. Capture: `ServiceState(startType, delayedAutoStart, hasTriggers, wasRunning, imagePathSha256)`.
3. Apply: 시작 유형만 '수동'으로. **실행 중인 서비스는 중지하지 않는다**('다음 부팅부터 적용'). '사용 안 함'은 사용자 지정 고급 옵션에서만(`Desired.StartType = Disabled`).
4. Verify: `QueryServiceConfigW`로 시작 유형·지연 여부 재확인.

#### 3.3.4 롤백 로직

- `ChangeServiceConfigW(before.StartType)` + 지연 자동 시작 복원. 이미지 경로 해시가 다르면(서비스 재설치) `Conflict`.
- 원래 실행 중이었고 지금 멈춰 있으면 `StartServiceW`(A-5.3.3). 롤백 성공 후에도 '정상 동작하지 않으면 복원 지점으로 시스템 복원' 안내.

#### 3.3.5 보호 규칙

Microsoft 서명 서비스 전부, 드라이버 서비스, `wuauserv`·`bits`·`WaaSMedicSvc`·`WinDefend`·`SecurityHealthService`·`mpssvc`·`CryptSvc`·`DiagTrack`(L1, 서명 판정과 별개로 이름으로도 거부), 보호된 프로세스(`SERVICE_LAUNCH_PROTECTED_*`) 서비스, WSC 등록 백신·방화벽 제품 서비스, L3 '끄지 마세요', 관리되는 PC(기능 전체 비활성, C8).

#### 3.3.6 예외 처리

| 상황 | 처리 |
|---|---|
| 의존받는 서비스 존재 | 보수적 제외, 사용자 지정은 경고 후 선택 |
| 복원 지점 실패 | 서비스 변경 없음(계속 선택지 없음) |
| `ERROR_ACCESS_DENIED`(보호 서비스) | `E_PROTECTED`, 건너뜀 |
| 기능 업데이트로 기본값 복귀 | 외부 변경 알림, 자동 재적용 없음 |

#### 3.3.7 테스트 방법

- 단위: 서비스 페이크로 Microsoft 서명 서비스가 어떤 프리셋에도 없음, 보수적 프리셋에 `Disabled` 없음, 복원 지점 실패 주입 시 변경 0건, 롤백 후 시작 유형·지연 여부 동일.
- VM 통합: 테스트 서명된 더미 서비스 3개(자동/지연 자동/트리거) 설치 → 프리셋 적용 → 재부팅 후 미실행 확인 → 롤백 → 재부팅 후 원래 상태. 시스템 보호 꺼진 VM에서 적용 시 변경 0건. 도메인 가입 VM에서 메뉴 비활성.

---

### 3.4 프라이버시 설정 (F-10 '권장' 등급)

#### 3.4.1 대상·레지스트리 키

- 기술자: F-10, User, None, Low, Full, Ui 전용, 순서 200. **HKCU만** 다룬다(F-10 인수 조건 1).
- 경로·값은 코드에 두지 않고 정의 파일 `registry-map`(A-7.1)에서 OS 빌드 범위별로 읽는다. 아래는 2026-12 기준 매핑 표 초안이며 각 값은 VM에서 설정 앱 토글과 대조해 확정한다 `[가정]`.

| 설정 ID | 항목 | 키(HKCU 기준) · 값 | 끔 값 | 빌드 범위(초안) |
|---|---|---|---|---|
| `privacy.advertisingId` | 광고 ID | `Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo` · `Enabled` (DWORD) | 0 | 19045+ |
| `privacy.tailoredExperiences` | 맞춤형 환경 | `Software\Microsoft\Windows\CurrentVersion\Privacy` · `TailoredExperiencesWithDiagnosticDataEnabled` | 0 | 19045+ |
| `privacy.languageList` | 언어 목록 접근 | `Control Panel\International\User Profile` · `HttpAcceptLanguageOptOut` | 1 | 19045+ |
| `privacy.settingsSuggestions` | 설정 앱 추천 콘텐츠 | `Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager` · `SubscribedContent-338393Enabled`, `-353694Enabled`, `-353696Enabled` | 0 | 19045+ |
| `privacy.startRecommendations` | 시작 메뉴 추천 | Win11: `Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced` · `Start_IrisRecommendations` / Win10: `ContentDeliveryManager` · `SubscribedContent-338388Enabled` | 0 | 26100+ / 19045 |
| `privacy.lockScreenTips` | 잠금 화면 팁 | `ContentDeliveryManager` · `RotatingLockScreenOverlayEnabled`, `SubscribedContent-338387Enabled` | 0 | 19045+ |
| `privacy.tipsNotifications` | 사용 팁·제안 알림 | `ContentDeliveryManager` · `SubscribedContent-338389Enabled` | 0 | 19045+ |
| `privacy.activityHistory` | 활동 기록 저장 | 사용자 범위 값 위치 `[가정]` PoC에서 확정(정책 값 `HKLM\...\System\PublishUserActivities`는 F-11 범위) | — | 확정 후 |

- 한 설정 ID가 여러 값을 묶을 수 있다(예: `settingsSuggestions` 3개 값). **설정 ID = 1 항목, 값마다 `PlannedChange` 1개**로 만들어 값 단위로 캡처·롤백하고, UI는 설정 ID 단위로 묶어 보여 준다.
- 정책 고정 확인 키(읽기 전용): `HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo\DisabledByGroupPolicy`, `HKLM|HKCU\SOFTWARE\Policies\Microsoft\Windows\CloudContent\*`, `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\*` 등 — 매핑 표 항목마다 `policyKeys` 목록으로 둔다.

#### 3.4.2 스캔 로직

1. 현재 OS 빌드(`CurrentBuild` + `UBR`)에 맞는 매핑 표 항목만 고른다. 없으면 항목을 만들지 않고 `ScanIssue("privacy.unmappedBuild")`로 '아직 확인되지 않음' 안내(F-10 상세 4).
2. 값마다 `RegistryValueState` 읽기. 모든 값이 이미 '끔'이면 항목은 '이미 적용됨'으로 표시하고 기본 선택하지 않는다.
3. `policyKeys` 중 하나라도 값이 있으면 `OrgPolicy` 배지 + 선택 불가(feature-spec 2.5 예외).
4. 에디션 필터: 매핑 항목의 `editions`에 현재 에디션이 없으면 숨김(F-22 인수 조건 3).

#### 3.4.3 적용 로직

Capture(값 없음 포함) → `RegSetValueExW`(매핑 표의 종류·값) → Verify: 다시 읽어 일치 확인. 일치하지 않으면 실행기가 자동 롤백하고 '적용되지 않음' + `ms-settings:` 바로 가기(매핑 표의 `settingsUri`). 일부 값은 탐색기·설정 앱이 즉시 반영하지 않을 수 있어 적용 후 `WM_SETTINGCHANGE`(`"ImmersiveColorSet"` 아님, `lParam = "Policy"`)를 브로드캐스트한다 `[가정]` 반영 방식은 PoC 확인.

#### 3.4.4 롤백 로직

`Before.Exists == false` → `RegDeleteValueW`, 아니면 원래 종류·바이트로 쓰기(F-10 인수 조건 5). 키가 우리가 만든 것이어도 키는 지우지 않는다(다른 값이 생겼을 수 있음).

#### 3.4.5 보호 규칙

- HKLM 쓰기 없음(이 모듈의 `RegistryWriter`는 HKCU 접두어만 허용하도록 생성). hosts 파일·방화벽 규칙·`DiagTrack`·`dmwappushservice`는 어떤 경우에도 변경하지 않는다(L1, F-10 인수 조건 3).
- 매핑 표가 L2 허용 키 접두어(`HKCU\Software\Microsoft\Windows\CurrentVersion\`, `HKCU\Control Panel\International\User Profile`) 밖의 키를 가리키면 로더가 정의 파일을 거부한다.

#### 3.4.6 예외 처리

| 상황 | 처리 |
|---|---|
| 정책으로 고정 | 선택 불가, 사유 표시 |
| 매핑 표에 없는 빌드 | 항목 숨김, 매핑 표 업데이트 확인 링크 |
| 재확인 불일치 | 자동 롤백 + '적용되지 않음' |
| 기능 업데이트 후 기본값 복귀 | 외부 변경 알림, '다시 적용'은 사용자 조작으로만 |
| HKCU 키 쓰기 거부(보안 제품 차단 등) | `E_ACCESS_DENIED`, 설정 앱 바로 가기 |

#### 3.4.7 테스트 방법

- 단위: 페이크 레지스트리로 값 없음→끔→롤백 시 값 삭제, 값 있음→롤백 시 원래 값, 정책 키 존재 시 선택 불가, 매핑 없는 빌드에서 항목 0개, L2 밖 키를 가리키는 매핑 표 거부.
- VM 통합(**설정 앱 대조**): Windows 10 22H2, Windows 11 24H2, 25H2에서 '권장 모두 적용' → FlaUI로 설정 앱 각 페이지 토글이 '끔'인지 확인 → 롤백 → 토글 원래 상태. 표준 사용자 계정에서 UAC 없이 완료.
- 회귀: 월간 누적 업데이트·기능 업데이트 후 2주 안에 같은 시나리오 재실행(NFR-R7). 실패하면 매핑 표에서 해당 빌드 범위를 닫는 정의 파일 업데이트를 먼저 배포한다.

---

### 3.5 앱 업데이트 — WinGet (F-12)

#### 3.5.1 대상·API

| 항목 | 값 |
|---|---|
| 기술자 | F-12, Both(설치 범위 기준), Partial, Medium, Partial, **Ui 전용**(A-8: Elevated·Scheduled는 이 모듈을 참조하지 않음), LockedOnManagedPc 아님(사용자 앱 범위) `[가정]` RO-2 리뷰에서 관리되는 PC 정책 확인, 순서 400(원클릭 적용 대상 아님) |
| 사용 가능 여부 | `PackageManager.FindPackagesForUser("", "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe")` 버전 확인 → COM 활성화 시도 |
| COM API | `Microsoft.Management.Deployment`(WinGet COM, 앱 설치 관리자의 out-of-proc 서버): `PackageManager.GetPackageCatalogs()`, `CreateCompositePackageCatalog(LocalCatalogs + winget 원격)`, `PackageCatalogReference.ConnectAsync()`, `PackageCatalog.FindPackagesAsync(FindPackagesOptions)`, `CatalogPackage.IsUpdateAvailable`/`InstalledVersion`/`DefaultInstallVersion`, `PackageManager.UpgradePackageAsync(package, InstallOptions)`·`InstallPackageAsync` |
| 상호 운용 | CsWinRT 투영 + 활성화 팩토리 `[가정]` AOT·out-of-proc 활성화 방식은 tech-stack.md PoC 항목 |
| 실행 중 여부 | ARP `InstallLocation`(`HKLM|HKCU\...\Uninstall\<키>`) 아래 이미지 경로를 가진 프로세스 |

#### 3.5.2 스캔 로직

1. WinGet 사용 불가(미설치·COM 활성화 실패·최소 버전 미만) → `ScanStatus.NotApplicable` + `ScanIssue("winget.unavailable")`(Store 링크 안내).
2. 로컬 카탈로그 + `winget` 원격 소스 복합 카탈로그로 설치된 패키지 조회. `msstore` 소스 패키지는 '업데이트 있음'만 표시하고 `Badges=[StoreManaged]`, 선택 불가(Store로 안내).
3. 각 업데이트 가능 패키지: 이름, 현재·새 버전, 게시자, 설치 범위(`PackageScope.User|Machine` → Machine이면 `Shield` 배지), 실행 중 여부, '보안 관련 앱' 배지(정의 파일 `app-categories`의 브라우저·PDF·압축·런타임 패키지 ID 목록), 국내 앱 미검증 배지(`app-categories.unverifiedKr`).
4. 오매칭 의심: 설치된 버전의 설치 관리자 유형·로캘과 새 버전 기본 설치 관리자의 유형·로캘이 다르면 `Badges=[NeedsManualCheck]`, 선택 불가.
5. 결과는 `cache\winget.json`에 시각과 함께 저장(오프라인 시 표시용, A-5.1). **`DefaultSelected`는 항상 false**(F-12 상세 4).

#### 3.5.3 적용 로직

1. 선택된 패키지를 **순차** 처리. 적용 직전 실행 중이면 `E_PRECONDITION`('○○를 닫은 뒤 업데이트합니다') — UI가 대기/건너뛰기 제공, 강제 종료 없음.
2. Capture: `AppPackageState(installedVersion, scope, installerType, locale)`.
3. Apply: `InstallOptions { PackageInstallScope = 설치된 범위, PackageInstallMode = Silent, AcceptPackageAgreements = true(사용자가 화면에서 동의한 경우에만), AllowHashMismatch = false }`로 `UpgradePackageAsync`. 진행 이벤트(`InstallProgress.State`: Queued → Downloading → Installing → PostInstall)를 UI 진행 표시에 연결. 컴퓨터 범위 설치의 UAC는 설치 관리자가 요청한다(우리 작업자를 거치지 않음).
4. Verify: 로컬 카탈로그에서 다시 찾아 `InstalledVersion == 목표 버전`. `InstallResult.RebootRequired`면 `RebootRequired = true`, 상태 '재부팅 후 완료'.

#### 3.5.4 롤백 로직(부분)

- `RollbackKind.Partial`. 실행 전 '앱 설정은 되돌아가지 않을 수 있습니다' 확인(F-20 예외).
- `InstallPackageAsync`에 `InstallOptions.PackageVersionId = 이전 버전` + 같은 범위로 재설치. 하위 버전 설치를 거부하는 설치 관리자는 `InstallOptions.Force` 사용 여부를 PoC에서 정한다 `[가정]`.
- 이전 버전 매니페스트가 카탈로그에 없으면 `TargetGone`('이전 버전을 저장소에서 찾을 수 없어 되돌릴 수 없습니다').

#### 3.5.5 보호 규칙

- 원클릭(F-01)·예약 실행(F-19)에서 호출되지 않음: 기술자의 `AllowedHosts = Ui`, F-01 오케스트레이터는 F-12를 스캔만 하고 적용 목록에 넣지 않는다.
- 자체 업데이트 DB·다운로드 서버 없음: 네트워크 접근은 WinGet COM 경유만(분석기 규칙: 이 프로젝트에서 `HttpClient` 금지).
- 우리 제품 자신의 패키지, 앱 설치 관리자(`Microsoft.AppInstaller`), `Microsoft.WindowsTerminal` 같은 OS 구성 요소 패키지는 목록에서 제외(정의 파일 `app-categories.excluded`).
- 오매칭 의심·국내 미검증 앱은 단축 선택에서 제외.

#### 3.5.6 예외 처리

| 상황 | 처리 |
|---|---|
| WinGet 없음·구버전 | Store 설치 안내, 직접 설치하지 않음 |
| 소스 업데이트 실패·오프라인 | 마지막 조회 결과를 시각과 함께 표시 |
| 앱 실행 중 | 대기 또는 건너뛰기 |
| 설치 관리자 실패 | `InstallResult.Status`·`InstallerErrorCode` → 사용자 문구 매핑 표(리소스) |
| 컴퓨터 범위 앱 UAC 거부 | 해당 앱만 `E_ACCESS_DENIED` |
| COM 서버 비정상 종료(`RPC_E_DISCONNECTED`) | 현재 앱 `Failed`, 다음 앱 전 재연결 1회 |

#### 3.5.7 테스트 방법

- 단위: `IWinGetClient` 페이크(설치 목록·결과 코드 주입)로 기본 선택 0개, 선택하지 않은 앱 미호출, 실행 중 앱 대기, 오매칭 의심 선택 불가, 결과 코드 매핑.
- 정적 검사: 이 프로젝트 외에 WinGet 호출 없음, `HttpClient`·소켓 사용 없음.
- VM 통합: 로컬 테스트 소스(사설 REST 소스 또는 `winget source add` 로컬 매니페스트) `[가정]`에 테스트 앱 v1.0/v1.1 등록 → 업데이트 → 롤백(v1.0 재설치) → 실행 중 상태에서 프로세스 생존. 앱 설치 관리자를 제거한 Windows 10 이미지에서 안내 화면 표시·크래시 없음.
- 네트워크 캡처: 업데이트 중 연결 대상이 WinGet 소스·설치 파일 URL뿐인지 확인(F-12 인수 조건 6).

---

### 3.6 대용량 파일 탐색 (F-14)

#### 3.6.1 대상·API

| 항목 | 값 |
|---|---|
| 기술자 | F-14, User, None, Low, None(휴지통에서 사용자가 복원 가능), Ui 전용, 순서 400, ScanTimeout 없음(점진 표시·사용자 중단) |
| 열거 | `FindFirstFileExW(FindExInfoBasic, FIND_FIRST_EX_LARGE_FETCH)` 반복(관리자 권한·MFT 직접 읽기 없음) |
| 크기 | 논리 크기(`nFileSizeHigh/Low`). 온라인 전용 판정: `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS`(0x400000) 또는 `FILE_ATTRIBUTE_OFFLINE` 또는 `FILE_ATTRIBUTE_RECALL_ON_OPEN` → 로컬 용량 제외 + `CloudOnly` 배지 |
| 휴지통 이동 | `IFileOperation`(`FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR | FOF_WANTNUKEWARNING`, `FOFX_RECYCLEONDELETE`, `FOFX_EARLYFAILURE`) + `IFileOperationProgressSink` |
| 휴지통 사용 가능 | 대상 볼륨이 고정 드라이브이고 해당 볼륨의 휴지통이 꺼져 있지 않은지(`HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\BitBucket\Volume\{GUID}\NukeOnDelete` != 1) |

#### 3.6.2 스캔 로직

1. 기본 루트는 사용자 프로필(`FOLDERID_Profile`). 사용자가 다른 폴더·볼륨을 고를 수 있다.
2. 재분석 지점은 따라가지 않는다. 시스템 폴더(`%WINDIR%`, `%ProgramFiles%`, `%ProgramFiles(x86)%`, `%ProgramData%`)는 크기만 집계하고 파일 목록에는 '시스템 폴더' 묶음으로만 넣는다.
3. 폴더 크기 트리(트리맵·표 보기 공용 모델)와 크기 상위 100개 파일(최소 힙, 기본 최소 크기 500MB, 필터: 형식·마지막 사용)을 동시에 만든다.
4. 500ms마다 부분 결과를 UI로 보낸다(첫 결과 5초 안, NFR-P2). 결과는 메모리에만 두고 디스크에 쓰지 않는다(A-5.5).

#### 3.6.3 적용 로직

1. 사용자가 고른 파일마다 `FileTarget(fullPath, size, lastWriteUtc)`로 `PlannedChange`를 만든다(이력에는 경로 없이 `FileSetState(count, bytes)`만 기록).
2. 적용 직전 크기·수정 시각이 스캔 결과와 같은지 확인(다르면 `E_TARGET_CHANGED`, 목록 갱신).
3. 휴지통 사용 불가 볼륨이면 버튼 비활성화(Apply에 들어오지 않음). `IFileOperation` 실행 중 `FOF_WANTNUKEWARNING`으로 '영구 삭제' 확인이 필요해지면 **항상 취소**로 응답한다 `[가정]` 확인 대화 상자를 가로채는 방법(`IFileOperationProgressSink::PreDeleteItem`의 `TSF_DELETE_RECYCLE_IF_POSSIBLE` 플래그 검사 후 `E_ABORT`)은 PoC로 확정.
4. Verify: 원래 경로에 파일이 없고 `PostDeleteItem`의 `psiNewlyCreated`(휴지통 항목)가 null이 아님.

> **PoC 결과(RO-88, 2026-12-13, Windows 11 10.0.26300, 임시 폴더 파일 1개).** `IFileOperation`(`FOF_ALLOWUNDO | FOF_NOCONFIRMMKDIR | FOF_WANTNUKEWARNING | FOF_NOERRORUI | FOF_SILENT | FOFX_RECYCLEONDELETE | FOFX_EARLYFAILURE`) + `Advise`한 진행 싱크로 확인했다. 휴지통으로 가는 삭제는 `PreDeleteItem`에 `dwFlags = 0x280`이 오고 `TSF_DELETE_RECYCLE_IF_POSSIBLE`(0x80)이 켜져 있다. `PostDeleteItem`의 `hrDelete`는 `0x00270008`(COPYENGINE_S_* 성공 코드, 음수가 아니면 성공으로 취급)이고 `psiNewlyCreated`에서 `SIGDN_FILESYSPATH`로 `C:\$Recycle.Bin\...` 경로를 얻었다. 따라서 구현은 0x80이 꺼진 `PreDeleteItem`(= 영구 삭제가 될 상황)에서만 `E_ABORT`로 취소한다. **이 PC에서 확인하지 못한 것:** 0x80이 꺼진 실제 사례(`NukeOnDelete=1` 볼륨, 휴지통 용량 초과, 네트워크·USB 드라이브)에서 `E_ABORT` 취소가 실제로 파일을 보존하는지는 VM 통합 시험(3.6.7)에서 확인한다. 어떤 경우에도 적용 전 단계(`VolumeTrashInfo.CanRecycle`)가 이런 볼륨을 이동 불가로 먼저 막는다.

#### 3.6.4 롤백 로직

- 앱 안 롤백은 제공하지 않는다(`RollbackKind.None`). 대신 결과 화면과 이력에 '휴지통 열기'(`shell:RecycleBinFolder`)를 제공해 Windows 휴지통의 '복원'으로 되돌리게 한다(F-14 인수 조건 2).
- 같은 화면을 떠나기 전에는 메모리에 있는 `psiNewlyCreated` 목록으로 '방금 옮긴 파일 되돌리기'(휴지통 항목의 `undelete` 동사 호출)를 제공한다. 이 목록은 저장하지 않는다.

#### 3.6.5 보호 규칙

영구 삭제 경로 없음(코드에 `FileDispositionInfo` 호출 금지 — 이 프로젝트는 `IFileSystemWriter`를 받지 않음), 시스템 폴더 개별 파일 동작 없음, 온라인 전용 파일은 동작 대상 아님(다운로드 유발 방지), 네트워크·이동식 드라이브는 '탐색기에서 열기'만.

#### 3.6.6 예외 처리

| 상황 | 처리 |
|---|---|
| 접근 거부 폴더 | 건너뛰고 개수 표시 |
| 탐색 중 파일 삭제·이동 | `E_TARGET_GONE`, '파일이 더 이상 없음' |
| 휴지통 용량 초과·네트워크 드라이브 | '휴지통으로 보낼 수 없습니다', 영구 삭제로 대체하지 않음 |
| 휴지통 꺼진 볼륨 | 버튼 비활성화 |
| 파일 수 과다 | 점진 표시, 사용자 중단 |

#### 3.6.7 테스트 방법

- 단위: 페이크 FS로 상위 N 정렬, 재분석 지점 미추적, 온라인 전용 속성 파일 제외, 시스템 폴더 묶음 처리.
- VM 통합: OneDrive 온라인 전용 픽스처(`attrib +U -P` 상당 속성) 포함 30만 개 파일 데이터 세트에서 시간 측정(NFR-P2), 휴지통 이동 후 휴지통에서 복원 가능, `NukeOnDelete=1` 볼륨에서 버튼 비활성화, USB 드라이브에서 휴지통 이동 불가.
- 접근성: FlaUI로 트리맵 대체 표 보기의 행·열 이름 확인(NFR-A3).

---

### 3.7 시스템 상태 수집 (F-16 · F-17 · F-22)

#### 3.7.1 구성

읽기 위주 모듈로, 타일별 **수집기(`IHealthCollector`)**의 묶음이다. 각 수집기는 독립 타임아웃(기본 5초, 이벤트 로그·WinGet 캐시 15초)을 가지며, 하나가 실패해도 나머지는 표시된다(F-16 인수 조건 6).

```csharp
public interface IHealthCollector
{
    string TileId { get; }                       // "storage", "boot", "background", "security", "updates", "disk", "lastAction", "win11Readiness", "environment"
    TimeSpan Timeout { get; }
    Task<HealthTileResult> CollectAsync(ScanContext ctx, CancellationToken ct);
}

public enum HealthGrade { Good, Advisory, ActionNeeded, Unknown }
public sealed record HealthTileResult(string TileId, HealthGrade Grade, IReadOnlyDictionary<string, string> Facts, string? LinkedModuleId, ErrorInfo? Error);
```

| 모듈 | 기술자 |
|---|---|
| `HealthModule` | F-16, User, None, Low, None, Ui, 순서 400 — 변경 항목 없음(`PreviewAsync`는 빈 ChangeSet) |
| `Win10ReadinessModule` | F-17, Both, Partial, Low, Full(위험 설정 복원), Ui+Elevated, Windows 10에서만 활성 |
| `EnvironmentDetector` | F-22 — 모듈이 아니라 `PolicyContext`를 만드는 엔진 서비스(앱 시작 시 1회, 세션 동안 캐시) |

#### 3.7.2 수집 대상·API

| 타일/수집기 | 데이터 | API(관리자 권한 불필요) |
|---|---|---|
| storage | 볼륨별 여유 공간·사용률 | `GetLogicalDrives` + `GetDiskFreeSpaceExW`, `GetDriveTypeW` |
| boot | 최근 부팅 시간, 최근 3회 평균 | `EvtQuery("Microsoft-Windows-Diagnostics-Performance/Operational", "*[System[EventID=100]]", EvtQueryReverseDirection)` → `EventData/BootTime`(ms) |
| background | 상주 프로세스 수, 메모리 상위 5개 앱 | `CreateToolhelp32Snapshot` + `GetProcessMemoryInfo`(`PROCESS_QUERY_LIMITED_INFORMATION`), 같은 앱 이름별 합산 |
| security | 백신 제품·실시간 보호 상태, WU 동작 여부·마지막 설치일, OS 지원 상태 | `IWSCProductList`(wscapi, `WSC_SECURITY_PROVIDER_ANTIVIRUS`) → `get_ProductName`/`get_ProductState`, `wuauserv` 시작 유형(`IServiceReader`), WUA `IUpdateSearcher::QueryHistory`(최근 성공 설치 날짜), OS 지원 상태는 정의 파일 `health-thresholds.osSupport` |
| updates | 업데이트 가능 앱 수 | `cache\winget.json`(3.5절, 없으면 '확인 안 됨') |
| disk | 매체 종류, 마지막 최적화, TRIM | 3.8.1절 F-23 수집기 공유 |
| lastAction | 마지막 정리·변경 일시 | `history\index.json` |
| win11Readiness(F-17) | TPM 2.0, 보안 부팅, UEFI, CPU, RAM, 저장소 | `Tbsi_GetDeviceInfo`(TPM 버전, 권한 불필요), `HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State\UEFISecureBootEnabled`, `GetFirmwareType`, `HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0\ProcessorNameString` + 정의 파일 `cpu-support`, `GetPhysicallyInstalledSystemMemory`, 시스템 볼륨 전체 크기 |
| environment(F-22) | 도메인·Entra·MDM, 에디션, 빌드 | `NetGetJoinInformation`, `NetGetAadJoinInformation`, `HKLM\SOFTWARE\Microsoft\Enrollments\*`(`EnrollmentType`·`ProviderID` 값이 있는 하위 키), `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion`(`EditionID`, `CurrentBuild`, `UBR`), `GetProductInfo` |

- TPM 조회가 `Tbsi_GetDeviceInfo`로 실패하면 `QueryElevatedInfo`(A-3.2.5, 사용자가 '관리자 권한으로 확인'을 누른 경우만)로 `Win32_Tpm`을 조회한다.
- 등급 기준(예: 여유 공간 10% 미만 = 조치 필요)은 정의 파일 `health-thresholds`에서 읽는다(F-16 상세 2).

#### 3.7.3 스캔 로직

1. 모든 수집기를 병렬 실행하고, 저장 공간·보안 타일을 먼저 그린다(3초 목표, NFR-P3). 느린 수집기(boot, updates)는 늦게 채운다.
2. 서드파티 백신이 WSC에 등록돼 실시간 보호가 켜져 있으면 보안 '양호'(Defender 수동 모드를 문제로 보지 않음).
3. F-17 위험 설정 점검(Windows 10만): ① `wuauserv` 시작 유형이 `Disabled` ② `HKLM\SOFTWARE\Policies\Microsoft\Windows Defender` 아래 `DisableAntiSpyware` 또는 `Real-Time Protection\DisableRealtimeMonitoring` = 1 이면서 WSC에 다른 백신이 없음. 관리되는 PC면 점검하지 않고 '조직에서 관리' 표시(C8).
4. 각 위험 설정은 `ScanItem`(Machine, Low, Full, `DefaultSelected=false`)으로 만든다 — 사용자 확인 후에만 적용(F-17 인수 조건 5).
5. F-22: 감지 API 하나라도 실패하면 `ManagedPcState.Managed(reason: DetectionFailed)`(P-6).

#### 3.7.4 적용 로직(F-17 위험 설정 복원만)

- IPC 명령 `RestoreRiskySetting`(작업자): 
  - `wuauserv`: Capture `ServiceState` → `ChangeServiceConfigW(SERVICE_DEMAND_START)`(Windows 10 기본값 '수동') → Verify.
  - Defender 정책: Capture `RegistryValueState`(값별) → `RegDeleteValueW` → Verify(값 없음). 변조 방지(Tamper Protection)로 거부되면 `E_PROTECTED` + 'Windows 보안 앱에서 직접 켜기' 안내.
- 시스템 범위 설정 변경이므로 복원 지점 `Attempt`(A-6.1).

#### 3.7.5 롤백 로직

F-17 복원 항목만 롤백 대상(서비스 시작 유형·정책 값 원복, F-20 인수 조건 1). 롤백 전 '보안 설정을 다시 끈 상태로 되돌립니다' 경고를 추가로 표시한다. 그 밖의 수집기는 읽기 전용이라 롤백이 없다.

#### 3.7.6 보호 규칙

- 대시보드에 '메모리 정리' 같은 동작 버튼 없음(N2). 백그라운드 타일은 '앱을 닫거나 시작 프로그램을 끄세요' 안내와 F-06 링크만.
- F-17 복원은 '켜는 방향'만 허용: 작업자는 `wuauserv`를 `Disabled`로, Defender 정책을 `1`로 쓰는 요청을 L1에서 거부한다.
- 관리되는 PC에서는 위험 설정 점검·복원 비활성화.

#### 3.7.7 예외 처리

| 상황 | 처리 |
|---|---|
| 수집기 실패·시간 초과 | 해당 타일 '정보를 가져오지 못함', 다른 타일 정상 |
| WSC 서비스 없음(LTSC·Server 등) | 보안 타일 `Unknown` |
| TPM·보안 부팅 조회 불가 | '관리자 권한으로 확인' 버튼, 거부 시 '확인 불가' |
| CPU 목록에 없음 | '목록 업데이트 필요 — PC 상태 검사 앱으로 확인' |
| 이벤트 로그 채널 비활성 | boot 타일 '기록 없음', 로그를 켜지 않음 |

#### 3.7.7a 구현 메모: 상태 스냅숏(RO-60, F-16 요약·F-22 안정성·F-18 데이터)

- `Nimbus.Modules.Health`의 `HealthSnapshotCollector`가 디스크 여유(`ISystemStatsReader`), 메모리, 업타임, 시작 프로그램 수(Run 키 중 StartupApproved로 '사용 안 함'이 아닌 것), 최근 30일 이벤트 건수(예기치 않은 종료·디스크 오류·앱 충돌)를 모은 `HealthSnapshot`을 만든다. 이벤트 로그를 읽지 못하면 해당 건수는 0이 아니라 null이다.
- 적용 전후 스냅숏은 `SessionRecord.Health`(`HealthSnapshotPair`)에 저장하고(`history.schema.json`의 `health`), `HealthSnapshotDiff.Compare`가 After - Before를 계산한다. 나빠진 값도 그대로 음수·양수로 둔다(UX-2).
- IHealthCollector 타일 수집기 묶음(타임아웃·등급)과 UI 연결은 이 작업에 포함하지 않았다.

#### 3.7.8 테스트 방법

- 단위: 수집기 페이크로 한 수집기 예외·시간 초과 시 다른 타일 결과 유지, 등급 경계값(10% 직전·직후), 감지 실패 시 관리되는 PC 판정, Windows 11에서 F-17 모듈 비활성.
- VM 통합: ① 서드파티 백신 설치 VM(평가판)에서 보안 '양호' ② `wuauserv` 사용 안 함 VM에서 복원 제안 → 적용 → 롤백 ③ 도메인 가입·Intune 등록 VM에서 잠금 표시 ④ TPM 없는 Hyper-V Gen1 VM, vTPM Gen2 VM에서 판정 차이 ⑤ 콜드 스타트 3초 측정(ETW 마커).

---

### 3.8 성능 설정 (F-23 · F-24 · F-25 · F-26)

feature-spec 2.11절의 MVP 성능 설정 4개 기능이다. 모두 `Nimbus.Modules.Performance` 안의 별도 모듈이며 롤백 가능한 설정 변경이다.

| 모듈 | 대상·API | 스캔 | 적용 | 롤백 | 보호 규칙 |
|---|---|---|---|---|---|
| **F-23 디스크 최적화** (Machine, Required, Low, Full(예약 작업)/None(최적화 실행)) | 매체 종류: 볼륨 핸들(접근 권한 0) + `IOCTL_STORAGE_QUERY_PROPERTY`(`StorageDeviceSeekPenaltyProperty`, `StorageDeviceTrimProperty`), 마지막 최적화: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Defrag\VolumeLastOptimized` `[가정]` 또는 `defrag /A` 결과, TRIM: `fsutil behavior query DisableDeleteNotify` 대신 `HKLM\SYSTEM\CurrentControlSet\Control\FileSystem\DisableDeleteNotification` 읽기, 예약 작업 `\Microsoft\Windows\Defrag\ScheduledDefrag` 사용 여부 | 볼륨별 상태, Dev Drive(ReFS, `GetVolumeInformationW` 파일 시스템 이름)는 '대상 아님' | '지금 최적화': 작업자 `RunDefragOptimize` → `%WINDIR%\System32\defrag.exe <볼륨> /O /U` (다른 옵션 없음). '예약 작업 켜기': 작업자 `SetScheduledDefragEnabled(true)` | 예약 작업 `Enabled` 원복(A-5.3.3 `scheduledTask`). 최적화 실행 자체는 롤백 없음 | `/D` 전통 조각 모음 금지(SSD 쓰기), `\Microsoft\` 작업 중 **`ScheduledDefrag` 켜기만** 예외 허용(끄기 거부) |
| **F-24 전원 모드·구성표** (User, None, Low, Full) | `PowerGetActiveScheme`, `PowerSetActiveScheme`, `PowerEnumerate`, Modern Standby 판정: `CallNtPowerInformation(SystemPowerCapabilities).AoAc`, 오버레이: `PowerGetEffectiveOverlayScheme`/`PowerSetActiveOverlayScheme` `[가정]` 비공개 API — 실패 시 `ms-settings:powersleep` 안내 | 현재 구성표·오버레이(AC/DC), 제조사 전원 앱 감지(정의 파일 프로세스 목록) | S3 기기: 기본 구성표 3개(균형 조정·고성능·절전) 중 전환. Modern Standby: 오버레이만 전환, **구성표 생성·복제 안 함** | 이전 활성 GUID·오버레이 복원 | 최대 절전 끄기·숨김 구성표 생성은 MVP 제외, 구성표 설정값(`PowerWrite*ValueIndex`) 변경 안 함 |
| **F-25 시각 효과 프리셋** (User, None, Low, Full) | `SystemParametersInfoW`(`SPI_GET/SETCLIENTAREAANIMATION`, `SPI_GET/SETANIMATION`, `SPI_GET/SETDROPSHADOW`, `SPI_GET/SETDRAGFULLWINDOWS`, `SPI_GET/SETUIEFFECTS`), 투명 효과 `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency`, `VisualFXSetting` | SPI 값 + 투명 효과 + 원격 세션 여부(`GetSystemMetrics(SM_REMOTESESSION)`) | 프리셋별 값 목록(균형: 애니메이션·투명 끔 / 성능 우선: + 그림자·드래그 중 창 내용 끔)을 항목별 `PlannedChange`로 쓰기, `SPIF_UPDATEINIFILE | SPIF_SENDCHANGE` | 항목별 이전 값 복원('복원' 버튼 = 세션 롤백) | `SPI_SETFONTSMOOTHING`은 어떤 프리셋에도 없음(분석기 규칙으로 상수 사용 금지), `UserPreferencesMask` 직접 쓰기 금지 |
| **F-26 게임 모드** (User, None, Low, Full) | `HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled`(DWORD) | 값(없음 = 기본 켜짐으로 해석) | 1/0 쓰기 | 값 없음이었으면 삭제, 아니면 원래 값 | FPS 수치 약속 문구 금지(리소스 검사) |

**공통 예외 처리**: UAC 거부(F-23) → 해당 항목만 건너뜀. `defrag` 종료 코드 0이 아님 → `E_EXTERNAL_TOOL` + 코드 표시, 실행 중 앱 종료돼도 OS 도구가 계속 처리함을 안내. 배터리 전원 → F-23 실행 전 경고. 오버레이 API 실패 → 설정 앱 바로 가기. 원격 세션 → F-25 '원격 세션 설정이 우선할 수 있음' 안내.

**공통 테스트 방법**:
- 단위: 각 모듈 Capture→Apply→Verify→Rollback 왕복으로 값이 변경 전과 같음(F-20 인수 조건 1), F-25 모든 프리셋에 글꼴 다듬기 미포함, F-23 SSD에서 `/O` 외 인수 생성 불가, F-24 Modern Standby 페이크에서 구성표 생성 API 미호출.
- VM 통합: F-23 Hyper-V 가상 디스크(SSD로 보고되도록 `Set-VMHardDiskDrive` 옵션 `[가정]`)와 HDD 매체 표시 확인, `ScheduledDefrag` 끄기 → 제품에서 켜기 → 롤백. F-24는 S3 VM에서 구성표 전환·롤백, Modern Standby는 실기기(5.3절 실기기 행) 검증. F-25 적용 즉시 반영(로그오프 없이 `SystemParametersInfo` 재조회). F-26 설정 앱 '게임 모드' 토글과 일치(FlaUI).

---

## 4. 정리 규칙 정의 파일 포맷 (`cleanup-rules`)

### 4.1 목표와 원칙

- **새 앱의 캐시 경로를 앱 업데이트 없이 추가**한다(예: 새로 인기를 얻은 메신저·런처의 Electron 캐시).
- 그러나 **정의 파일은 범위를 넓힐 수 없다**(P-5). 규칙은 컴파일된 허용 루트(L2) 아래의 하위 경로만 지정할 수 있고, 리프 이름 허용 목록·거부 목록(4.4절)을 통과해야 한다. 서명 키가 유출돼도 지울 수 있는 것은 '허용 루트 아래 캐시 이름 폴더'로 제한된다.
- 형식은 **JSON**이다. YAML은 쓰지 않는다: AOT 호환 파서를 추가로 들여야 하고(System.Text.Json 소스 생성기로 충분), 서명 대상 바이트가 정규화 방식에 따라 달라질 위험이 있다.
- 배포·서명·교체는 A-7(ECDSA P-256 분리 서명, 매니페스트 `definitions[]`, `defs\current.json` 원자 교체)을 따른다.

### 4.2 JSON Schema (`data/schemas/cleanup-rules.v1.schema.json`)

```json
{
  "$schema": "https://json-schema.org/draft/2020-12/schema",
  "$id": "https://schemas.example.invalid/ro/cleanup-rules/v1.json",
  "title": "cleanup-rules v1",
  "type": "object",
  "additionalProperties": false,
  "required": ["schemaVersion", "name", "version", "issuedAt", "minAppVersion", "rules"],
  "properties": {
    "schemaVersion": { "const": 1 },
    "name": { "const": "cleanup-rules" },
    "version": { "type": "string", "pattern": "^[0-9]{4}\\.[0-9]{2}\\.[0-9]{2}(\\.[0-9]+)?$" },
    "issuedAt": { "type": "string", "format": "date-time" },
    "minAppVersion": { "type": "string", "pattern": "^[0-9]+\\.[0-9]+\\.[0-9]+$" },
    "rules": { "type": "array", "maxItems": 2000, "items": { "$ref": "#/$defs/rule" } }
  },
  "$defs": {
    "rule": {
      "type": "object",
      "additionalProperties": false,
      "required": ["id", "revision", "moduleId", "group", "scope", "root", "paths", "filters", "risk", "defaultSelected", "schedulable", "text"],
      "properties": {
        "id": { "type": "string", "pattern": "^[a-z0-9]+(\\.[a-z0-9-]+){1,4}$", "description": "안정 ID. 이력·사용자 선택 저장에 쓰므로 바꾸지 않는다" },
        "revision": { "type": "integer", "minimum": 1 },
        "moduleId": { "enum": ["F-02", "F-05"] },
        "group": { "enum": ["userTemp", "systemTemp", "errorReports", "thumbnailCache", "memoryDump", "appCache", "browserCache"] },
        "scope": { "enum": ["user", "machine"] },
        "root": { "enum": ["UserTemp", "LocalAppData", "RoamingAppData", "WerUser", "ExplorerCache", "WindowsTemp", "WerMachine", "MemoryDump"] },
        "profiles": { "$ref": "#/$defs/profiles" },
        "paths": {
          "type": "array", "minItems": 1, "maxItems": 10,
          "items": { "type": "string", "maxLength": 200, "pattern": "^$|^(?!.*\\.\\.)(?![A-Za-z]:)(?!\\\\)(?!.*%)[^:<>\"|?]+$" },
          "description": "root 기준 상대 경로. 빈 문자열은 root 자체. '{profile}' 자리표시자와 첫 세그먼트가 아닌 '*' 세그먼트만 허용"
        },
        "filters": { "$ref": "#/$defs/filters" },
        "app": { "$ref": "#/$defs/app" },
        "requiresClosed": {
          "type": "object", "additionalProperties": false,
          "properties": {
            "processNames": { "type": "array", "maxItems": 10, "items": { "type": "string", "pattern": "^[A-Za-z0-9 ._-]+\\.exe$" } },
            "lockFiles": { "type": "array", "maxItems": 5, "items": { "type": "string", "maxLength": 100 } }
          }
        },
        "os": {
          "type": "object", "additionalProperties": false,
          "properties": { "minBuild": { "type": "integer", "minimum": 19045 }, "maxBuild": { "type": "integer" } }
        },
        "risk": { "enum": ["low", "medium"] },
        "defaultSelected": { "type": "boolean" },
        "schedulable": { "type": "boolean" },
        "text": {
          "type": "object", "additionalProperties": false, "required": ["ko", "en"],
          "properties": { "ko": { "$ref": "#/$defs/localized" }, "en": { "$ref": "#/$defs/localized" } }
        }
      },
      "allOf": [
        { "if": { "properties": { "risk": { "const": "medium" } } }, "then": { "properties": { "defaultSelected": { "const": false }, "schedulable": { "const": false } } } },
        { "if": { "properties": { "scope": { "const": "user" } } }, "then": { "properties": { "root": { "enum": ["UserTemp", "LocalAppData", "RoamingAppData", "WerUser", "ExplorerCache"] } } } },
        { "if": { "properties": { "scope": { "const": "machine" } } }, "then": { "properties": { "root": { "enum": ["WindowsTemp", "WerMachine", "MemoryDump"] } } } },
        { "if": { "properties": { "moduleId": { "const": "F-05" } } }, "then": { "required": ["profiles"], "properties": { "group": { "const": "browserCache" } } } }
      ]
    },
    "profiles": {
      "type": "object", "additionalProperties": false, "required": ["kind", "base"],
      "properties": {
        "kind": { "enum": ["chromium", "firefox"] },
        "base": { "type": "string", "maxLength": 120, "description": "root 기준 프로필 상위 폴더. 예: Google\\Chrome\\User Data" }
      }
    },
    "filters": {
      "type": "object", "additionalProperties": false, "required": ["minAgeHours"],
      "properties": {
        "minAgeHours": { "type": "integer", "minimum": 0, "maximum": 8760 },
        "include": { "type": "array", "maxItems": 20, "items": { "type": "string", "maxLength": 64 } },
        "exclude": { "type": "array", "maxItems": 50, "items": { "type": "string", "maxLength": 64 } },
        "recursive": { "type": "boolean", "default": true },
        "maxDepth": { "type": "integer", "minimum": 1, "maximum": 16, "default": 8 },
        "deleteEmptyDirectories": { "type": "boolean", "default": false }
      }
    },
    "app": {
      "type": "object", "additionalProperties": false, "required": ["name"],
      "properties": {
        "name": { "type": "string", "maxLength": 80 },
        "detect": {
          "type": "object", "additionalProperties": false,
          "properties": {
            "anyPathExists": { "type": "array", "maxItems": 5, "items": { "type": "string", "maxLength": 200 } },
            "uninstallDisplayNamePrefix": { "type": "string", "maxLength": 80 }
          }
        }
      }
    },
    "localized": {
      "type": "object", "additionalProperties": false, "required": ["name", "description"],
      "properties": {
        "name": { "type": "string", "maxLength": 80 },
        "description": { "type": "string", "maxLength": 400 },
        "caution": { "type": "string", "maxLength": 200 }
      }
    }
  }
}
```

### 4.3 예시 (`data/definitions/cleanup-rules/2026.12.01.json` 일부)

마지막 규칙 `app.discord.cache`가 **새 앱 캐시를 정의 파일 업데이트만으로 추가한 예**다.

```json
{
  "schemaVersion": 1,
  "name": "cleanup-rules",
  "version": "2026.12.01",
  "issuedAt": "2026-12-01T00:00:00Z",
  "minAppVersion": "1.0.0",
  "rules": [
    {
      "id": "temp.user",
      "revision": 1,
      "moduleId": "F-02",
      "group": "userTemp",
      "scope": "user",
      "root": "UserTemp",
      "paths": [""],
      "filters": { "minAgeHours": 24, "recursive": true, "maxDepth": 16, "deleteEmptyDirectories": true },
      "risk": "low",
      "defaultSelected": true,
      "schedulable": true,
      "text": {
        "ko": { "name": "사용자 임시 파일", "description": "앱이 작업 중에 만들고 지우지 않은 파일입니다. 24시간 안에 바뀐 파일은 남깁니다." },
        "en": { "name": "User temporary files", "description": "Files apps created and left behind. Files changed in the last 24 hours are kept." }
      }
    },
    {
      "id": "temp.system",
      "revision": 1,
      "moduleId": "F-02",
      "group": "systemTemp",
      "scope": "machine",
      "root": "WindowsTemp",
      "paths": [""],
      "filters": { "minAgeHours": 168, "recursive": true, "maxDepth": 16, "deleteEmptyDirectories": true },
      "risk": "low",
      "defaultSelected": true,
      "schedulable": true,
      "text": {
        "ko": { "name": "시스템 임시 파일", "description": "Windows와 설치 프로그램이 남긴 임시 파일입니다. 7일 안에 바뀐 파일은 남깁니다." },
        "en": { "name": "System temporary files", "description": "Temporary files left by Windows and installers. Files changed in the last 7 days are kept." }
      }
    },
    {
      "id": "explorer.thumbcache",
      "revision": 1,
      "moduleId": "F-02",
      "group": "thumbnailCache",
      "scope": "user",
      "root": "ExplorerCache",
      "paths": [""],
      "filters": { "minAgeHours": 0, "include": ["thumbcache_*.db"], "exclude": ["iconcache_*.db"], "recursive": false },
      "risk": "low",
      "defaultSelected": false,
      "schedulable": false,
      "text": {
        "ko": { "name": "썸네일 캐시", "description": "사진·동영상 미리보기 그림을 모아 둔 파일입니다.", "caution": "지우면 탐색기가 미리보기를 다시 만드느라 잠시 느려집니다." },
        "en": { "name": "Thumbnail cache", "description": "Stored preview images for photos and videos.", "caution": "File Explorer may be slow for a while as it rebuilds previews." }
      }
    },
    {
      "id": "browser.chrome.cache",
      "revision": 2,
      "moduleId": "F-05",
      "group": "browserCache",
      "scope": "user",
      "root": "LocalAppData",
      "profiles": { "kind": "chromium", "base": "Google\\Chrome\\User Data" },
      "paths": ["{profile}\\Cache\\Cache_Data", "{profile}\\Code Cache", "{profile}\\GPUCache"],
      "filters": { "minAgeHours": 0, "recursive": true },
      "app": { "name": "Google Chrome", "detect": { "anyPathExists": ["Google\\Chrome\\User Data\\Local State"] } },
      "requiresClosed": { "processNames": ["chrome.exe"], "lockFiles": ["Google\\Chrome\\User Data\\lockfile"] },
      "risk": "low",
      "defaultSelected": true,
      "schedulable": true,
      "text": {
        "ko": { "name": "Chrome 캐시", "description": "웹 페이지를 빨리 열려고 저장해 둔 파일입니다. 로그인 정보·방문 기록은 지우지 않습니다." },
        "en": { "name": "Chrome cache", "description": "Files saved to load pages faster. Sign-ins and history are not removed." }
      }
    },
    {
      "id": "browser.firefox.cache",
      "revision": 1,
      "moduleId": "F-05",
      "group": "browserCache",
      "scope": "user",
      "root": "LocalAppData",
      "profiles": { "kind": "firefox", "base": "Mozilla\\Firefox\\Profiles" },
      "paths": ["{profile}\\cache2"],
      "filters": { "minAgeHours": 0, "recursive": true },
      "app": { "name": "Mozilla Firefox", "detect": { "anyPathExists": ["Mozilla\\Firefox\\Profiles"] } },
      "requiresClosed": { "processNames": ["firefox.exe"] },
      "risk": "low",
      "defaultSelected": true,
      "schedulable": true,
      "text": {
        "ko": { "name": "Firefox 캐시", "description": "웹 페이지를 빨리 열려고 저장해 둔 파일입니다. 로그인 정보·방문 기록은 지우지 않습니다." },
        "en": { "name": "Firefox cache", "description": "Files saved to load pages faster. Sign-ins and history are not removed." }
      }
    },
    {
      "id": "app.discord.cache",
      "revision": 1,
      "moduleId": "F-02",
      "group": "appCache",
      "scope": "user",
      "root": "RoamingAppData",
      "paths": ["discord\\Cache\\Cache_Data", "discord\\Code Cache", "discord\\GPUCache"],
      "filters": { "minAgeHours": 24, "recursive": true },
      "app": { "name": "Discord", "detect": { "anyPathExists": ["discord\\Local State"], "uninstallDisplayNamePrefix": "Discord" } },
      "requiresClosed": { "processNames": ["Discord.exe"] },
      "os": { "minBuild": 19045 },
      "risk": "low",
      "defaultSelected": true,
      "schedulable": true,
      "text": {
        "ko": { "name": "Discord 캐시", "description": "Discord가 이미지·화면을 빨리 보여 주려고 저장한 파일입니다. 대화 내용과 로그인은 그대로입니다." },
        "en": { "name": "Discord cache", "description": "Files Discord stores to show images faster. Messages and sign-in are kept." }
      }
    }
  ]
}
```

### 4.4 스키마로 표현하지 못하는 로더 검증(L2 의미 검사)

정의 파일 로더(`Nimbus.Definitions`)는 서명·해시·스키마 검증 다음에 아래를 검사하고, **하나라도 어기면 파일 전체를 거부**한다(일부 규칙만 버리지 않음 — 서명된 파일이 이상하다는 것은 배포 파이프라인 사고이므로 이전 버전으로 대체, P-6).

| # | 검사 | 이유 |
|---|---|---|
| V-1 | `paths`의 각 세그먼트: `..`·`.` 없음, 드라이브 문자·UNC·`%` 없음, `*`는 첫 세그먼트 금지·세그먼트 전체로만(`a*b` 금지), `{profile}`은 `profiles`가 있을 때 첫 세그먼트로만. `profiles`가 있으면 `paths`의 기준은 `root\profiles.base`이고 `{profile}`은 프로필 탐지(3.1.3-2)로 찾은 폴더 이름으로만 치환된다. `requiresClosed.lockFiles`는 `root` 기준 | 허용 루트 탈출 방지 |
| V-2 | 루트가 `LocalAppData`·`RoamingAppData`이면 경로의 **마지막 세그먼트**가 컴파일된 리프 허용 목록 안: `Cache`, `Cache_Data`, `Code Cache`, `GPUCache`, `cache2`, `DawnCache`, `DawnGraphiteCache`, `DawnWebGPUCache`, `GrShaderCache`, `ShaderCache`, `Temp`, `CrashDumps` | 데이터 폴더(문서·설정)를 캐시로 지정하는 것을 막음. 새 리프 이름이 필요하면 앱 업데이트로 추가 |
| V-3 | 경로의 **어떤 세그먼트**도 컴파일된 거부 목록에 없음: `Cookies`, `Network`, `Local Storage`, `Session Storage`, `IndexedDB`, `databases`, `Login Data`, `Web Data`, `History`, `Bookmarks`, `Extensions`, `Sync Data`, `Wallet`, `storage`(Firefox), `Documents`, `Desktop`, `OneDrive` | 개인 데이터 보호(3.1.6) |
| V-4 | 루트가 `LocalAppData`·`RoamingAppData`이면 상대 경로가 2세그먼트 이상(`Cache` 같은 루트 바로 아래 지정 금지) | 범위 축소 |
| V-5 | `filters.include`/`exclude`는 파일 이름 패턴만(`\` 없음), `*`·`?`만 와일드카드 | 경로 우회 방지 |
| V-6 | `scope: machine` 규칙의 `root`는 시스템 허용 루트만, `minAgeHours >= 24` | 작업자 권한 남용 방지 |
| V-7 | `id` 중복 금지, 같은 `id`의 `revision`은 이전 배포본보다 작아지지 않음 | 사용자 선택·이력 연결 유지 |
| V-8 | `app.detect.anyPathExists`도 V-1 규칙 적용(같은 루트 기준) | 탐지 조건으로 임의 경로 존재 여부를 조사하지 못하게 |

- 작업자(`Nimbus.Elevated`)는 UI가 보낸 규칙 ID를 받아 **`%ProgramData%` 기준본**(A-7.4-5)에서 규칙을 다시 읽고, 같은 V-1~V-8 검사를 다시 한다.

### 4.5 새 앱 캐시 추가 절차

1. 규칙 작성: `data/definitions/cleanup-rules/` 원본에 규칙을 추가한다(`id`는 `app.<앱>.<대상>` 형식).
2. 픽스처 작성: `tests/Nimbus.Modules.Tests/Fixtures/cleanup/<id>/`에 해당 앱 폴더 구조(캐시 폴더 + 지우면 안 되는 형제 폴더 예: `discord\Local Storage`)를 만든다.
3. CI 게이트: 스키마 검증 → V-1~V-8 검사 → 픽스처 테스트(캐시만 지워지고 형제 폴더 해시 동일) → ko/en 문구 존재 검사.
4. VM 확인: 실제 앱 설치 이미지에서 정리 후 앱 실행·로그인 유지 확인(체크리스트 기록).
5. 릴리스 파이프라인에서 `sign-definitions.ps1`로 서명 → 매니페스트 `definitions[]` 갱신(더 높은 `sequence`) → beta 채널 48시간 → stable(security-and-release.md 5.2·5.5절).
6. 리프 이름이 허용 목록에 없으면(예: 새 엔진의 `ScriptCache`) 정의 파일만으로는 추가할 수 없고, `Nimbus.Core` 허용 목록 변경이 포함된 앱 업데이트가 먼저 필요하다.

### 4.6 버전·호환 규칙

- `schemaVersion`이 바뀌면(필드 추가 포함, `additionalProperties: false`이므로) CDN에 이전 스키마 버전 파일을 함께 둔다. 매니페스트 `definitions[]`에 `schemaVersion`별 항목을 두고, 앱은 자기가 지원하는 최고 `schemaVersion`을 고른다.
- `minAppVersion`보다 낮은 앱은 해당 파일을 무시하고 이전 버전을 계속 쓴다.

---

## 5. 테스트 전략

### 5.1 단위 테스트 — 파일 시스템·레지스트리 추상화와 목

| 대상 | 페이크/목 | 검증 포인트 |
|---|---|---|
| 파일 시스템 | `FakeFileSystem`(메모리 트리): 재분석 지점(정션·심볼릭 링크 대상 지정), 하드 링크 수, 생성·수정 시각, 잠금(공유 위반 주입), 접근 거부, `GetFinalPathName` 변조(TOCTOU 시뮬레이션), 열거 중 파일 추가·삭제 | 경과일·잠김·링크 규칙, 허용 루트 이탈 거부, 스캔 후 변경된 파일 보호 |
| 레지스트리 | `FakeRegistry`: 하이브·32/64비트 뷰, 값 종류별 원시 바이트, 키 ACL 거부, 정책 키 | 값 없음/있음 왕복, 종류·바이트 보존, HKLM 쓰기 차단(F-10) |
| 서비스 | `FakeServiceManager`: 시작 유형·지연·트리거·의존 관계·상태 전이 지연·중지 실패 | F-03 원자 그룹 `finally`, F-09 의존 판정 |
| 작업 스케줄러 | `FakeTaskScheduler`: 폴더 트리, 숨김 작업, XML, 보호 작업 거부 | `\Microsoft\` 거부(경로 변형 포함), 사용·사용 안 함 왕복 |
| WinGet | `FakeWinGetClient`: 설치 목록, 업데이트 결과 코드, 진행 이벤트, COM 끊김 | 기본 선택 0, 순차 처리, 결과 매핑 |
| 시간·환경 | `FakeClock`, `FakeEnvironment`(빌드·에디션·관리되는 PC) | 경과일 경계, 빌드별 매핑, C8 잠금 |
| 쓰기 감시 | `RecordingWriterGuard`: Scan 단계에서 어떤 쓰기 호출이든 테스트 실패 | M-1(읽기 전용) |

공통 테스트 패턴:

1. **왕복 테스트(모든 Full/Partial 모듈)**: 픽스처 상태 → `CaptureAsync` → `ApplyAsync` → `VerifyAsync == Matched` → `RollbackAsync` → `ReadStateAsync`가 Capture 값과 바이트 단위로 같음. 속성 기반 테스트(FsCheck)로 레지스트리 값 종류·바이트를 무작위 생성.
2. **장애 주입**: 저널 flush 실패 → Apply 미호출(C5), Apply 중 예외 → 보상 롤백, Verify 불일치 → 자동 롤백, 롤백 실패 → `NeedsAttention`.
3. **멱등성**: Apply 2회 = 1회(M-3).
4. **정책**: 보호 목록 L1~L4 조합 표 기반 테스트(거부 우선).
5. **정의 파일**: 스키마 위반·V-1~V-8 위반 픽스처 파일 모음(각 위반당 1파일)이 모두 거부.

### 5.2 VM 스냅숏 기반 통합 테스트

| 항목 | 내용 |
|---|---|
| 기반 | Hyper-V(CI 자체 호스팅 러너, 중첩 가상화) + `tests/System.Tests` 하네스(PowerShell Direct로 VM 안 명령 실행) |
| 기준 체크포인트 | OS 이미지별 `clean`(업데이트 적용, 시스템 보호 켬) → 픽스처 적용 후 `fixture-<시나리오>` 체크포인트. 테스트마다 체크포인트로 되돌린 뒤 시작해 테스트 간 오염 없음 |
| 픽스처 | 스크립트로 생성: 오래된/최근/잠긴 임시 파일, 정션·심볼릭 링크·하드 링크, 테스트 서명된 더미 시작 프로그램·예약 작업·서비스, 브라우저 프로필, 정책 키, 재부팅 대기 키, 휴지통 항목(삭제 시각 조작) |
| 상태 스냅숏 비교 | 테스트 전후로 수집해 비교: ① 대상 루트 파일 목록·해시 ② `reg export` 대상 키(HKCU·HKLM `Run`·`StartupApproved`·`Policies`·매핑 표 키) ③ 서비스 시작 유형·상태 ④ 예약 작업 목록·XML 해시 ⑤ 볼륨 여유 공간. **스캔만 실행한 경우 ①~④가 완전히 같아야 한다**(F-01 인수 조건 1) |
| 시나리오 | 모듈별 3.x.y '테스트 방법'의 VM 통합 항목 + 종단 간: 원클릭 스캔 → 권장 적용 → 결과 → 세션 롤백 → 스냅숏이 적용 전과 같음(삭제형 제외) |
| 중단 내성 | 적용 중 작업자·UI 프로세스 종료, VM 강제 전원 차단(`Stop-VM -TurnOff`) → 재시작 → 미완료 세션 감지·서비스 원복 100%(NFR-R5) |
| UI 자동화 | FlaUI로 설정 앱·작업 관리자 상태 대조(F-06, F-10, F-26), 접근성 속성 검사 |
| 산출물 | 시나리오별 상태 비교 리포트(JSON), 실패 시 VM 체크포인트 보존(디버깅용, 24시간 후 삭제) |

### 5.3 Windows 10/11 테스트 매트릭스

**OS 이미지 행렬** (NFR-R7, feature-spec 4.5절)

| ID | OS | 빌드 | 아키텍처 | 에디션·구성 | 언어 | 실행 시점 |
|---|---|---|---|---|---|---|
| W10-H | Windows 10 22H2 | 19045.x | x64 | Home, 표준 사용자 + 관리자 계정, 앱 설치 관리자 구버전 | ko-KR | 릴리스마다(전체) |
| W10-P | Windows 10 22H2 | 19045.x | x64 | Pro, 앱 설치 관리자 **제거**, 서드파티 백신 | en-US | 릴리스마다(전체) |
| W11-23 | Windows 11 23H2 | 22631.x | x64 | Pro(제한 지원) | ko-KR | 릴리스마다(스모크) |
| W11-24 | Windows 11 24H2 | 26100.x | x64 | Pro, 시스템 보호 **꺼짐** | ko-KR | 릴리스마다(전체) |
| W11-25H | Windows 11 25H2 | 26200.x | x64 | Home, 표준 사용자 | ko-KR | 릴리스마다(전체) |
| W11-25E | Windows 11 25H2 | 26200.x | x64 | Enterprise, **도메인 가입** + Intune 등록 | en-US | 릴리스마다(관리되는 PC 시나리오) |
| W11-25A | Windows 11 25H2 | 26200.x | ARM64 | Pro(실기기 Copilot+ PC 또는 ARM64 VM) | ko-KR | 릴리스마다(전체) |
| HW-MS | Windows 11 25H2 | 26200.x | x64 | 실기기 노트북(Modern Standby, 제조사 전원 앱) | ko-KR | 릴리스마다(F-24·F-23 실기기) |

- 월간 누적 업데이트 후 2주 안에 W10-P·W11-24·W11-25H·W11-25A를 재검증한다(NFR-R7). 기능 업데이트(예: 26H2) 미리 보기 빌드가 나오면 F-10 매핑 표·F-06 승인 값 판정부터 먼저 검증한다.

**모듈 × OS 커버리지** (● 전체 시나리오, ◐ 스모크, — 해당 없음)

| 모듈 | W10-H | W10-P | W11-23 | W11-24 | W11-25H | W11-25E | W11-25A | HW-MS |
|---|---|---|---|---|---|---|---|---|
| 3.1 정크 정리(F-02~05) | ● | ● | ◐ | ● | ● | ● (F-03 잠금 확인) | ● | ◐ |
| 3.2 시작 프로그램·예약 작업 | ● | ● | ◐ | ● | ● | ● (정책 배포 항목) | ● | ◐ |
| 3.3 서비스 프리셋(v1.x) | ● | ● | ◐ | ● (복원 지점 꺼짐 → 변경 0) | ● | ● (메뉴 비활성) | ● | — |
| 3.4 프라이버시(F-10) | ● | ● | ◐ | ● | ● | ● (정책 고정) | ● | — |
| 3.5 앱 업데이트(F-12) | ● (구버전 안내) | ● (WinGet 없음) | ◐ | ● | ● | ◐ | ● | — |
| 3.6 대용량 파일(F-14) | ● | ● | ◐ | ● | ● | ◐ | ● | — |
| 3.7 상태 수집(F-16·17·22) | ● (F-17 표시) | ● (서드파티 백신) | ◐ | ● (F-17 숨김) | ● | ● (관리되는 PC) | ● | ◐ |
| 3.8 성능 설정(F-23~26) | ● | ● | ◐ | ● | ● | ◐ | ● | ● (Modern Standby) |

**권한·환경 축** (OS 행렬과 교차 시나리오로 실행)

| 축 | 값 | 검증 내용 |
|---|---|---|
| 계정 | 관리자(UAC 기본), 표준 사용자 + 다른 관리자 자격 증명 | 작업자가 다른 계정으로 실행될 때 HKCU를 바꾸지 않음(A-3.1), UAC 거부 시 사용자 범위만 진행 |
| 관리 상태 | 비관리, 도메인, Entra+Intune, 감지 실패 주입 | C8 잠금 |
| 시스템 보호 | 켜짐, 꺼짐, 24시간 내 복원 지점 있음 | A-6.1 분기 |
| 전원 | AC, 배터리 20% 미만 | 경고, F-19 조건 |
| 디스플레이 | 100%, 225% 배율, 고대비 | 접근성(NFR-A4·A5) |

### 5.4 인수 조건 ↔ 테스트 추적

| feature-spec 인수 조건 | 테스트 위치 |
|---|---|
| F-01 스캔 전후 상태 동일 | 5.2 상태 스냅숏 비교(스캔 전용 시나리오), 5.1 `RecordingWriterGuard` |
| F-02 최근·잠긴 파일, 정션 밖 파일 보존 | 3.1.9 단위 ①②③, VM 통합 |
| F-03 서비스 상태 동일, `/ResetBase`·`DataStore` 미실행 | 3.1.9 단위(F-03), 정적 검사, VM |
| F-06 실행 키 잔존, 롤백 바이트 동일 | 3.2.8 |
| F-07 `\Microsoft\` 거부, XML 저장 | 3.2.8 |
| F-10 설정 앱 토글 '끔', 롤백 값 삭제·복원 | 3.4.7 |
| F-12 기본 선택 없음, 강제 종료 없음, WinGet 없음 안내 | 3.5.7 |
| F-14 휴지통 복원 가능, 온라인 전용 제외 | 3.6.7 |
| F-16·F-17 3초, 서드파티 백신 양호, 타일 격리 | 3.7.8 |
| F-20 롤백 후 값 일치, 기록 실패 시 미적용 | 5.1 왕복·장애 주입 |
| F-23~F-26 롤백·글꼴 다듬기·`/O` | 3.8 공통 테스트 |
| NFR-R5 중단 내성 | 5.2 중단 내성 |
| NFR-R7 회귀 행렬 | 5.3 |

---

## 6. 인수 조건 대응표

| 인수 조건 | 위치 |
|---|---|
| docs/design/modules.md 파일이 존재한다 | 이 문서 |
| 공통 모듈 인터페이스와 데이터 모델이 코드 블록으로 정의되어 있다 | 1.1~1.3절(인터페이스·컨텍스트), 2.1~2.5절(ScanResult, ScanItem, ChangeSet, ChangeRecord, RollbackToken 등) |
| feature-spec.md의 MVP 모듈마다 스캔, 적용, 롤백, 보호 규칙, 테스트 방법이 모두 기술되어 있다 | 3.1(F-02~05), 3.2(F-06·07), 3.4(F-10), 3.5(F-12), 3.6(F-14), 3.7(F-16·17·22), 3.8(F-23~26) + 3.3(F-09, v1.x). 모듈이 아닌 MVP 기능은 0.2절 |
| 정리 규칙 정의 파일의 스키마와 예시가 1개 이상 있다 | 4.2절(JSON Schema), 4.3절(예시 6개 규칙, 새 앱 추가 예 포함), 4.4절(로더 검증) |
| Windows 10/11 테스트 매트릭스가 포함된 테스트 전략 섹션이 있다 | 5장(5.3절 매트릭스) |
