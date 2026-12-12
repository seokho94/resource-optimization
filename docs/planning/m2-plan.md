> **기준 시점: 2026-12-13 (작업 RO-80). 개인용 전제([ADR-001](../design/decisions/adr-001-unsigned-trust-model.md): 서명 없음, 원격 CI·CDN·서버 없음)로 M2 범위·완료 기준·작업 순서를 다시 정한 계획서다. 이 문서는 코드를 바꾸지 않는다. 테스트 이름 중 '(예정)'은 해당 구현 작업에서 만들 이름이고, 이미 있는 테스트는 M1 보고서([m1-report.md](../reports/m1-report.md))에 적힌 이름이다.**

# M2 계획서: 개인용 전제의 범위·완료 기준·작업 순서

- 작업: RO-80 (상위: RO-76 M2 선행: M1 잔여 연결과 M2 범위·완료 기준 정리)
- 근거: [roadmap.md 1.3절](./roadmap.md), [m1-report.md](../reports/m1-report.md) 6·7장, [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md), [feature-spec.md](./feature-spec.md) 2.7~2.9·2.11절·4장, [modules.md](../design/modules.md) 3.1.8·3.6~3.8절, [ui-ux.md](../design/ui-ux.md) S-12·S-14·S-15·S-16, [security-and-release.md](../design/security-and-release.md) 6장
- 짝 문서: [m1-manual-verification.md](../testing/m1-manual-verification.md) (M2 사람 확인 항목은 6장 기준으로 같은 방식의 `m2-manual-verification.md`를 만든다)

## 목차

1. [범위](#1-범위)
2. [ADR-001로 바뀌는 항목](#2-adr-001로-바뀌는-항목)
3. [M2 완료 기준 재정의](#3-m2-완료-기준-재정의)
4. [기능별 설계 결정과 가정](#4-기능별-설계-결정과-가정)
5. [작업 순서와 의존 관계](#5-작업-순서와-의존-관계)
6. [사람 확인으로 넘길 항목](#6-사람-확인으로-넘길-항목)

---

## 1. 범위

### 1.1 M2 기능 8개와 화면

| 기능 | 이름 | MoSCoW | 모듈(예정) | 화면 | 핵심 인수 조건(feature-spec) |
|---|---|---|---|---|---|
| F-14 | 대용량 파일 탐색 | Should | Storage | S-15 | 관리자 권한 없음, 삭제는 휴지통만(영구 삭제 없음), 온라인 전용 파일 제외, 표 보기 제공, NFR-P2 |
| F-17 | Windows 10 지원 종료·Win11 요건 점검 | Should | Health 확장(`Win10ReadinessModule`) | S-02 홈의 카드 | Windows 10에서만 표시, 항목별 판정, 위험 설정 복원은 확인 후에만·이력 기록 |
| F-19 | 예약 자동 실행 | Should, Pro | `Nimbus.Scheduled` | S-12 | 상주 프로세스 0개, 위험도 '하' 삭제형만, 배터리 시 미실행, 만료 시 비활성화(삭제 아님), NFR-P6 |
| F-23 | 디스크 최적화 점검 | Should | Performance | S-14 | SSD는 '최적화(TRIM)'·`/O` 외 옵션 금지, 자체 조각 모음 없음, `ScheduledDefrag` 켜기 롤백 |
| F-24 | 전원 모드·구성표 | Should | Performance | S-14 | Modern Standby에서 구성표 생성 안 함, 롤백 시 이전 GUID·오버레이 복구, 관리자 권한 불필요 |
| F-25 | 시각 효과 프리셋 | Should | Performance | S-14 | 즉시 반영, 글꼴 다듬기 불변, '복원'으로 전부 복귀 |
| F-26 | 게임 모드 상태·토글 | Could | Performance | S-14 | 설정 앱과 일치, FPS 수치 약속 문구 없음 |
| F-27 | '하지 않는 이유' 안내 | Should | (콘텐츠) | S-16(= S-13 설정 > 도움말 Expander 4행) | 4개 항목 ko/en, 대체 기능 링크 |

화면은 S-12·S-14·S-15·S-16 네 개다. S-16은 독립 화면이 아니라 S-13 도움말 섹션에 통합한다(ui-ux.md S-16, 화면 ID와 F-27 추적은 유지).

### 1.2 M1 잔여 3건 (M2 선행 작업)

M2 기능이 올라갈 기반이라 M2 범위에 함께 둔다(m1-report.md 6장 위험 1~3, 7장 '다음 할 일' 1~3).

| # | 잔여 | 내용 | 끝났다고 보는 조건 |
|---|---|---|---|
| R-1 | 앱 구성 연결 (m1-report 위험 1) | `App.xaml.cs`의 `EmptyModuleOrchestrator`·`EmptyStartupAppsService`·`EmptyScheduledTasksService`·`NoRollbackService`를 모듈 레지스트리·실제 서비스로 교체 | `AppCompositionTests`(예정)가 실제 구성에서 빈 구현이 하나도 없음을 확인, F-01 스캔 전후 스냅숏 동일 테스트 통과 |
| R-2 | WinGet COM 읽기 전용 조회 (위험 2) | `IWinGetCatalog`의 COM 구현. 설치·업그레이드 API는 쓰지 않음(`AppUpdateReadOnlyTests` 유지) | 페이크 COM 경계 테스트 통과, COM 실패 시 기존 대체 안내로 되돌아감 |
| R-3 | 앱 시작 연기 검사 (위험 3) | `scripts/measure-m1.ps1`의 창 표시 확인을 빌드 후 단계로 연결, 창이 안 뜨면 실패 | `build/build.ps1`에 smoke 단계 추가, 일부러 깨뜨린 XAML에서 실패함을 확인 |

M2 범위 밖(만들지 않음): M3 이후 기능(F-09 등), 결제·구독·업셀 화면(F-29는 골격 유지, S-12 Free 업셀 인포바와 가격 문구 없음), 텔레메트리 전송.

---

## 2. ADR-001로 바뀌는 항목

roadmap.md 1.3절의 목표·산출물·완료 기준에 나온 항목을 빠짐없이 적었다. 판정은 **유지 / 대체 / 제외** 셋 중 하나다. 근거 칸의 'ADR 2장 n항' 등은 [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md)의 절·항 번호다.

### 2.1 산출물

| # | roadmap 1.3절 원안 | 판정 | 개인용 대체 / 제외 사유 | 근거 |
|---|---|---|---|---|
| 1 | 모듈 Storage(F-14)·Performance(F-23~F-26)·Health 확장(F-17) | **유지** | 변경 없음. 서명과 무관한 로컬 모듈 | ADR 2장 4항(`WinVerifyTrust` 조회 등 로컬 기능은 그대로) |
| 2 | `Nimbus.Scheduled`(F-19) | **유지(검증 방식 대체)** | 실행 전 '서명 검증'을 `IBinaryTrustVerifier`(`TrustPurpose.ScheduledCleaner`, 해시 허용 목록) 검증으로 바꾼다. 실패 시 실행하지 않고 다음 앱 실행 때 '파일 무결성' 안내(F-19 예외 표) | ADR 2장 2·3항, 3.1절 W-1~W-6, 3.4절 `TrustPurpose` |
| 3 | 화면 S-12·S-14·S-15·S-16 | **유지** | S-12의 Free 업셀 인포바·가격 문구는 만들지 않는다(F-29 골격, UX-6). `ILicenseProvider` 상태로만 분기 | m1-report 1장(F-29 결정, 서버 없음은 ADR 1장·2장 7항) |
| 4 | 원격 구성(킬 스위치) | **대체** | 서명된 원격 구성 대신 **로컬 안전 스위치**: 관리자 전용 경로(`%ProgramData%\Nimbus\`)의 설정 파일 또는 정의 키로 서명한 로컬 파일이 기능을 끄는 방향으로만 동작. 4.6절 | ADR 2장 5·7항(CDN 없음, 정의 파일 ECDSA 유지), 3.6절 |
| 5 | 규칙 철회 경로 | **대체** | 같은 로컬 안전 스위치의 `revokedRules`(정의 파일 규칙 단위 철회). 서명 검증 실패·키 분실 시 마지막 정상 정의 또는 내장 기본 정의로 동작, 삭제 범위를 넓히는 방향으로 실패하지 않음 | ADR 3.6절(키 분실·유출 절차), security-and-release.md 6.3절 구조 재사용 |
| 6 | 크래시 루프 방지(원안은 6.1절의 안전 모드, 구성 파일과 별개) | **유지** | 네트워크가 필요 없다. 시작 후 10초 안 3회 연속 종료 시 안전 모드 | security-and-release.md 6.1절, ADR 2장 7항과 충돌 없음 |
| 7 | 베타 채널 배포(웹 CDN) | **제외** | 실행 파일을 원격에 올리지 않는다. 대신 로컬 빌드 결과(`build.ps1`)를 본인 PC에 설치해 쓰는 것이 '베타'다 | ADR 2장 7항, 1장 말미 |
| 8 | 오탐 사전 신고 기록 | **제외** | 불특정 다수 배포가 없어 백신사 사전 신고를 하지 않는다. 본인 PC에서 Defender 검사만 사람 확인 A-5로 유지하고, 오탐이 나면 ADR 3.7절 절차(Microsoft 제출 포털)로 대응 | ADR 3.7절, 4장 RR-5 |
| 9 | 개인정보처리방침 초안(O-6 자문 반영) | **제외** | 서버·텔레메트리 전송·외부 사용자가 없다. 앱은 F-28 동의 화면의 원문 표시로 충분하다(전송 코드 없음, m1-report 2장 F-28) | ADR 1장(개인 사용, 서버 없음), 2장 7항 |
| 10 | 접근성 자동 검사 리포트 | **유지** | 이미 있는 `UiStaticCheckTests`·ko/en 키 일치 검사를 M2 화면 4개에 확장하고 결과를 M2 보고서에 표로 옮긴다. 내레이터 실측은 사람 확인 | 서명과 무관, feature-spec NFR-A1~A7 |

### 2.2 목표 문장과 완료 기준에 나온 항목

| # | roadmap 1.3절 원안 | 판정 | 개인용 대체 / 제외 사유 | 근거 |
|---|---|---|---|---|
| 11 | 목표: 베타 채널로 공개해 실사용 지표 수집 | **대체** | 본인 PC 사용 기록과 자동 테스트 결과로 대체. 외부 사용자·공개 없음 | ADR 1장 |
| 12 | 목표: SmartScreen 평판 쌓기 | **제외** | 평판은 불특정 다수 다운로드로만 쌓인다. 내 PC에서 빌드·설치하면 SmartScreen이 개입하지 않을 가능성이 높다(실측은 A-5) | ADR 3.7절 |
| 13 | 목표: 백신사 사전 신고 | **제외** | #8과 같음 | ADR 3.7절 |
| 14 | 완료 기준 ① crash-free ≥ 99.0% | **대체** | 텔레메트리 기반 측정 불가(전송 코드 없음). 대체: 로컬 크래시 파일(`%LocalAppData%\Nimbus\crash\`) 0건 + 연기 검사·안전 모드 훈련 통과 | ADR 2장 7항, security-and-release.md 6.1절 |
| 15 | 완료 기준 ② 롤백 성공률 ≥ 99% | **유지** | 롤백 왕복 자동 테스트를 M2 신규 모듈에도 확장해 100%를 기준으로 삼는다(기준 강화) | feature-spec NFR-R2, m1-report 7장 ③ |
| 16 | 완료 기준 ③ 주요 백신 PUA/악성 탐지 0건 | **대체** | 릴리스마다 V3·알약·VirusTotal 검사는 제외. Defender 로컬 검사 0건만 사람 확인 A-5 | ADR 3.7절 |
| 17 | 완료 기준 ④ 예약 실행 상주 프로세스 0개, 작업 집합 ≤ 50MB | **유지** | 변경 없음 | feature-spec NFR-P6 |
| 18 | 완료 기준 ⑤ 킬 스위치·규칙 철회를 베타 채널에서 훈련 1회 | **대체** | 로컬 안전 스위치 훈련 1회(로컬 파일로 기능 끄기 → 새 적용 막힘·롤백은 가능 → 해제). 2시간 SEV1 목표는 CDN이 없어 의미가 없으므로 '파일을 놓으면 즉시 반영'으로 바꿈 | security-and-release.md 6.2절 안전 규칙 재사용 |
| 19 | 완료 기준 ⑥ NFR-A1~A7 검사 통과, ko/en 번역률 100% | **유지** | 자동 검사와 사람 확인으로 나눠 확인 | feature-spec NFR-A·NFR-L |

---

## 3. M2 완료 기준 재정의

roadmap 1.3절 ①~⑥을 개인용으로 바꾼 측정 가능한 기준이다. '확인 방법'의 테스트 이름이 '(예정)'이면 해당 작업이 만든다. 모든 자동 항목은 `pwsh -NoProfile -File build/build.ps1`(경고=오류) 한 번으로 돌아야 한다.

| # | 원안 | 재정의한 기준(측정 가능) | 확인 방법 | 구분 |
|---|---|---|---|---|
| ① | crash-free ≥ 99.0% | (a) `build.ps1` test 단계 실패 0, 건너뜀 0. (b) 연기 검사(R-3)가 publish된 앱에서 주 창 핸들을 얻음. (c) 안전 모드 훈련 1회: 시작 직후 3회 연속 종료를 흉내 내면 안전 모드로 시작 | `build.ps1` test·smoke 단계, `CrashLoopSafeModeTests`(예정), 사람 확인 C-5 | 자동 |
| ② | 롤백 성공률 ≥ 99% | F-17 복원·F-23 예약 작업·F-24·F-25·F-26 롤백 왕복 **100%**(항목별 롤백 후 값 = 변경 전 값). F-14는 휴지통 이동이며 앱 롤백 없음(`RollbackKind.None`) | `ModuleRoundTripTests` 상속 클래스 `Win10ReadinessRoundTripTests`·`DiskOptimizeRoundTripTests`·`PowerRoundTripTests`·`VisualEffectsRoundTripTests`·`GameModeRoundTripTests`(모두 예정), 실제 레지스트리·SPI 왕복은 사람 확인 C-3 | 자동 + 사람 |
| ③ | 백신 탐지 0건 | 본인 PC에서 `build.ps1` 산출물을 Microsoft Defender로 검사해 탐지 0건. V3·알약·VirusTotal·사전 신고는 범위 밖 | 사람 확인 A-5(기존), C-6 | 사람 |
| ④ | 예약 실행 상주 0개, 작업 집합 ≤ 50MB | (a) 로그온 후 `Nimbus.*` 상주 프로세스 0개, (b) 예약 정리기 실행 중 최대 작업 집합 ≤ 50MB(NFR-P6) | `ScheduledNoResidentProcessTests`(예정, 작업 스케줄러 등록 정의에 상주 트리거·서비스 없음), `build/measure-scheduled.ps1`(기존 스크립트를 M2 지표 출력으로 확장), 로그온 후 10분 프로세스 목록은 사람 확인 C-4 | 자동 + 사람 |
| ⑤ | 킬 스위치·규칙 철회 훈련 1회 | 로컬 안전 스위치 훈련 1회: 스위치로 F-03을 끄면 새 적용이 막히고 이미 적용한 변경의 롤백은 가능, 철회한 규칙 항목은 `Skipped(revoked)`, 서명이 틀린 파일은 무시하고 마지막 정상 상태 유지, 해제하면 복귀. 훈련 기록을 M2 보고서에 남김 | `LocalSafetySwitchTests`(예정), `RuleRevocationTests`(예정), 훈련 절차는 사람 확인 C-5 | 자동 + 사람 |
| ⑥ | NFR-A1~A7 통과, ko/en 100% | (a) ko/en 리소스 키 일치 100%, 하드코딩 문자열 0건, 금지 표현 0건, 자동화 이름 누락 0건(S-12·S-14·S-15·S-16 포함). (b) 내레이터 낭독, 고대비, 배율 100~225% | `UiStaticCheckTests`(기존, 화면 추가분 검사 포함), 사람 확인 A-1(기존)·C-7 | 자동 + 사람 |
| ⑦ | (신규) NFR-P2 대용량 탐색 | 사용자 프로필 30만 파일 기준 총 60초 이하, **첫 결과 5초 이내**, 탐색 중 개인 작업 집합 300MB 이하(NFR-P5) | `LargeFileScanTests`(예정)의 30만 개 합성 파일 시스템 첫 결과 시각 단언(페이크 FS), 실제 NTFS 시간은 `scripts/measure-m2.ps1`(예정) | 자동(대리) + 사람 |
| ⑧ | (신규) 인수 조건 | M2 기능 8개 각각의 feature-spec 인수 조건이 4장 표의 테스트로 추적되고, 사람 확인으로 넘긴 조건에는 체크리스트 항목이 있음 | M2 보고서의 추적표(M1 보고서 2.2절과 같은 형식) | 자동 |
| ⑨ | (신규) 안전 규칙 | F-14에 영구 삭제 API 없음, F-23 `/O /U` 외 인수 생성 불가, F-25에 글꼴 다듬기 상수 없음, F-26 문구에 수치 약속 없음 | `Nimbus.Architecture.Tests`의 `LargeFileNoPermanentDeleteTests`·`DefragArgumentsTests`·`FontSmoothingBannedTests`·`NoFpsPromiseTests`(모두 예정) | 자동 |

기준 PC A가 없으면 성능 항목(④b·⑦)은 개발 PC 값으로 적고 '기준 PC A 아님'을 명시한다(m1-report 5장 방식).

---

## 4. 기능별 설계 결정과 가정

`[가정]`은 구현 작업에서 PoC나 실기로 확정할 사항이다.

### 4.1 F-14 대용량 파일 탐색

- **영구 삭제 확인 가로채기 `[가정]` PoC**: `IFileOperation`이 휴지통으로 못 보내고 '영구 삭제' 확인이 필요해지는 경우(휴지통 용량 초과·네트워크 드라이브) 항상 취소로 응답해야 한다. modules.md 3.6.3절은 `IFileOperationProgressSink::PreDeleteItem`에서 `TSF_DELETE_RECYCLE_IF_POSSIBLE` 플래그를 검사해 `E_ABORT`를 돌려주는 방법을 쓰되 PoC로 확정하도록 했다. 구현 작업의 첫 단계로 이 PoC를 하고, 막히면 대체안으로 **휴지통을 쓸 수 없는 볼륨(고정 드라이브가 아니거나 `NukeOnDelete=1`)은 버튼 자체를 비활성**하고 `FOF_WANTNUKEWARNING` 대화 상자가 뜨는 크기 초과 경우는 '탐색기에서 직접 처리' 안내로 대신한다. 어느 쪽이든 영구 삭제로 대체하지 않는다.
- 코드에 `FileDispositionInfo`·`DeleteFile` 호출 금지(분석기 규칙, 4.9절의 `LargeFileNoPermanentDeleteTests`).
- 점진 결과: 500ms마다 부분 결과 전송, 첫 결과 5초 안. 결과는 메모리에만 두고 디스크에 쓰지 않는다. 트리맵은 보조, 표가 주(S-15).
- 온라인 전용(`RECALL_ON_DATA_ACCESS`·`OFFLINE`·`RECALL_ON_OPEN`)은 로컬 용량에서 제외하고 동작 대상이 아니다(다운로드 유발 방지).
- 롤백은 앱 안에 없다(`RollbackKind.None`). '휴지통 열기'와, 화면을 떠나기 전 메모리 목록으로 '방금 옮긴 파일 되돌리기'만 제공한다.

### 4.2 F-17 Windows 10 전용

- `Win10ReadinessModule`은 Windows 10(빌드 < 22000)에서만 활성이다. 개발 PC가 Windows 11(10.0.26300)이므로 **자동 테스트는 `FakeOsVersion`·페이크 TPM·보안 부팅·CPU·RAM 값으로 모든 분기를 검증**하고, 실제 Windows 10 22H2에서의 표시·판정은 사람 확인 C-1(VM)로 넘긴다.
- Windows 11에서는 카드가 표시되지 않고 모듈이 비활성임을 `Win10ReadinessModuleTests`(예정)가 확인한다.
- 지원 종료 일자 문구(2025-10-14 지원 종료, 소비자 ESU 2026-10-13 종료)는 feature-spec 2.8절 기준이며 정의 파일 `health-thresholds.osSupport`로 둔다. 출시 전 최신 정책으로 다시 확인한다.
- CPU 지원 목록은 정의 파일 `cpu-support`로 둔다. **웹 확인(2026-12-13)**: Microsoft Learn 'Windows Processor Requirements'(<https://learn.microsoft.com/en-us/windows-hardware/design/minimum/windows-processor-requirements>, 페이지 갱신 2026-10-27, 확인 2026-12-13)는 OEM용 사양 문서이며 Windows 11 클라이언트용 CPU 목록 표를 직접 싣지 않고, 소비자는 PC 상태 검사(PC Health Check) 앱을 쓰라고 안내한다. 따라서 목록 원본 위치는 구현 작업에서 다시 확인해야 하고(`[확인 필요]`), 목록에 없는 CPU는 feature-spec 예외 표대로 '목록 업데이트 필요 — PC 상태 검사 앱으로 확인하세요'로 처리한다. 판정이 불확실하면 '충족'으로 단정하지 않는다.
- 위험 설정 원상 복구(`wuauserv` 시작 유형·Defender 정책)는 '켜는 방향'만 허용하고 사용자 확인 후에만 실행, 복원 지점 시도, 변경 이력 기록. 관리되는 PC에서는 점검하지 않는다(C8).

### 4.3 F-19 라이선스 분기와 서명 검증

- F-29가 골격(항상 Pro)이므로 **`ILicenseProvider` 상태로 분기하는 코드와 테스트만** 만든다. Pro: 예약 작업 활성. 만료·Free(테스트 페이크 값): 예약 작업을 **삭제하지 않고 비활성화**하고 다음 실행 때 1회 '예약 정리가 일시 중지됐습니다'를 안내한다. 실제 앱(`LocalLicenseProvider`)은 항상 Pro이므로 이 경로는 페이크 공급자로만 실행된다. `LicensingNoNetworkTests`(기존)를 깨지 않는다.
- Free 사용자용 업셀 인포바·가격 문구·결제 화면은 만들지 않는다(UX-6, M1 결정).
- '서명 검증 실패'는 `IBinaryTrustVerifier.VerifyFile(path, TrustPurpose.ScheduledCleaner)` 실패(`HashMismatch`, `NotInAllowlist`, `AclNotAdminOnly` 등)로 해석한다. 예약 실행은 UI 없이 시작하므로 확인 시점이 둘이다. ① 등록 시: UI가 W-1~W-3를 통과시킨 뒤 `RegisterScheduledCleanup`으로 등록한다. ② 실행 시 `[가정]`: 정리기가 시작 직후 자기 이미지 경로·해시를 `trust-manifest.json`과 대조하고, 실패하면 정리 없이 종료하며 `%ProgramData%\Nimbus\logs\`에 사유를 남긴다. 변조된 정리기는 자기 검증을 건너뛸 수 있으므로 ②는 실수·구버전 방지용이고, 실제 방어는 설치 폴더 ACL(W-2)과 앱 실행 시 UI의 재확인(①과 같은 검사)이다. 이 한계는 구현 작업에서 문서에 적는다. 실패하면 다음 앱 실행 때 '예약 정리를 실행하지 못했습니다(파일 무결성)'를 안내한다.
- 예약 대상은 `ScanItem.Risk == Low`이고 규칙 `schedulable == true`인 삭제형만(modules.md 3.1.8). 설정 변경형 모듈은 데이터 구조상 선택 불가.
- 실행 우선순위 Below Normal·I/O 낮음, 30분 제한, 조건(전원·유휴·전체 화면)은 기본 켬.
- 시스템 범위 항목이 있으면 '가장 높은 권한' 작업 등록으로 UAC 1회(사람 확인 C-2).

### 4.4 F-23·F-24·F-25·F-26 성능 설정

- **F-23**: 자체 조각 모음 엔진 없음. `defrag <볼륨> /O /U`만 허용(다른 인수·`/D` 금지). 예약 작업은 `\Microsoft\Windows\Defrag\ScheduledDefrag`의 **켜기만** 허용(끄기 거부). Dev Drive(ReFS)는 '대상 아님'. 실제 `defrag` 실행은 자동 테스트에서 하지 않고(페이크 실행기로 인수만 검증) 사람 확인 C-2로 넘긴다.
- **F-24 오버레이 API 실패 시 대체**: `PowerGetEffectiveOverlayScheme`/`PowerSetActiveOverlayScheme`는 비공개 API라 실패할 수 있다(`[가정]`, modules.md 3.8절). 실패하면(예외·반환 코드·미존재 export) **오버레이를 바꾸지 않고 `ms-settings:powersleep` 안내로 대체**하며 이력에 변경을 기록하지 않는다. Modern Standby는 구성표를 만들거나 복제하지 않는다(`AoAc` 판정). S3 기기는 기본 구성표 3개 중 전환(`PowerSetActiveScheme`). 롤백은 이전 활성 GUID·오버레이 복원. 제조사 전원 앱 감지 시 안내.
- **F-25**: 프리셋 3개(기본·균형·성능 우선), 글꼴 다듬기(`SPI_SETFONTSMOOTHING`)는 어떤 프리셋에도 넣지 않고 분석기 규칙으로 상수 사용을 금지, `UserPreferencesMask` 직접 쓰기 금지. 원격 세션이면 안내.
- **F-26**: `HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled`(값 없음 = 켜짐으로 해석). FPS 향상 수치 문구 금지(리소스 검사).
- 네 기능 모두 `ModuleRoundTripTests`를 상속해 Capture→Apply→Verify→Rollback 왕복을 검증한다.

### 4.5 F-27 '하지 않는 이유'

- 레지스트리 정리·메모리 정리·Prefetch 삭제/SysMain 끄기·TCP 트윅 4개를 ko/en 동시에 쓰고, 각 항목에 대체 기능 링크(시작 프로그램·정크 정리 등)를 붙인다. 홈 백그라운드 상세의 링크는 도움말 섹션의 해당 행을 펼친 채 연다.
- S-16이 독립 화면이 아니라는 해석은 ui-ux.md의 가정이다. feature-spec 2.11절의 '도움말 화면' 문구와 어긋나지 않는지 이 계획에서 **통합 해석을 채택**한다.

### 4.6 로컬 안전 스위치와 크래시 루프 안전 모드 (원격 구성 대체)

원격 구성(security-and-release.md 6.2·6.3절)의 안전 규칙은 그대로 가져오고 전달 경로만 로컬로 바꾼다.

| 항목 | 결정 |
|---|---|
| 위치 | `%ProgramData%\Nimbus\safety-switch.json`(관리자만 쓰기 — ADR-001 W-2와 같은 ACL 기준). 일반 사용자 쓰기 가능한 위치는 읽지 않는다 |
| 서명 | 두 가지 중 하나를 허용 `[가정: 구현 작업에서 하나로 확정]`: (a) 관리자 전용 경로에 있는 것으로 충분(ACL이 신뢰 원점), (b) 정의 키(ECDSA P-256)로 서명한 파일. 어느 쪽이든 서명이 틀린 파일은 무시하고 마지막 정상 상태를 유지한다 |
| 내용 | `disabledModules`(모듈 ID), `revokedRules`(규칙 ID), `disableScheduledCleanup`. **끄는 방향만 가능**하고 새 기능을 켜거나 허용 범위를 넓히거나 코드·URL을 실행하는 필드는 없다. 알 수 없는 필드는 거부 |
| `disabledModules` 효과 | Scan·Apply에서 숨기고 새 적용을 막는다. **이미 적용한 변경의 롤백은 막지 않는다** |
| `revokedRules` 효과 | 해당 규칙을 정의에서 무효화. 진행 중 세션에서도 항목 실행 직전에 다시 확인해 철회된 규칙의 남은 항목은 `Skipped(revoked)` |
| 예약 정리기 | 시작 시 파일을 읽어 `disableScheduledCleanup`이면 즉시 종료(네트워크 없음) |
| 만료 | 로컬 파일은 만료로 되돌리지 않는다. 해제는 사용자가 파일을 지우거나 고칠 때만 |
| 크래시 루프 안전 모드 | UI가 시작 후 10초 안에 3회 연속 종료되면 스캔·적용 모듈을 끄고 이력 보기·롤백·설정만 가능하게 시작. 카운터는 `%LocalAppData%\Nimbus\`에 둔다 |

### 4.7 M1 잔여 연결의 주의점

- R-1: 연결 뒤 앱을 직접 띄워 XAML 실행 오류(m1-report 4장 `Run` 바인딩 충돌 같은 것)가 없는지는 R-3 연기 검사가 잡는다. 따라서 **R-3을 R-1보다 먼저** 한다.
- R-2: COM 호출 경계를 인터페이스 뒤에 두어 페이크로 테스트하고, 설치·업그레이드 메서드를 참조하지 않는다(`AppUpdateReadOnlyTests`).
- 모듈을 레지스트리에 등록하는 방식(`IModuleOrchestrator` 구성)은 M2의 새 모듈(Storage·Performance·Win10Readiness)이 같은 레지스트리에 올라가도록 만든다.

### 4.8 공통 원칙

- 새 모듈 문구는 ko/en 리소스에 동시에 추가하고 공포 유도·수치 약속 표현을 쓰지 않는다(P4, N14).
- 관리되는 PC(F-22)에서는 정책·서비스·업데이트 관련 변경 항목을 선택 불가로 한다.
- 시스템 범위 변경(F-17 복원, F-23)은 복원 지점 시도(F-21) 후 진행한다.

### 4.9 기능별 인수 조건 ↔ 근거 테스트(예정 이름)

| 기능 | 근거 테스트(예정) |
|---|---|
| F-14 | `LargeFileScanTests`(상위 N·재분석 지점·온라인 전용·시스템 폴더 묶음·첫 결과 5초), `LargeFileRecycleTests`(휴지통 이동·영구 삭제 대체 없음), `LargeFilesViewModelTests`(표 보기·정리 목록), 아키텍처 `LargeFileNoPermanentDeleteTests` |
| F-17 | `Win10ReadinessModuleTests`(Win11에서 비활성, 항목별 판정, 관리되는 PC), `Win10ReadinessRoundTripTests`, `RiskySettingRestoreTests`(켜는 방향만) |
| F-19 | `ScheduledCleanupTests`(대상 위험도 제한·조건·30분 제한), `ScheduledLicenseGatingTests`(만료 시 비활성화·삭제 아님·1회 안내), `ScheduledTrustTests`(해시 실패 시 미실행), `ScheduledNoResidentProcessTests`, `SchedulerSettingsViewModelTests` |
| F-23 | `DiskOptimizeModuleTests`(SSD 표기·`/O /U`만), `DiskOptimizeRoundTripTests`, 아키텍처 `DefragArgumentsTests` |
| F-24 | `PowerModuleTests`(Modern Standby 구성표 미생성, 오버레이 실패 시 설정 앱 안내), `PowerRoundTripTests` |
| F-25 | `VisualEffectsModuleTests`(글꼴 다듬기 미포함), `VisualEffectsRoundTripTests`, 아키텍처 `FontSmoothingBannedTests` |
| F-26 | `GameModeModuleTests`, `GameModeRoundTripTests`, 아키텍처 `NoFpsPromiseTests` |
| F-27 | 기존 `UiStaticCheckTests`(ko/en 키 일치)에 F-27 4개 항목 키·링크 검사 추가(`WhyNotContentTests` 예정) |

---

## 5. 작업 순서와 의존 관계

### 5.1 단계

| 단계 | 작업 | 내용 | 선행 |
|---|---|---|---|
| 0 | T0 (이 작업, RO-80) | 계획서·roadmap 링크·색인 | — |
| 1 | T1 | R-3 앱 시작 연기 검사(`build.ps1` smoke 단계) | T0 |
| 1 | T2 | R-2 WinGet COM 읽기 전용 카탈로그 | T0 |
| 2 | T3 | R-1 앱 구성 연결(모듈 레지스트리·실제 서비스) | T1 |
| 2 | T4 | 로컬 안전 스위치·규칙 철회·크래시 루프 안전 모드(4.6절) | T0 |
| 3 | T5 | F-27 '하지 않는 이유' 도움말 콘텐츠(S-16) | T3 |
| 3 | T6 | F-23·F-24·F-25·F-26 성능 모듈과 S-14 | T3 |
| 3 | T7 | F-14 대용량 파일 탐색과 S-15(PoC 먼저) | T3 |
| 3 | T8 | F-17 Win10 준비 점검 | T3 |
| 4 | T9 | F-19 예약 자동 실행(`Nimbus.Scheduled`)과 S-12 | T3, T4 |
| 5 | T10 | M2 접근성·ko/en 확장 검사, 성능 측정 스크립트(`scripts/measure-m2.ps1`) | T5~T9 |
| 6 | T11 | M2 완료 보고서(`docs/reports/m2-report.md`, 추적표·빌드 기록·판정)와 사람 확인 체크리스트(`docs/testing/m2-manual-verification.md`) | T10 |

### 5.2 의존 관계

```mermaid
flowchart LR
    T0["T0 계획서(RO-80)"] --> T1["T1 시작 연기 검사"]
    T0 --> T2["T2 WinGet COM"]
    T0 --> T4["T4 안전 스위치·안전 모드"]
    T1 --> T3["T3 앱 구성 연결"]
    T3 --> T5["T5 F-27"]
    T3 --> T6["T6 F-23~F-26"]
    T3 --> T7["T7 F-14"]
    T3 --> T8["T8 F-17"]
    T3 --> T9["T9 F-19"]
    T4 --> T9
    T2 -.->|"F-16 업데이트 타일"| T3
    T5 --> T10["T10 접근성·성능 측정"]
    T6 --> T10
    T7 --> T10
    T8 --> T10
    T9 --> T10
    T10 --> T11["T11 M2 보고서·체크리스트"]
```

### 5.3 순서 근거와 규칙

- **T1 → T3**: 앱 연결은 XAML 실행 오류를 새로 드러낼 수 있어(m1-report 위험 3) 연기 검사가 먼저 있어야 한다.
- **T4 → T9**: 예약 정리기는 안전 스위치의 `disableScheduledCleanup`을 읽으므로 스위치 형식이 먼저 정해져야 한다.
- **T3 → T5~T9**: M2 모듈은 M1이 연결한 레지스트리에 올라간다. T2는 T3와 병렬로 해도 되지만 T3 끝에서 같은 `App.xaml.cs`를 건드리므로 합치기 충돌을 줄이려면 T2를 먼저 끝낸다.
- T6·T7·T8은 서로 독립이라 병렬로 가능하다. 각각 `App.xaml.cs`의 모듈 등록 줄만 겹치므로 등록을 한 곳(레지스트리 구성 클래스)에 모으는 것을 T3에서 해 둔다.
- **일정 위험 시 이동 순서**(feature-spec 5.1절, roadmap 1.3절): F-26 → F-27·F-25 순으로 M4(v1.x)로 옮길 수 있다. F-08·F-19는 옮기려면 별도 결정(Q-9). 이 계획에서는 일정 압박이 없으므로 옮기지 않는다.
- 각 작업은 완료 시 `build/build.ps1` 전체 통과가 완료 조건이다. 사람 확인 항목은 작업 완료 조건에 넣지 않는다(6장).

---

## 6. 사람 확인으로 넘길 항목

M1 방식대로 체크리스트 문서(T11이 `docs/testing/m2-manual-verification.md`로 만든다)에 절차·기대 결과·기록 칸을 둔다. M1의 A-1~A-5·B-1~B-4가 아직 안 끝났다면 그것을 먼저 수행한다.

| ID | 항목 | 왜 자동으로 안 되는가 | 환경 | 연결된 기준 |
|---|---|---|---|---|
| C-1 | **F-17 Windows 10 실기**: Win10 22H2 VM에서 카드 표시, TPM·보안 부팅·UEFI·CPU·RAM·저장소 판정(TPM 없는 Gen1 VM과 vTPM Gen2 VM 차이), 위험 설정 복원 → 롤백. Win11에서 카드가 안 보임 | 개발 PC가 Windows 11이라 페이크 값으로만 검증 | Win10 22H2 VM 2종, Win11 | 3장 ② |
| C-2 | **F-19·F-23 실기**: 작업 스케줄러에 `\Nimbus\ScheduledCleanup` 등록(UAC 1회), 조건(배터리·유휴·전체 화면)에서 실제 건너뜀, 예약 정리 1회 실행 결과·토스트 1건, 라이선스 만료 페이크에서 '사용 안 함' 전환. 실제 `defrag /O` 실행과 종료 코드 표시, `ScheduledDefrag` 켜기·롤백 | UAC 화면·스케줄러 조건·OS 도구 실행은 페이크가 보지 못함 | 실기 또는 VM(전원 조건은 노트북 실기) | 3장 ④ |
| C-3 | **F-24·F-25·F-26 실기**: S3 기기에서 구성표 전환·롤백, Modern Standby 기기에서 오버레이 전환(오버레이 API 실패 시 `ms-settings:powersleep` 안내로 대체되는지), 시각 효과 프리셋 로그오프 없이 즉시 반영·복원, 게임 모드가 설정 앱과 일치 | 실제 전원 장치·SPI 반영·설정 앱 대조 | Modern Standby 실기, S3 VM, 설정 앱 | 3장 ② |
| C-4 | **상주 프로세스·메모리 실측**: 로그온 후 10분 `Nimbus.*` 프로세스 0개, 예약 정리기 실행 중 작업 집합 ≤ 50MB(`build/measure-scheduled.ps1`), 대용량 탐색 30만 파일 실제 NTFS에서 총 60초·첫 결과 5초, 탐색 중 300MB | 실제 파일 시스템·스케줄러 | 기준 PC A 또는 개발 PC(명시) | 3장 ④·⑦ |
| C-5 | **안전 스위치 훈련 1회와 안전 모드**: 로컬 스위치로 F-03을 끄고 새 적용이 막히는지·롤백은 되는지·해제하면 복귀하는지, 잘못 서명된 파일이 무시되는지, 앱을 3회 연속 강제 종료해 안전 모드로 시작하는지 | 실제 앱 실행·프로세스 종료 | 개발 PC | 3장 ①·⑤ |
| C-6 | **Defender 검사**: M2 산출물(Scheduled·새 모듈 포함) publish 결과를 Microsoft Defender로 검사해 탐지 0건(A-5에 합쳐 수행 가능) | Defender 판정 | 개발 PC | 3장 ③ |
| C-7 | **접근성 실기**: 내레이터로 S-12·S-14·S-15·S-16 낭독(표 보기만으로 대용량 탐색 전 과정 가능, 트리맵 숨김 상태), 고대비, 배율 100~225%·텍스트 200% | 낭독 품질·레이아웃은 자동 검사 밖 | 개발 PC 또는 VM | 3장 ⑥ |
| C-8 | **F-14 실기 정리**: OneDrive 온라인 전용 파일 제외, 휴지통이 꺼진 볼륨·USB에서 버튼 비활성, 휴지통에서 복원, '방금 옮긴 파일 되돌리기' | 실제 OneDrive·휴지통·이동식 드라이브 | 개발 PC + USB | 3장 ⑧ |
| C-9 | **WinGet COM 실기(R-2)**: 실제 COM 조회가 목록을 돌려주는지, COM이 없는 환경에서 대체 안내로 돌아가는지(M1 B-4와 합쳐 수행) | 실제 앱 설치 관리자 | 개발 PC | R-2 |

사람 확인 결과는 T11 보고서 7장 판정에 반영하고, 실패한 항목은 새 작업으로 만든다. 사람 확인을 하지 않은 항목은 보고서에 '미실행'으로 적고 M2를 '완료'가 아니라 '완료 전'으로 판정한다(M1 보고서와 같은 원칙).
