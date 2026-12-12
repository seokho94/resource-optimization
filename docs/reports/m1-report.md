> **기준 시점: 2026-12-11 (작업 RO-75). 빌드·테스트·성능 수치는 모두 이 날 개발 PC에서 실제로 실행한 결과다. 사람이 직접 확인해야 하는 항목(내레이터·UAC·VM·설치 파일·Defender·실기 정리)은 실행하지 않았고 [m1-manual-verification.md](../testing/m1-manual-verification.md)로 넘겼다. 실행하지 않은 항목은 '미실행'과 이유를 적었다.**

# M1 완료 보고서: 범위, 인수 조건 추적표, 빌드·테스트 기록, 성능 측정, 남은 위험

- 작업: RO-75 (상위: RO-51 M1 품질·완료 점검)
- 근거: [roadmap.md 1.2절](../planning/roadmap.md)(M1 포함 기능·완료 기준 ①~⑥), [feature-spec.md](../planning/feature-spec.md) 1장·2장(기능별 인수 조건)·4.1절(NFR-P), [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md)(개인용·서명 없음·서버 없음)
- 짝 문서: [m1-manual-verification.md](../testing/m1-manual-verification.md)(M1 이후 사람 확인 체크리스트), [m0-poc-report.md](./m0-poc-report.md)

## 목차

1. [범위](#1-범위)
2. [기능별 인수 조건 추적표](#2-기능별-인수-조건-추적표)
3. [빌드·테스트 실행 기록](#3-빌드테스트-실행-기록)
4. [이번 작업에서 고친 것](#4-이번-작업에서-고친-것)
5. [성능 측정](#5-성능-측정)
6. [남은 위험](#6-남은-위험)
7. [M1 완료 기준 판정과 다음 할 일](#7-m1-완료-기준-판정과-다음-할-일)

---

## 1. 범위

M1 범위는 roadmap.md 1.2절의 **Must 15개 + Should 2개(F-07·F-08) = 17개**다. 다음 두 기능은 사용자 결정에 따라 원래 명세와 다르게 만들었다.

| 기능 | 원래 명세 | M1에서 만든 것 | 결정 근거 |
|---|---|---|---|
| F-29 라이선스·결제·해지 | Pro 구독·평생 라이선스 활성화, 갱신 고지, 2클릭 해지 | **골격만**: `ILicenseProvider`와 항상 Pro(개인용)를 돌려주는 `LocalLicenseProvider`. 설정(S-13)에 상태 한 줄. 결제·구독·업셀 화면 없음, 네트워크 호출 없음 | 사용자 답변 '골격만 만들어줘', ADR-001(서버 없음), UX-6 |
| F-12 앱 업데이트 | WinGet COM으로 목록을 보여 주고 고른 앱만 업데이트 | **업데이트 안내 방식**: 업데이트가 있는 앱과 방법(winget 명령 복사, 공급자/Store 페이지 열기)만 보여 준다. **앱은 업데이트를 실행하지 않는다**(실행 버튼 없음). COM을 쓸 수 없으면 '앱 설치 관리자 설치/업데이트 방법' 안내로 대체 | 사용자 답변 '내가 실행할게. 업데이트 방법만 알려줘' |

범위 밖(만들지 않음): M2 이후 기능, 원격 구성·킬 스위치, 텔레메트리 전송, 라이선스 서버 연동. 동의 같은 상태는 로컬 설정 파일에만 저장한다.

---

## 2. 기능별 인수 조건 추적표

### 2.1 상태 표기

| 표기 | 뜻 |
|---|---|
| **완료** | 모듈(또는 엔진)과 화면이 있고, 실제 앱(`App.xaml.cs`)에 실제 구현이 연결돼 있으며, 인수 조건을 자동 테스트로 검증한다 |
| **모듈 완료·앱 미연결** | 모듈·ViewModel·화면과 자동 테스트는 있지만, 실제 앱 구성에서는 빈 구현(`EmptyModuleOrchestrator`, `EmptyStartupAppsService` 등)이 연결돼 있어 화면에 실제 데이터가 나오지 않는다([6장 위험 1](#위험-1-ui가-실제-모듈에-연결되지-않음)) |
| **골격** | 결정에 따라 의도적으로 축소한 구현(F-29) |

테스트 수는 해당 클래스의 `[Fact]`/`[Theory]` 개수다(Theory는 데이터 행마다 더 실행된다). 모든 테스트는 3장 실행에서 통과했다.

### 2.2 추적표 (17개)

| 기능 | 이름 | 상태 | 근거 테스트 (프로젝트 / 파일·클래스, 테스트 수) | 자동 테스트가 보지 않는 것 → 사람 확인 |
|---|---|---|---|---|
| F-01 | 원클릭 스캔/정리 | 모듈 완료·앱 미연결 | Nimbus.Ui.Tests / `ScanFlowViewModelTests`(12), `ModuleOrchestratorTests`(5) | 실제 앱 스캔은 빈 오케스트레이터 → B-1 '해당 없음(미연결)' |
| F-02 | 임시/캐시 파일 정리 | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `CleanupModuleTests`(22), `SystemCleanupModuleTests`(24); Nimbus.Ui.Tests / `CleanupViewModelTests`(5) | 실제 NTFS·잠금 파일 → B-1 |
| F-03 | Windows 업데이트 캐시 정리 | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `SystemCleanupModuleTests`(24); Nimbus.Architecture.Tests / `ForbiddenCommandTests`(1, `/ResetBase` 금지) | 실제 서비스 중지·DISM → B-1·A-2 |
| F-04 | 휴지통 정리 | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `CleanupModuleTests`(`Recycle_bin_scan_separates_expired_from_all_and_deletes_pairs` 등) | 실제 휴지통 → B-1 |
| F-05 | 브라우저 캐시 정리 | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `CleanupModuleTests`(`Browser_*`, `Running_browser_*`, `Chromium_lockfile_*` 등) | 실행 중 브라우저 건너뜀 실기 → B-1 |
| F-06 | 시작 프로그램 관리 | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `StartupAppsModuleTests`(11), `StartupCollectionTests`(8), `StartupAppsUserRoundTripTests`(공통 `ModuleRoundTripTests` 상속), `StartupAppsRealRegistryTests`(2); Nimbus.Elevated.Tests / `StartupMachineRoundTripTests`(6); Nimbus.Ui.Tests / `StartupAppsViewModelTests`(11) | 앱은 `EmptyStartupAppsService`를 씀(실제 `StartupAppsService`는 있으나 미연결) → A-4 |
| F-07 | 예약 작업 관리 | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `ScheduledTasksModuleTests`(11); Nimbus.Platform.Windows.Tests / `TaskSchedulerTests`(4); Nimbus.Ui.Tests / `ScheduledTasksViewModelTests`(9) | 앱은 `EmptyScheduledTasksService`를 씀 |
| F-08 | 국내 금융·보안 에이전트 설명 DB | 모듈 완료·앱 미연결 | Nimbus.Definitions.Tests / `DescriptionsTests`(10, 상위 30개 정의 로드·매칭); Nimbus.Ui.Tests / `StartupAppsViewModelTests`(설명 표시) | 설명은 S-08 목록에 붙는데 F-06·F-07이 미연결이라 실제 앱에는 표시할 항목이 없다 |
| F-10 | 프라이버시 '권장' 등급 | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `PrivacyModuleTests`(20); Nimbus.Ui.Tests / `PrivacyViewModelTests`(6) | 실제 설정 앱 반영 → A-4 |
| F-12 | 앱 업데이트(안내 방식) | 모듈 완료·앱 미연결(COM 조회 미구현) | Nimbus.Modules.Tests / `AppUpdateGuideTests`(5); Nimbus.Architecture.Tests / `AppUpdateReadOnlyTests`(1, 설치·업그레이드 API 사용 금지); Nimbus.Ui.Tests / `UpdatesViewModelTests`(6) | `IWinGetCatalog`의 WinGet COM 구현이 없고 앱은 `UnavailableWinGetCatalog`(항상 '쓸 수 없음' → 대체 안내)를 쓴다([위험 2](#위험-2-winget-com-조회-구현-없음)) → B-4 |
| F-16 | 시스템 상태 대시보드 | 완료 | Nimbus.Modules.Tests / `HealthModuleTests`(5); Nimbus.Ui.Tests / `HomeViewModelTests`(7) | 실제 값 표시는 앱 실행으로 확인(5장 측정 중 창 표시는 확인, 수치 정확도는 미확인) |
| F-18 | 효과 리포트(전후 비교) | 모듈 완료·앱 미연결 | Nimbus.Modules.Tests / `HealthModuleTests`(스냅숏 저장·차이 계산); Nimbus.Ui.Tests / `ScanFlowViewModelTests`(결과 화면) | 스냅숏 수집은 연결돼 있으나 정리 흐름이 미연결이라 실제 전후 값이 나오지 않는다 → B-1 |
| F-20 | 변경 이력·롤백 | 완료 | Nimbus.Engine.Tests / `TransactionTests`(14); Nimbus.Storage.Tests / `HistoryStoreTests`(13), `InterruptedSessionTests`(7); Nimbus.Core.Tests / `HistorySchemaTests`; Nimbus.Ui.Tests / `HistoryTests`(14, `--revert-all` 포함) | 제거 시 되돌리기 실기 → B-3 |
| F-21 | 시스템 복원 지점 연동 | 완료(실기 미확인) | Nimbus.Engine.Tests / `SafetyTests.cs`의 `RestorePointPolicyTests`; Nimbus.Elevated.Tests / `RestorePointAndRecoveryCommandTests`(8) | 실제 SrClient 호출 → B-2 |
| F-22 | 관리되는 PC·에디션 감지 | 완료(실기 미확인) | Nimbus.Engine.Tests / `SafetyTests.cs`의 `EnvironmentDetectorTests`; Nimbus.Modules.Tests / `HealthModuleTests`(안정성 지표) | 도메인·Intune PC에서의 실제 감지 → A-2 7장 |
| F-28 | 개인정보 동의·텔레메트리 설정 | 완료 | Nimbus.Ui.Tests / `ShellOnboardingTests`(11, 기본 꺼짐·동의 저장·철회), `SettingsViewModelTests`(4) | 전송 코드 자체가 없다(`src`에 `HttpClient`·`System.Net.Http` 사용 0건, 2026-12-11 검색). 네트워크 캡처는 미실행 |
| F-29 | 라이선스(골격) | 골격 | Nimbus.Core.Tests / `LocalLicenseProviderTests`(2); Nimbus.Architecture.Tests / `LicensingNoNetworkTests`(1, 네트워크·기기 식별 API 금지); Nimbus.Ui.Tests / `SettingsViewModelTests`(상태 한 줄) | 없음(결제·해지는 범위 밖) |

공통 품질 검사(기능 하나에 묶이지 않음): Nimbus.Architecture.Tests / `UiStaticCheckTests`(접근성 이름·ko/en 키 일치·하드코딩 문자열·금지 표현·Run 바인딩 모드), `BannedSymbolsTests`, `ReferenceRuleTests`; Nimbus.Ipc.Tests 4개 클래스(파이프 인증·프로토콜 위반).

요약: 17개 중 **완료 5개**(F-16·F-20·F-21·F-22·F-28), **골격 1개**(F-29), **모듈 완료·앱 미연결 11개**(F-01~F-08·F-10·F-12·F-18). 모든 기능에 근거 자동 테스트가 있고 전부 통과하지만, 앱 구성 연결이 남아 있어 M1을 '완료'로 판정하지 않는다(7장).

---

## 3. 빌드·테스트 실행 기록

| 항목 | 값 |
|---|---|
| 일시 | 2026-12-11 19:55경 (로컬) |
| 환경 | 개발 PC, Windows 10.0.26300, .NET SDK 10.0.405, PowerShell 7.4.6 |
| 명령 | `pwsh -NoProfile -File build/build.ps1` (Release, 경고=오류) |
| 비고 | 이 세션의 셸 PATH에 `dotnet`이 없어 처음 실행은 `dotnet SDK를 찾을 수 없습니다`로 바로 끝났다. `$env:PATH = "$env:ProgramFiles\dotnet;$env:PATH"`로 이 프로세스에만 PATH를 더해 다시 실행했다 |

### 3.1 최종 실행 (4장 수정 반영 후)

| 단계 | 결과 | 시간 |
|---|---|---|
| restore | 성공 | 3.4s |
| build | 성공, 경고 0개·오류 0개 | 20.3s |
| test | 성공, **합계 788 / 성공 788 / 실패 0 / 건너뜀 0**, trx 12개(`artifacts\test-results`) | 10.1s |
| publish | 성공(Nimbus.Ui, Nimbus.Elevated, Nimbus.Scheduled, win-x64) | 46.7s |
| pe-flags | 성공(Elevated·Scheduled `DependentLoadFlags=0x800`) | 0.1s |
| manifest | 성공(trust-manifest.json 3개) | 1.1s |
| 종료 코드 | 0 (전체 1분 22초) | |

테스트 프로젝트별 결과(trx 집계):

| 프로젝트 | 테스트 | 실패 |
|---|---|---|
| Nimbus.Core.Tests | 212 | 0 |
| Nimbus.Modules.Tests | 138 | 0 |
| Nimbus.Ui.Tests | 115 | 0 |
| Nimbus.Platform.Windows.Tests | 68 | 0 |
| Nimbus.Engine.Tests | 59 | 0 |
| Nimbus.Definitions.Tests | 42 | 0 |
| Nimbus.Architecture.Tests | 39 | 0 |
| Nimbus.Testing.Fakes.Tests | 32 | 0 |
| Nimbus.Ipc.Tests | 27 | 0 |
| Nimbus.Elevated.Tests | 21 | 0 |
| Nimbus.Storage.Tests | 20 | 0 |
| Nimbus.Engine.Generators.Tests | 15 | 0 |
| **합계** | **788** | **0** |

### 3.2 수정 전 실행

4장 수정 전에 같은 명령으로 한 번 실행했다: 종료 코드 0, 합계 786 / 실패 0(Nimbus.Architecture.Tests 37개). 이 빌드는 테스트를 모두 통과했지만 **publish된 앱이 시작하자마자 죽었다**(4장). 차이 2개는 4장에서 추가한 검사다.

### 3.3 실행하지 않은 것

| 항목 | 상태 | 이유 |
|---|---|---|
| `build.ps1 -Installer`(Inno Setup) | 미실행 | 이 PC에 ISCC가 없다. A-3으로 넘김 |
| `build.ps1 -Arm64` | 미실행 | M1 완료 범위 밖. 테스트를 돌릴 수 없는 교차 빌드 |
| VM 통합 테스트(Win10 22H2·Win11 25H2) | 미실행 | VM 없음. A-4로 넘김 |

---

## 4. 이번 작업에서 고친 것

성능 측정(5장)을 처음 돌렸을 때 시작 시간·메모리가 모두 빈 값으로 나왔다. 앱을 따로 실행해 Windows 이벤트 로그(Application, `.NET Runtime`)를 보니 시작할 때 처리되지 않은 예외로 종료되고 있었다.

```
System.Windows.Markup.XamlParseException: 속성 'System.Windows.Documents.Run.Text' 설정에서 예외가 throw되었습니다.
 ---> System.InvalidOperationException: TwoWay 또는 OneWayToSource 바인딩은
      'Nimbus.Ui.Localization.LocalizationService' 형식의 읽기 전용 속성 'Item'에서 작동하지 않습니다.
```

| 파일 | 변경 | 이유 |
|---|---|---|
| `src/Nimbus.Ui/Views/MainWindow.xaml` (S-13 버전 행) | `<Run Text="{Binding [Settings_Version], …}">`에 `Mode=OneWay` 추가 | `Run.Text`의 기본 바인딩은 TwoWay라 읽기 전용 인덱서에 붙이면 창을 만들 때 죽는다. RO-70에서 들어온 줄이다. ViewModel 테스트는 XAML을 띄우지 않아 잡지 못했다 |
| `tests/Nimbus.Architecture.Tests/UiStaticChecks.cs`, `UiStaticCheckTests.cs` | `FindTwoWayRunBindings` 검사와 테스트 2개(현재 XAML 검사, 위반 샘플) 추가 | 같은 실수가 다시 들어오면 빌드에서 막는다 |

이 세션 전부터 커밋되지 않은 채 남아 있던 두 수정도 같이 커밋했다. 둘 다 선행 작업 브랜치를 합친 뒤 테스트를 통과시키는 데 필요한 수정이라 되돌리지 않았다.

| 파일 | 변경 | 이유 |
|---|---|---|
| `src/Nimbus.Ui/Views/MainWindow.xaml` | S-08 시작 프로그램·예약 작업 목록과 S-11 이력 목록의 `ListBox` 3개에 `AutomationProperties.Name` 추가 | RO-74의 `UiStaticCheckTests.Interactive_elements_have_automation_names`는 `ListBox`에 명시 이름을 요구한다. RO-67·RO-69·RO-71에서 들어온 목록에는 이름이 없어서, 이 브랜치에 `agile/integration`을 합친 뒤 검사가 실패했다 |
| `tests/Nimbus.Ui.Tests/ShellOnboardingTests.cs` | 프라이버시 페이지가 더는 자리표시 페이지가 아니라고 기대값 변경(`IsPlaceholderPage` false, `IsPrivacyPage` true) | RO-68이 S-09 프라이버시 화면을 실제로 만들었으므로 RO-74 시점의 기대값이 낡았다 |

---

## 5. 성능 측정

- 스크립트: [scripts/measure-m1.ps1](../../scripts/measure-m1.ps1) (읽기 전용, 시스템 설정을 바꾸지 않는다)
- 명령: `pwsh -NoProfile -File scripts/measure-m1.ps1 -ScanProxy -OutFile $env:TEMP\measure-m1b.json`
- 측정 시각: 2026-12-11T19:57:32, OS `Microsoft Windows NT 10.0.26300.0`, 대상 `artifacts\publish\Nimbus.Ui\release_win-x64\Nimbus.Ui.exe`(3.1절 빌드)
- 측정 PC: 개발 PC. **feature-spec.md 4.1절의 '기준 PC A'가 아니다.** 아래 판정은 참고용이다.

### 5.1 시작 시간·메모리 (NFR-P3, NFR-P5)

'프로세스 시작 → 주 창 핸들 생김'까지 시간(대시보드 첫 타일 렌더의 근사치)과, 그 뒤 5초 대기 후 메모리다. 모듈 화면이 미연결(위험 1)이라 실제 데이터가 다 들어찬 상태의 메모리는 아니다.

| 회차 | 구분 | 창 표시(ms) | 작업 집합(MB) | 개인 작업 집합(MB) |
|---|---|---|---|---|
| 1 | cold?(빌드 직후 첫 실행, 재부팅 후가 아니라 진짜 콜드는 아님) | 1408 | 164.8 | 72.1 |
| 2 | warm | 1055 | 147.3 | 64.1 |
| 3 | warm | 1071 | 147.5 | 64.2 |
| 4 | warm | 1090 | 147.7 | 64.5 |
| 5 | warm | 1059 | 147.8 | 64.6 |

| 기준 | 값 | 참고 판정 |
|---|---|---|
| NFR-P3 웜 시작 1500ms 이하 | 웜 중앙값 **1059ms** | 충족(개발 PC). 단 측정 지점이 ETW 첫 타일 마커가 아니라 주 창 핸들 생성 시점이다 |
| NFR-P3 콜드 시작 3000ms 이하 | 1408ms(진짜 콜드 아님) | **미측정**: 재부팅 직후 측정이 필요하다 → A-3 |
| NFR-P5 UI 메모리 150MB 이하 | 개인 작업 집합 64.1~72.1MB(작업 집합 147.3~164.8MB) | 충족(개발 PC, 대시보드 화면). NFR-P5는 '개인 작업 집합'으로 정의돼 있다(feature-spec.md 4.1절). 공유 DLL을 포함한 작업 집합은 참고로만 적었다. 결과 화면(S-05)은 위험 1로 측정하지 못했다 |

수정 전 빌드(4장)로 처음 측정했을 때는 5회 모두 창이 뜨기 전에 프로세스가 죽어 모든 값이 비었다(`measure-m1.json`, 19:53:49). 그 결과는 판정에 쓰지 않았다.

### 5.2 스캔 시간 (NFR-P1)

| 항목 | 값 |
|---|---|
| 앱 안 원클릭 스캔(F-01) 시간 | **미실행**: 실제 앱의 스캔 흐름이 빈 오케스트레이터에 연결돼 있어 잴 대상이 없다([위험 1](#위험-1-ui가-실제-모듈에-연결되지-않음)) |
| 대리 값(NFR-P1 판정 아님): 사용자 TEMP 읽기 전용 열거 | 148,827개 파일, 4,204.4MB, **3,200ms** |
| 참고: 첫 측정(수정 전 빌드와 같은 실행)의 같은 대리 값 | 148,821개, 4,204.4MB, 7,749ms(파일 시스템 캐시가 차기 전) |

대리 값은 F-02 사용자 TEMP 대상 하나를 열거한 시간이라, 전체 스캔(정크 4종·시작 프로그램·프라이버시·업데이트·상태)의 하한 참고치일 뿐이다.

---

## 6. 남은 위험

### 위험 1. UI가 실제 모듈에 연결되지 않음

`App.xaml.cs`는 홈(F-16)·변경 이력(F-20)·설정(F-28·F-29)만 실제 구현으로 만든다. 나머지는 `ShellViewModel`의 기본값을 쓴다.

| 화면 | 앱에서 쓰는 구현 | 실제 구현(있음) |
|---|---|---|
| S-03~S-06 스캔 흐름(F-01·F-18) | `EmptyModuleOrchestrator` | 모듈 레지스트리·`IModuleOrchestrator` 실제 구성 없음 |
| S-07 정리 상세(F-02~F-05) | `EmptyModuleOrchestrator` | Cleanup 모듈 |
| S-08 시작 프로그램(F-06·F-08) | `EmptyStartupAppsService` | `StartupAppsService` |
| S-08 예약 작업(F-07·F-08) | `EmptyScheduledTasksService` | `WindowsTaskScheduler` + ScheduledTasks 모듈 |
| S-09 프라이버시(F-10) | `EmptyModuleOrchestrator`, `NoRollbackService` | Privacy 모듈 |

영향: 사용자가 앱을 켜도 스캔·정리·시작 프로그램·예약 작업·프라이버시 화면에 실제 항목이 나오지 않는다. roadmap 완료 기준 ②(F-01 스캔 전후 동일, NFR-P1)와 B-1 실기 확인을 할 수 없다. 대응: 모듈 레지스트리와 스캔 컨텍스트를 `App.xaml.cs`에 연결하는 작업을 별도 작업으로 만든다(RO-51 하위 작업으로 제안).

### 위험 2. WinGet COM 조회 구현 없음

`IWinGetCatalog`의 실제 구현(Microsoft.Management.Deployment 읽기 전용 조회)이 없다. 앱은 `UnavailableWinGetCatalog`를 써서 항상 'COM을 쓸 수 없음 → 앱 설치 관리자 설치/업데이트 방법' 안내를 보여 준다. 업데이트 대상 목록 기능은 사실상 꺼져 있다. 대응: COM 구현과 연결을 별도 작업으로 만든다. B-4는 그 전까지 대체 안내와 명령 문구만 확인할 수 있다.

### 위험 3. XAML 실행 오류를 ViewModel 테스트가 잡지 못함

4장의 시작 충돌은 788개 테스트가 모두 통과한 상태에서 났다. 이번에는 `Run` 바인딩 검사를 더했지만, 다른 종류의 XAML 실행 오류(잘못된 리소스 키, 바인딩 경로)는 여전히 앱을 직접 띄워야 보인다. 대응: `scripts/measure-m1.ps1`을 빌드 후 연기 검사(smoke)로 함께 돌리고, 창이 뜨지 않으면 실패로 본다. 더 나아가 STA 스레드에서 `MainWindow`를 만들어 보는 UI 테스트를 검토한다.

### 위험 4. 사람 확인 항목 전부 미실행

내레이터, UAC 실기, VM 왕복, 설치 파일 실측, Defender·SmartScreen, 원클릭 정리 실기, 복원 지점, 제거 시 되돌리기, 업데이트 안내 명령 실행은 모두 아직 확인하지 않았다(사용자 결정: M1 이후 한꺼번에). 절차와 기록 칸은 [m1-manual-verification.md](../testing/m1-manual-verification.md) A-1~A-5, B-1~B-4에 있다.

### 위험 5. 성능 측정이 기준 PC A에서 이뤄지지 않음

5장 값은 개발 PC 값이다. 콜드 시작은 재부팅 직후 측정이 아니고, 스캔 시간은 대리 값뿐이다. 위험 1 해소 후 기준 PC A(또는 VM)에서 재부팅 직후 `measure-m1.ps1`을 다시 돌려 이 장과 5장을 갱신한다.

### 위험 6. M0에서 넘어온 위험

[m0-poc-report.md](./m0-poc-report.md)의 R1(WPF 시작 시간·메모리) 잠정 판정은 5.1절 웜 값으로는 기준 안이지만 콜드 값이 없어 아직 확정할 수 없다. 서명 없는 배포의 SmartScreen·백신 오탐 위험(ADR-001)은 A-5 전까지 그대로다.

---

## 7. M1 완료 기준 판정과 다음 할 일

| roadmap 1.2절 완료 기준 | 판정 | 근거 |
|---|---|---|
| ① Must 15개 인수 조건 자동화 테스트 통과 | **단위 테스트 부분 충족** | 2장: 모든 기능에 근거 테스트가 있고 788개 통과. VM 통합 테스트는 미실행 |
| ② F-01 스캔 전후 동일, NFR-P1·NFR-P3 충족 | **미충족** | 위험 1로 앱 스캔 측정 불가. 웜 시작만 기준 안(개발 PC) |
| ③ 롤백 왕복(F-06·F-07·F-10) 100% | 자동 테스트로 충족 | `ModuleRoundTripTests` 상속 클래스, `StartupMachineRoundTripTests`, `ScheduledTasksModuleTests`, `PrivacyModuleTests`. 실제 레지스트리 왕복은 A-4 |
| ④ 설명 DB 상위 30개 매칭률 100%(F-08) | 자동 테스트로 충족 | `DescriptionsTests` |
| ⑤ 텔레메트리 미동의 시 전송 0건(F-28) | 코드 수준 충족 | 전송 코드 없음. 네트워크 캡처는 미실행 |
| ⑥ 알파 참가자 데이터 손실 신고 0건 | 미실행 | 알파 배포 전 |

**M1 상태: 기능 구현·자동 테스트는 끝났으나 앱 구성 연결(위험 1·2)과 사람 확인(위험 4)이 남아 '완료 전'이다.**

다음 할 일(순서대로):

1. 위험 1: 스캔 흐름·정리·시작 프로그램·예약 작업·프라이버시를 `App.xaml.cs`에서 실제 구현에 연결
2. 위험 2: WinGet COM 읽기 전용 카탈로그 구현과 연결
3. 위험 3: 빌드 후 앱 시작 연기 검사
4. 1~3 뒤 [m1-manual-verification.md](../testing/m1-manual-verification.md)를 순서대로 수행하고, 기준 PC A에서 `measure-m1.ps1` 재측정
5. 결과로 이 문서 5·6·7장과 [roadmap.md](../planning/roadmap.md) M1 상태 갱신
