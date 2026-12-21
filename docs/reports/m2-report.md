> **기준 시점: 2026-12-21 (작업 RO-98). 빌드·테스트·성능 수치는 모두 이 날 개발 PC에서 실제로 실행한 결과다. 사람이 직접 확인해야 하는 항목(Win10 VM·작업 스케줄러 실등록·실제 defrag·S3/Modern Standby·내레이터·안전 스위치 훈련·Defender·OneDrive/휴지통)은 실행하지 않았고 [m2-manual-verification.md](../testing/m2-manual-verification.md)로 넘겼다. 실행하지 않은 항목은 '미실행'과 이유를 적었다.**

# M2 완료 보고서: 범위, 인수 조건 추적표, 빌드·테스트 기록, 성능 측정, 남은 위험, 완료 기준 판정

- 작업: RO-98 (상위: RO-79 M2 안전 장치와 완료 점검)
- 근거: [m2-plan.md](../planning/m2-plan.md)(범위·완료 기준 3장·사람 확인 6장), [roadmap.md 1.3절](../planning/roadmap.md), [feature-spec.md](../planning/feature-spec.md) 2장·4.1절(NFR-P), [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md)(개인용·서명 없음·서버 없음), [m1-report.md](./m1-report.md)
- 짝 문서: [m2-manual-verification.md](../testing/m2-manual-verification.md)(사람 확인 체크리스트), [safety-switch-drill.md](../testing/safety-switch-drill.md)(안전 스위치 훈련), `scripts/measure-m2.ps1`(성능 측정)

## 목차

1. [범위](#1-범위)
2. [기능별 인수 조건 추적표](#2-기능별-인수-조건-추적표)
3. [빌드·테스트 실행 기록](#3-빌드테스트-실행-기록)
4. [성능 측정](#4-성능-측정)
5. [남은 위험](#5-남은-위험)
6. [m2-plan.md 3절 완료 기준 판정](#6-m2-plan-md-3절-완료-기준-판정)

---

## 1. 범위

범위는 [m2-plan.md](../planning/m2-plan.md) 1장 기준이다.

| 구분 | 내용 | 작업 |
|---|---|---|
| M2 기능 8개 | F-14 대용량 파일 탐색, F-17 Windows 10 점검, F-19 예약 자동 실행, F-23 디스크 최적화, F-24 전원 모드, F-25 시각 효과, F-26 게임 모드, F-27 '하지 않는 이유' | RO-88·89·90~91·87·86·85·96 |
| 화면 4개 | S-12 예약 설정, S-14 성능 설정, S-15 대용량 파일, S-16(= S-13 도움말 섹션) | RO-94·92·93·96 |
| M1 잔여 3건(m2-plan 1.2절) | R-1 앱 구성 연결, R-2 WinGet COM 읽기 전용 조회, R-3 앱 시작 연기 검사 | RO-81·82(R-1), RO-84(R-2), RO-83(R-3) |
| 안전 장치(원격 구성 대체) | 로컬 안전 스위치(`%ProgramData%\Nimbus\safety.json`)와 크래시 루프 안전 모드 | RO-97 |

ADR-001로 제외하거나 대체한 항목은 m2-plan.md 2장 그대로다: 베타 CDN·백신사 사전 신고·개인정보처리방침·crash-free 텔레메트리는 제외, 킬 스위치·규칙 철회는 로컬 안전 스위치로 대체. F-29는 골격(항상 Pro)이므로 F-19의 라이선스 분기는 `ILicenseProvider` 상태 분기와 페이크 공급자 테스트만 만들었고 업셀·가격 문구는 없다.

---

## 2. 기능별 인수 조건 추적표

### 2.1 상태 표기와 테스트 수

| 표기 | 뜻 |
|---|---|
| **완료(자동)** | 모듈·화면이 있고 실제 앱 구성(`AppComposition`)에 연결돼 있으며, 인수 조건을 자동 테스트로 검증하고 3장 실행에서 모두 통과했다. 실기 확인은 사람 확인으로 넘겼다 |
| **연결됨·결함 있음** | 앱에 연결돼 있고 자동 테스트는 통과하지만, 이 작업의 앱 실행(4.4절)에서 실제 동작 결함을 관찰했다 |
| **골격** | 결정에 따라 의도적으로 축소한 구현(F-29) |

**테스트 수**는 3장 실행의 trx에서 센 '해당 클래스에서 실행된 테스트 수'다(`[Theory]`는 데이터 행마다 센다. m1-report의 `[Fact]` 개수와 다르다). `ModuleRoundTripTests<T>` 상속 클래스는 클래스마다 3개(Capture→Apply→Verify→Rollback 왕복 3건)다. 한 클래스가 여러 기능을 같이 검증하면 '(공유)'로 적고, 같은 클래스를 두 행에서 세더라도 합계에는 한 번만 센다.

### 2.2 M2 기능 8개 + 화면

| 기능 | 이름 | 상태 | 근거 테스트 (프로젝트 / 클래스, 테스트 수) | 자동 테스트가 보지 않는 것 → 사람 확인 |
|---|---|---|---|---|
| F-14 | 대용량 파일 탐색(S-15) | 완료(자동) | Modules.Tests / `LargeFilesModuleTests`(14: 상위 N, 재분석 지점 미추적, 온라인 전용 제외, 시스템 폴더 묶음, 500ms 부분 결과, 휴지통 이동·되돌리기, 영구 삭제 확인 중단); Platform.Windows.Tests / `LargeFileAdapterTests`(4); Ui.Tests / `LargeFilesViewModelTests`(22), `TreemapLayoutTests`(10); Architecture.Tests / `LargeFilesNoPermanentDeleteTests`(1, 영구 삭제 API 금지), `LargeFilesScreenTests`(5, 표 보기·접근성) — 합계 56 | 실제 NTFS 시간(NFR-P2), OneDrive 온라인 전용, 휴지통 복원, USB·네트워크 드라이브 → M2-C4·C8. 계획의 '30만 개 합성 파일 첫 결과 5초' 단언 테스트는 없다(6절 ⑦) |
| F-17 | Windows 10 지원 종료·Win11 요건 점검 | 완료(자동) | Modules.Tests / `Win10ReadinessModuleTests`(28: Win11 비활성, 6개 요건 판정, 관리되는 PC, WSC 실패), `Win10ReadinessRoundTripTests`(3); Elevated.Tests / `RestoreRiskySettingTests`(9, 켜는 방향만); Ui.Tests / `HomeInsightTests`(10, 카드 표시·확인 후에만 복원, 디스크 타일 공유) — 합계 50 | 개발 PC가 Windows 11이라 실제 Windows 10 판정은 페이크로만 확인 → M2-C1(m1 C-1) |
| F-19 | 예약 자동 실행(S-12) | 완료(자동) | Scheduled.Tests / `ScheduledCleanerTests`(23: 위험도 '하'만, 조건, 30분 제한, 해시 실패 시 미실행, 안전 스위치), `ScheduledCleanupServiceTests`(23: 등록·외부 변경 감지·라이선스 비활성화·1회 안내); Elevated.Tests / `RegisterScheduledCleanupTests`(8); Ui.Tests / `ScheduleViewModelTests`(11) — 합계 65 | 실제 작업 스케줄러·UAC·토스트·배터리 조건, 상주 프로세스 0개 → M2-C2·C4. 계획의 `ScheduledNoResidentProcessTests`(등록 정의에 상주 트리거 없음)는 별도 클래스가 없다(6절 ④) |
| F-23 | 디스크 최적화 점검(S-14) | 완료(자동) | Modules.Tests / `DiskOptimizationModuleTests`(12: SSD 표기, `/O /U`만, ReFS 대상 아님, `ScheduledDefrag` 켜기→롤백), `DiskOptimizationPolicyTests`(1); Elevated.Tests / `DiskOptimizationCommandTests`(9); Architecture.Tests / `ForbiddenCommandTests`(8, `/D`·`/ResetBase` 금지, 공유) — 합계 30 | 실제 `defrag /O` 실행·종료 코드, `ScheduledDefrag` 실제 켜기 → M2-C2 |
| F-24 | 전원 모드·구성표(S-14) | 완료(자동) | Modules.Tests / `PowerModeModuleTests`(9: Modern Standby 구성표 미생성, 오버레이 실패 시 설정 앱 안내), `PowerModeSchemeRoundTripTests`(3), `PowerModeOverlayRoundTripTests`(3) — 합계 15 | 비공개 오버레이 API 실제 성공 여부, S3·Modern Standby 실기 → M2-C3 |
| F-25 | 시각 효과 프리셋(S-14) | 완료(자동) | Modules.Tests / `VisualEffectsModuleTests`(9), `VisualEffectsRoundTripTests`(3), `VisualEffectsPerformancePresetRoundTripTests`(3); Architecture.Tests / `FontSmoothingBanTests`(9, 글꼴 다듬기 상수·`UserPreferencesMask` 금지) — 합계 24 | 로그오프 없이 즉시 반영, 복원 후 값 일치(실제 SPI) → M2-C3 |
| F-26 | 게임 모드 상태·토글(S-14) | 완료(자동) | Modules.Tests / `GameModeModuleTests`(5), `GameModeRoundTripTests`(3); Architecture.Tests / `UiStaticCheckTests`(35, 금지 표현·수치 약속 검사, 공유) — 합계 8 | 설정 앱과의 일치 → M2-C3 |
| S-14 | 성능 설정 화면(F-23~F-26 공통) | 완료(자동) | Ui.Tests / `PerformanceViewModelTests`(11) | 내레이터·배율 → M2-C7 |
| F-27 | '하지 않는 이유'(S-16 = 설정 > 도움말) | 완료(자동) | Ui.Tests / `SettingsViewModelTests`(11, 그중 도움말 3개: 4행 ko/en 짝, 대체 기능 링크 이동, 근거 URL 열기 — 공유), `HomeViewModelTests`(10, 그중 `Home_memory_why_not_link_*` 1개 — 공유); Architecture.Tests / `UiStaticCheckTests`(35, ko/en 키 일치 — 공유) | 낭독 품질 → M2-C7 |
| S-12 | 예약 설정 화면 | 완료(자동) | Ui.Tests / `ScheduleViewModelTests`(11, F-19와 같은 클래스) | 내레이터·배율 → M2-C7 |
| S-15 | 대용량 파일 화면 | 완료(자동) | F-14의 `LargeFilesViewModelTests`·`LargeFilesScreenTests`와 같음 | 표 보기만으로 전 과정 → M2-C7 |
| 안전 장치 | 로컬 안전 스위치·크래시 루프 안전 모드(RO-97) | 완료(자동) | Definitions.Tests / `SafetySwitchStoreTests`(9: 끄기만, sequence, 손상 시 이전 상태, ACL); Ui.Tests / `SafeModeTests`(6), `ModuleOrchestratorTests`(9, 스캔·적용 제외 — 공유); Modules.Tests / `CleanupModuleTests`(23, `Revoked_rule_*` — 공유); Elevated.Tests / `CommandDispatcherTests`(6, `ApplyBatch_with_switched_off_*` — 공유); Scheduled.Tests / `ScheduledCleanerTests`(공유) | 관리자 ACL 실기·훈련 → M2-C5 |

M2 기능 8개 중 8개가 '완료(자동)'다. 실기 확인(M2-C1~C9)은 모두 미실행이므로 M2를 '완료'로 판정하지 않는다(6절).

### 2.3 M1 '모듈 완료·앱 미연결' 11개의 상태 갱신

m1-report 2.2절에서 '앱 미연결'이던 11개 기능은 RO-81(모듈 레지스트리·오케스트레이터), RO-82(시작 프로그램·예약 작업 서비스·설명 DB), RO-84(WinGet COM)로 앱에 연결됐다. 근거는 `Nimbus.Ui.Tests`의 `AppCompositionTests`(9: 모듈 어트리뷰트 일치, 클리너·프라이버시·시작 프로그램 모듈 등록, 실제 모듈로 스캔→미리보기→적용→이력 저장, 정의 파일 서명 실패 시 내장 기본값, `App_and_composition_do_not_use_the_empty_stand_ins`)와 `MainWindowSmokeTests`(4, STA에서 MainWindow·모든 `PageId` 생성)다. 같은 일을 4.4절의 실제 앱 실행으로도 한 번 확인했다.

| 기능 | 이름 | m1 상태 → 지금 | 근거 테스트 (클래스, 테스트 수) | 비고 |
|---|---|---|---|---|
| F-01 | 원클릭 스캔/정리 | 앱 미연결 → **연결됨·결함 있음** | `ScanFlowViewModelTests`(12), `ModuleOrchestratorTests`(9), `AppCompositionTests`(9) | 실제 앱 스캔에서 F-02·F-03·F-04가 오류로 표시됨(4.4절·위험 1) |
| F-02 | 임시/캐시 파일 정리 | 앱 미연결 → **연결됨·결함 있음** | `CleanupModuleTests`(23), `SystemCleanupModuleTests`(28), `CleanupViewModelTests`(5) | 실제 앱 스캔에서 `cleanup.temp`가 `E_PRECONDITION`(확인하지 못함) |
| F-03 | Windows 업데이트 캐시 정리 | 앱 미연결 → **연결됨·결함 있음** | `SystemCleanupModuleTests`(28), `ForbiddenCommandTests`(8, `/ResetBase` 금지) | 실제 앱 스캔에서 `cleanup.update`가 `E_PRECONDITION` |
| F-04 | 휴지통 정리 | 앱 미연결 → **연결됨·결함 있음** | `CleanupModuleTests`(23, `Recycle_bin_*`) | 실제 앱 스캔에서 `cleanup.recyclebin`이 `E_PRECONDITION` |
| F-05 | 브라우저 캐시 정리 | 앱 미연결 → 완료(자동) | `CleanupModuleTests`(23, `Browser_*`·`Running_browser_*`) | 실제 앱 스캔에서 `cleanup.browser` 오류 없음 |
| F-06 | 시작 프로그램 관리 | 앱 미연결 → 완료(자동) | `StartupAppsModuleTests`(11), `StartupCollectionTests`(12), `StartupAppsUserRoundTripTests`(3), `StartupAppsMachineRoundTripTests`(3), `StartupFolderUserRoundTripTests`(3), `StartupFolderCommonRoundTripTests`(3), `StartupAppsRealRegistryTests`(3), `StartupSessionHistoryTests`(3); Elevated.Tests / `StartupMachineRoundTripTests`(6); Ui.Tests / `StartupAppsViewModelTests`(11) | 실제 앱 스캔에서 이 PC의 시작 프로그램 항목이 나열됨 |
| F-07 | 예약 작업 관리 | 앱 미연결 → 완료(자동) | `ScheduledTasksModuleTests`(11); Platform.Windows.Tests / `WindowsTaskSchedulerTests`(4); Ui.Tests / `ScheduledTasksViewModelTests`(9) | `AppCompositionTests`가 실제 서비스로 사용자 작업 나열 확인 |
| F-08 | 국내 금융·보안 에이전트 설명 DB | 앱 미연결 → 완료(자동) | Definitions.Tests / `DescriptionsTests`(10); Ui.Tests / `AppCompositionTests`(상위 30개 설명 표시) | |
| F-10 | 프라이버시 '권장' 등급 | 앱 미연결 → 완료(자동) | `PrivacyModuleTests`(7), `RegistryMapDefinitionTests`(16), `PrivacyModuleRoundTripTests`(3), `PrivacyViewModelTests`(6) | 실제 앱 스캔에서 `privacy.recommended` 오류 없음 |
| F-12 | 앱 업데이트(안내 방식) | 앱 미연결(COM 미구현) → 완료(자동) | `AppUpdateGuideTests`(5), `WinGetCatalogTests`(6, COM 경계 페이크), `UpdatesViewModelTests`(6); Architecture.Tests / `AppUpdateReadOnlyTests`(1) | COM 실기는 M2-C9 |
| F-18 | 효과 리포트(전후 비교) | 앱 미연결 → **연결됨·실기 미확인** | `HealthModuleTests`(5), `ScanFlowViewModelTests`(12, 결과 화면), `AppCompositionTests`(스캔→적용→이력) | 전후 값은 정리 실기 후에만 의미가 있어 M1 B-1 대기. F-02~F-04 결함의 영향을 받는다 |

**M1에서 이미 '완료'였던 F-16·F-20·F-21·F-22·F-28·F-29의 상태는 바뀌지 않았다.** 관련 테스트는 모두 통과했다(예: `HomeViewModelTests`(10), `TransactionTests`(23), `HistoryStoreTests`(13), `InterruptedSessionTests`(7), `HistoryTests`(16), `RestorePointPolicyTests`(13), `RestorePointAndRecoveryCommandTests`(8), `EnvironmentDetectorTests`(16), `ShellOnboardingTests`(12), `LocalLicenseProviderTests`(3), `LicensingNoNetworkTests`(1)).

### 2.4 M1 잔여 3건(R-1~R-3)

| 항목 | 상태 | 근거 |
|---|---|---|
| R-1 앱 구성 연결 | 완료(자동), 실앱 결함 1건 | `AppCompositionTests`(9), `ModuleOrchestratorTests`(9). `App_and_composition_do_not_use_the_empty_stand_ins`가 빈 구현 없음을 확인한다 |
| R-2 WinGet COM 읽기 전용 조회 | 완료(자동), 실기 미확인 | `WinGetCatalogTests`(6), `AppUpdateReadOnlyTests`(1) |
| R-3 앱 시작 연기 검사 | 완료 | `build/build.ps1` smoke 단계(3장: 주 창 3919ms), `MainWindowSmokeTests`(4, STA에서 `MainWindow` 생성·바인딩 오류 없음), `UiStaticCheckTests`의 `Run_text_bindings_are_one_way` |

### 2.5 공통 품질 검사

`UiStaticCheckTests`(35: 자동화 이름·ko/en 키 일치·하드코딩 문자열·금지 표현·`Run` 바인딩 모드와 위반 샘플), `LargeFilesScreenTests`(5), `BannedSymbolsTests`(4), `ReferenceRuleTests`(6), `ForbiddenCommandTests`(8), `AppUpdateReadOnlyTests`(1), `LicensingNoNetworkTests`(1), `FontSmoothingBanTests`(9), `LargeFilesNoPermanentDeleteTests`(1), Ipc.Tests 4개 클래스(파이프 인증·프로토콜 위반, 합계 27).

---

## 3. 빌드·테스트 실행 기록

| 항목 | 값 |
|---|---|
| 일시 | 2026-12-21 08:52:29 ~ 08:59:09 (로컬, 약 6분 40초). 작업 브랜치 `agile/RO-98-m2`, 커밋 `606e76f` 기준(작업 파일 제외) |
| 환경 | 개발 PC, Windows 11 Pro 10.0.26300, .NET SDK 10.0.405, PowerShell 7.4.6 |
| 명령 | `pwsh -NoProfile -File build/build.ps1` (Release, 경고=오류, `-Smoke` 기본 켬, `-Clean` 아님) |
| **종료 코드** | **0** |

| 단계 | 결과 | 시간 |
|---|---|---|
| restore | 성공 | 9.4s |
| build | 성공, **경고 0개·오류 0개** | 153.6s |
| test | 성공, **합계 1136 / 성공 1136 / 실패 0 / 건너뜀 0**, trx 13개(`artifacts\test-results`) | 28.9s |
| publish | 성공(Nimbus.Ui, Nimbus.Elevated, Nimbus.Scheduled, win-x64, Scheduled는 Native AOT) | 189.0s |
| pe-flags | 성공(Elevated·Scheduled `DependentLoadFlags=0x800`) | 0.4s |
| manifest | 성공(trust-manifest.json 3개) | 14.0s |
| smoke | 성공, 주 창 3919ms 만에 표시(`artifacts\publish\Nimbus.Ui\release_win-x64\Nimbus.Ui.exe`) | 3.9s |

테스트 프로젝트별 결과(trx 집계):

| 프로젝트 | 테스트 | 실패 |
|---|---|---|
| Nimbus.Core.Tests | 214 | 0 |
| Nimbus.Ui.Tests | 214 | 0 |
| Nimbus.Modules.Tests | 235 | 0 |
| Nimbus.Definitions.Tests | 78 | 0 |
| Nimbus.Platform.Windows.Tests | 77 | 0 |
| Nimbus.Architecture.Tests | 70 | 0 |
| Nimbus.Engine.Tests | 59 | 0 |
| Nimbus.Elevated.Tests | 49 | 0 |
| Nimbus.Scheduled.Tests | 46 | 0 |
| Nimbus.Testing.Fakes.Tests | 32 | 0 |
| Nimbus.Ipc.Tests | 27 | 0 |
| Nimbus.Storage.Tests | 20 | 0 |
| Nimbus.Engine.Generators.Tests | 15 | 0 |
| **합계** | **1136** | **0** |

M1(788개) 대비 348개 늘었다. 프로젝트 13개 모두 실패 0·건너뜀 0이다.

실행하지 않은 것:

| 항목 | 상태 | 이유 |
|---|---|---|
| `build.ps1 -Installer`(Inno Setup) | 미실행 | 이 PC에 ISCC가 없다. M1 A-3으로 넘김 |
| `build.ps1 -Arm64` | 미실행 | M2 완료 범위 밖. 테스트를 돌릴 수 없는 교차 빌드 |
| VM 통합 테스트(Win10 22H2·Win11 25H2) | 미실행 | VM 없음. M2-C1·M1 A-4로 넘김 |

---

## 4. 성능 측정

- 스크립트: [scripts/measure-m2.ps1](../../scripts/measure-m2.ps1)(읽기 전용. 예약 정리기 측정만 임시 샌드박스 폴더에서 돌리고, `-CompleteOnboarding`을 줄 때만 앱 자신의 설정 파일에 '온보딩 완료'가 저장된다)
- 측정 OS: `Microsoft Windows NT 10.0.26300.0`(Windows 11 Pro), 측정 PC: 개발 PC(`i5-1135G7 2.40GHz`, RAM 31.7GB)
- **기준 PC A가 아니다.** feature-spec.md 4.1절의 기준값과 비교한 판정은 참고용이다.
- 측정 시각과 명령:

| 측정 | 시각 | 명령 |
|---|---|---|
| NFR-P2·P6, P3·P5 1차 | 2026-12-21 08:59:37 시작 | `pwsh scripts/measure-m2.ps1 -PublishScheduled -OutFile ...`(P1은 온보딩 때문에 미측정으로 끝남) |
| NFR-P3·P5·P1 재측정 | 2026-12-21 09:14:26 시작 | `pwsh scripts/measure-m2.ps1 -SkipLargeFile -SkipScheduled -CompleteOnboarding` |

### 4.1 대용량 파일 탐색 (NFR-P2) — 참고 값

| 항목 | 값 |
|---|---|
| 대상 | `C:\Users\INSoft`(사용자 프로필 전체, 재분석 지점 제외·접근 불가 무시) |
| 파일 수·크기 | **1,208,996개**, 135.59GB (NFR-P2 데이터 세트 30만 개의 약 4배) |
| 첫 결과(파일 100개째 열거) | **38ms** (기준 5초 이내) |
| 전체 열거 시간 | **103,523ms** (기준 30만 개에서 60초 이하) |
| 측정 프로세스 개인 메모리 증가 | 28.6MB (기준 300MB 이하, 열거만 한 값) |

판정: **판정 보류**. 데이터 세트가 기준(30만 개)과 달라 60초 기준으로 판정할 수 없다. 파일당 약 86µs로 선형 환산하면 30만 개는 약 26초지만 이는 단순 환산 추정이며 디스크 캐시 상태에 따라 달라진다. 이 값은 **열거만 잰 근사치**이고 앱 F-14의 상위 N 선별·점진 전송·표 렌더 시간은 포함하지 않는다. 앱 안에서 잰 값은 없다(M2-C4).

### 4.2 예약 정리기 최대 작업 집합 (NFR-P6)

| 항목 | 값 |
|---|---|
| 방식 | `build/measure-scheduled.ps1` 호출(Debug Native AOT, 샌드박스 TEMP에 16KB 오래된 파일 3000개, `--ignore-conditions`), 5회 |
| 실행 파일 | 21.76MB (`artifacts\publish\Nimbus.Scheduled\debug_win-x64`) |
| 최대 작업 집합 | 최소 32.00 / **중앙값 32.00** / 최대 32.01MB |
| 회차별 결과 | 모두 `outcome=Completed`, 49,152,000바이트 확보 |
| 판정 | 기준 50MB 이하 → **충족**(개발 PC, 기준의 약 64%) |

주의: Release 빌드는 설치 경로 밖에서 무결성 검사에 걸려 아무것도 지우지 않으므로 Debug 빌드로 쟀다(poc-4-scheduled.md 같은 이유). 파일이 수만 개인 실제 TEMP에서의 값은 미측정이다(5절 위험 5). 로그온 후 상주 프로세스 0개는 이 스크립트로 확인할 수 없어 M2-C4로 넘겼다.

### 4.3 앱 시작 시간·메모리 (NFR-P3, NFR-P5)

'프로세스 시작 → 주 창 핸들 생김'까지 시간(홈 첫 렌더의 근사치)과 5초 뒤 메모리다. 첫 회는 빌드 직후라 `cold?`이며 재부팅 직후의 진짜 콜드가 아니다.

재측정(09:14, 홈 화면):

| 회차 | 구분 | 창 표시(ms) | 작업 집합(MB) | 개인 작업 집합(MB) |
|---|---|---|---|---|
| 1 | cold? | 2819 | 187.4 | 83.6 |
| 2 | warm | 2597 | 206.2 | 105.7 |
| 3 | warm | 2213 | 205.6 | 105.3 |
| 4 | warm | 2707 | 187.9 | 89.6 |
| 5 | warm | 2170 | 187.3 | 89.1 |

1차 측정(09:04, 대용량 열거 직후): 창 표시 3033(cold?)·3267·3128·2976·4366ms, 개인 작업 집합 83.5~87.9MB.

| 기준 | 값 | 참고 판정 |
|---|---|---|
| NFR-P3 웜 시작 1500ms 이하 | 웜 중앙값 **2213ms**(재측정), 3128ms(1차) | **미충족**(개발 PC). M1 측정 1059ms보다 2배 이상 느려졌다 |
| NFR-P3 콜드 시작 3000ms 이하 | 2819ms(진짜 콜드 아님) | **미측정**: 재부팅 직후 측정 필요 → M2-C4 |
| NFR-P5 UI 메모리 150MB 이하 | 개인 작업 집합 최대 105.7MB(작업 집합은 180~206MB) | 충족(개발 PC, 홈 화면). 대용량 탐색·스캔 결과 화면의 메모리는 미측정 |

웜 시작이 느려진 원인은 확인하지 않았다. M1(RO-75) 이후 앱 구성 연결(모듈·서비스·COM 카탈로그)과 화면이 늘었고, 백그라운드 부하(백신 실시간 검사 등)도 후보지만 둘 다 확인하지 않았고 프로파일링은 하지 않았다. 빌드 smoke(3919ms)도 같은 경향이다. 5절 위험 2로 추적한다.

### 4.4 원클릭 스캔 시간 (NFR-P1)

방식: 앱을 띄워 UI 자동화로 홈의 [지금 스캔]을 눌러 결과 머리글('정리 가능 …')이 보일 때까지 잰다(읽기 전용, 적용 안 함). 온보딩이 떠 있어 `-CompleteOnboarding`으로 [건너뛰기] 후 측정했고 텔레메트리 동의는 켜지 않았다. 측정 뒤 이 PC에 생긴 `settings.json`은 지웠다.

| 항목 | 값 |
|---|---|
| 측정 성공 회차 | 3회(5회 중 2회는 창 UI 자동화 트리가 비어 버튼을 찾지 못해 제외) |
| 스캔 시간 | 744, 751, 748ms — **중앙값 748ms** |
| 기준 | 중앙값 30초 이하(기준 PC A) |

**이 값은 NFR-P1 충족 근거로 쓰지 않는다.** 같은 스캔 결과 화면을 UI 자동화로 읽어 보니 정리 모듈 5개 중 `cleanup.temp`(F-02)·`cleanup.update`(F-03)·`cleanup.recyclebin`(F-04) 3개가 '확인하지 못함 (E_PRECONDITION)'으로 표시되고 '정리 가능 0 MB'였다. `ModuleOrchestrator.ScanOneAsync`는 모듈 예외를 모두 `E_PRECONDITION`으로 바꿔 담기 때문에 실제 예외 원인은 로그에 남지 않는다. 즉 748ms는 정크 3종이 실패한 상태의 시간이라 정상 스캔 시간이 아니다. 원인 조사와 수정은 후속 작업이다(5절 위험 1). 기준 PC A에서의 값도 없다.

---

## 5. 남은 위험

### 위험 1. 실제 앱 스캔에서 F-02·F-03·F-04가 모두 오류 (신규, 가장 큼)

4.4절 참조. 자동 테스트 1136개는 통과하지만(페이크 파일 시스템·서비스 위) 실제 앱에서는 임시 파일·업데이트 캐시·휴지통 스캔이 예외로 끝나 '정리 가능 0 MB'가 나온다. `ModuleOrchestrator`가 예외 상세를 버리고 `E_PRECONDITION`만 남겨 원인을 화면·이력에서 알 수 없다. 영향: 원클릭 정리(F-01·F-18)의 핵심 가치와 완료 기준 ⑧(인수 조건) 중 F-01·F-02~F-04. 대응: 후속 작업으로 스캔 예외를 로그(`%LocalAppData%\Nimbus\logs`)에 남기게 하고 실제 원인을 고친 뒤, 실제 환경 스캔을 테스트로 고정한다. 후속 작업 RO-99로 만들었다.

### 위험 2. 앱 웜 시작이 M1보다 느림(NFR-P3 미충족)

4.3절. 웜 중앙값 2213ms는 기준 1500ms를 넘는다(M1 1059ms). 원인 미확인. 대응: 시작 경로의 구성 시간을 구간별로 잰다(서비스 생성·정의 로드·COM 카탈로그·첫 렌더). 백신 실시간 검사 제외 여부로도 비교한다. 후속 작업 RO-100으로 만들었다.

### 위험 3. 사람 확인 항목 전부 미실행

M2-C1~C9와 M1 A-1~A-5·B-1~B-4 모두 미실행이다. 특히 Win10 실기(F-17), 실제 작업 스케줄러 등록·토스트·조건(F-19), 실제 `defrag`(F-23), S3·Modern Standby 실기(F-24), 안전 스위치 훈련. 절차와 기록 칸은 [m2-manual-verification.md](../testing/m2-manual-verification.md)에 있다.

### 위험 4. 성능 측정이 기준 PC A에서 이뤄지지 않음

4장 값은 개발 PC 값이다. NFR-P2는 데이터 세트가 달라(121만 개) 판정하지 못했고, NFR-P1은 위험 1로 판정할 수 없으며, NFR-P3 콜드는 재부팅 직후 값이 없다. 기준 PC A(또는 30만 개 프로필을 가진 PC)에서 `measure-m2.ps1`를 다시 돌려 이 장을 갱신한다.

### 위험 5. 예약 정리기 메모리 측정이 샌드박스 3000개 기준

32MB는 파일 3000개 샌드박스·Debug AOT 값이다. 실제 TEMP에 수만 개가 있으면 열거 결과를 메모리에 모으므로 50MB에 가까워질 수 있다(poc-4-scheduled.md 주의). M2-C4에서 실제 환경 값을 확인한다.

### 위험 6. 계획에 있던 자동 테스트 일부가 없음

m2-plan.md 3·4.9절이 '(예정)'으로 적은 것 중 다음은 같은 이름·같은 범위로는 없다: 30만 개 합성 파일 시스템의 첫 결과 5초 단언(`LargeFileScanTests`; 현재는 500ms 부분 결과 테스트만 있다), 예약 작업 등록 정의에 상주 트리거·서비스가 없음(`ScheduledNoResidentProcessTests`), F-23 전용 `ModuleRoundTripTests` 상속(대신 `Schedule_enable_then_rollback_restores_the_original_disabled_state`가 롤백을 확인한다), `RuleRevocationTests`·`LocalSafetySwitchTests`(대신 `SafetySwitchStoreTests`와 각 모듈 테스트에 분산). 필요하면 후속 작업으로 보강한다.

### 위험 7. 알려진 기능 한계

- 전원 모드 드롭다운은 '전원 연결 시/배터리 사용 시' 2개가 아니라 1개다(RO-92 남은 이슈).
- 홈의 '관리자 권한으로 확인'은 VM·`IHomeInsightSource`까지만 연결됐고 상승 작업자 IPC 연결은 후속이다(RO-95 남은 이슈).
- 지원 종료·ESU 일자와 CPU 지원 목록 원본은 사람이 확정해야 한다(m2-plan.md 4.2절 `[확인 필요]`).
- UI 자동화로 창 요소를 읽을 때 5회 중 2회는 트리가 비어 있었다(측정 스크립트 한계로 보이나 접근성 도구에서도 재현되는지는 내레이터 확인(M2-C7)에서 같이 본다).

### 위험 8. M0·M1에서 넘어온 위험

서명 없는 배포의 SmartScreen·백신 오탐 위험(ADR-001)은 M1 A-5·M2-C6 전까지 그대로다. M1 사람 확인 항목도 모두 남아 있다.

---

## 6. m2-plan.md 3절 완료 기준 판정

| # | 기준(요약) | 판정 | 근거 |
|---|---|---|---|
| ① | (a) test 실패 0·건너뜀 0 (b) smoke 통과 (c) 안전 모드 훈련 | **부분 충족** | (a) 1136개 실패 0·건너뜀 0 충족 (b) smoke 3919ms 충족 (c) `SafeModeTests`(6)로 자동 부분 충족, 사람 훈련(M2-C5) 미실행 |
| ② | 롤백 왕복 100% | **자동 충족, 실기 미실행** | 롤백 왕복 클래스 18개 테스트 통과(`Win10ReadinessRoundTripTests`·`PowerModeSchemeRoundTripTests`·`PowerModeOverlayRoundTripTests`·`VisualEffectsRoundTripTests`·`VisualEffectsPerformancePresetRoundTripTests`·`GameModeRoundTripTests` 각 3). F-23은 `Schedule_enable_then_rollback_*`로 확인. 실제 레지스트리·SPI 왕복은 M2-C3 |
| ③ | Defender 탐지 0건 | **미실행** | M2-C6(사람 확인) |
| ④ | (a) 상주 프로세스 0개 (b) 최대 작업 집합 ≤ 50MB | **(b)만 충족** | (b) 중앙값 32.00MB(4.2절, 샌드박스 3000개·Debug). (a)는 등록 정의 자동 테스트가 없고(위험 6) 로그온 후 실측 M2-C4 미실행 |
| ⑤ | 안전 스위치 훈련 1회 | **자동 부분 충족, 훈련 미실행** | `SafetySwitchStoreTests`(9)·`ModuleOrchestratorTests`·`CleanupModuleTests`·`CommandDispatcherTests`·`ScheduledCleanerTests`. 사람 훈련 M2-C5 미실행 — 훈련 기록 표는 [safety-switch-drill.md](../testing/safety-switch-drill.md) 5장에 비어 있음 |
| ⑥ | NFR-A1~A7, ko/en 100% | **(a) 충족, (b) 미실행** | (a) `UiStaticCheckTests`(35) 통과(키 일치·하드코딩 0·금지 표현 0·자동화 이름, M2 화면 포함). (b) 내레이터·고대비·배율 M2-C7 미실행 |
| ⑦ | NFR-P2 대용량 탐색 | **판정 보류** | 4.1절: 121만 개 데이터 세트, 첫 결과 38ms(근사), 전체 103.5초. 30만 개 합성 단언 테스트 없음(위험 6) |
| ⑧ | 인수 조건 추적 | **충족** | 2장 추적표의 모든 행에 근거 테스트 클래스·개수와 사람 확인 연결이 있다. 단, F-01~F-04는 실앱 결함 표시(위험 1) |
| ⑨ | 안전 규칙(영구 삭제 API·`/O /U` 외 인수·글꼴 다듬기·수치 약속 금지) | **충족** | `LargeFilesNoPermanentDeleteTests`(1), `ForbiddenCommandTests`(8)·`DiskOptimizationModuleTests`, `FontSmoothingBanTests`(9), `UiStaticCheckTests`(금지 표현·수치 약속) |

보조 기준(m1-report 7장 ②·NFR-P1·P3): **미충족**. NFR-P1은 위험 1로 판정 불가, NFR-P3 웜은 위험 2로 미충족.

**M2 상태: 기능 8개·화면 4개·M1 잔여 3건·안전 장치의 구현과 자동 테스트는 끝났고(1136개 통과, 경고 0), 사람 확인(M2-C1~C9)이 모두 미실행이며 실제 앱 스캔 결함(위험 1)과 웜 시작 시간(위험 2)이 남아 '완료 전'이다.**

다음 할 일(순서대로):

1. 위험 1: 실제 앱 스캔에서 F-02~F-04가 `E_PRECONDITION`으로 끝나는 원인 조사·수정과 예외 로깅
2. 위험 2: 웜 시작 시간 구간별 측정과 개선
3. [m2-manual-verification.md](../testing/m2-manual-verification.md)와 M1 체크리스트([m1-manual-verification.md](../testing/m1-manual-verification.md))를 권장 순서로 수행
4. 기준 PC A(또는 30만 개 프로필 PC)에서 `scripts/measure-m2.ps1` 재측정(콜드 시작은 재부팅 직후)
5. 결과로 이 문서 4~6장과 [roadmap.md](../planning/roadmap.md) M2 상태 갱신
