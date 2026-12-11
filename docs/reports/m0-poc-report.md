> **기준 시점: 2026-12-11 (작업 RO-45). 이 보고서는 저장소 문서와 코드를 읽어 정리한 것이다. 이 작업 환경에는 .NET SDK·Inno Setup·VM이 없어 새로 측정하지 않았다. 측정값은 각 근거 문서에 적힌 값만 옮겼고, 값이 없는 항목은 '미측정'으로 두었다.**

# M0 PoC 보고서: PoC 5개 항목 결과와 M0 완료 기준 점검

- 작업: RO-45 (상위: RO-21 M0 기반 구축)
- 근거: [tech-stack.md 8.4절](../design/tech-stack.md)(PoC 5개 항목), [roadmap.md 1.1절](../planning/roadmap.md)(M0 완료 기준 ①~⑥), [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md)(서명 없음 결정)

## 목차

1. [요약](#1-요약)
2. [PoC 1~5 결과 표](#2-poc-15-결과-표)
3. [M0 완료 기준 ①~⑥ 점검](#3-m0-완료-기준-점검)
4. [R1 판정](#4-r1-판정)
5. [남은 위험과 M1 착수 전 할 일](#5-남은-위험과-m1-착수-전-할-일)

---

## 1. 요약

- **실측으로 판정된 것은 PoC 4(예약 정리기 작업 집합) 하나다.** 중앙값 11.97MB로 NFR-P6 목표 50MB를 통과했다.
- PoC 1·2·3·5는 **구현과 측정 절차(스크립트·체크리스트)는 갖췄지만 실행 결과가 비어 있다.** 구현 환경에 .NET SDK·Inno Setup이 없었거나(PoC 1·2), UAC 화면·VM 조작이 사람 몫이기 때문이다(PoC 3·5). 이 항목들은 '미측정'이며 통과로 세지 않는다.
- PoC 3의 자동 테스트(메모리 레지스트리 왕복, C5 저널 장애 주입)는 저장소에 있으나 이 보고서 작성 시점에 실행해 보지 못했다. 실기 왕복(UAC → 파이프 → 변경 → 롤백)도 아직 사람이 확인하지 않았다.
- 완료 기준 ④⑤⑥은 ADR-001('서명 없음 + 해시 신뢰 모델 + Defender 검사')로 **내용이 바뀌었다.** 원문 그대로의 '서명된 빌드'·'V3·알약 검사'는 하지 않으므로 '대체'로 판정한다.
- R1(WPF 유지)은 **잠정 유지**다. 설치 파일 크기와 콜드 스타트가 미측정이라 확정은 PoC 2 실측 뒤에 한다.
- M0 전체 판정: **조건부.** 구현 기반은 갖췄으나 PoC 1·2·3·5의 사람 확인이 끝나기 전에는 'M0 완료'로 선언하지 않는다. 사람이 할 일은 5장에 모았다.

---

## 2. PoC 1~5 결과 표

판정 표기: **통과** / **미통과** / **미측정**(구현·절차는 있으나 실행 값이 없음). 미측정은 통과로 세지 않는다.

| PoC | 목표(tech-stack.md 8.4절) | 측정값 | 판정 | 근거 문서 |
|---|---|---|---|---|
| 1 | WPF 셸 + Fluent 테마 + ko/en 실시간 전환 + 내레이터 읽기 → K7 | 없음. 구현(`src/Nimbus.Ui`, 단위 테스트 `LocalizationTests`)은 있으나 **빌드·테스트·실행을 하지 못한 채** 눈으로만 검토했다. 수동 체크리스트 T1~T6·L1~L5·N1~N6의 결과 칸이 모두 비어 있다 | **미측정** (이유: 작업 환경에 .NET SDK 없음, 내레이터 확인은 사람 몫) | [poc-1-wpf-shell.md](./poc-1-wpf-shell.md) |
| 2 | 자체 포함 설치 파일 크기, 콜드 스타트, 대시보드 메모리 → R1, NFR-P3·P5·P8 | 설치 파일 크기(기준 60MB 이하)·설치 후 디스크(200MB 이하)·콜드 스타트(3초 이하)·웜 스타트(1.5초 이하)·개인 작업 집합(150MB 이하) **모두 비어 있음**. x64·ARM64 모두. 사전 추정은 x64 설치 파일 약 45~55MB(tech-stack.md K3, 추정이며 실측 아님) | **미측정** (이유: 작업 환경에 Inno Setup(ISCC)이 없어 `setup.iss`를 컴파일하지 못했고, 설치·재부팅 직후 측정은 사람 몫. ARM64 실기 장비 없음) | [poc-2-installer.md](./poc-2-installer.md) 3·5절 |
| 3 | Native AOT 상승 작업자 + Named Pipe 인증 + `StartupApproved` 변경·롤백 왕복 → K2, R3, R5 (T13 왕복 결과) | **자동**: 코드·테스트는 있음(`StartupMachineRoundTripTests`, `StartupAppsModuleTests`, 신뢰·파이프 검사). 실행 결과 기록은 없음. **실기(UAC 포함)**: [elevation-manual-check.md](../testing/elevation-manual-check.md) 1~6장 체크박스가 전부 비어 있고 맨 아래 '결과'(통과/실패/보류)도 비어 있음. Win10·Win11 VM 실행 절차와 `tests/System.Tests/Invoke-RoundTrip.ps1`은 준비됨 | **미측정** (이유: UAC 동의 화면·VM 조작은 사람이 해야 하고 이 환경에는 .NET SDK가 없음) | [elevation-manual-check.md](../testing/elevation-manual-check.md), [vm-setup.md](../testing/vm-setup.md), [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md) |
| 4 | Native AOT 예약 정리기 작업 집합 측정 → NFR-P6 (50MB 이하) | **중앙값 11.97MB**(5회: 11.95~11.98). 목표의 약 24%. Native AOT publish 경고 0건, 실행 파일 3.84MB. 환경: Win11 Pro 10.0.26300, i5-1135G7, x64. 단 **정리 모듈 0개인 빈 실행**이라 호스트 기본 비용만 포함 | **통과** (M1에서 정리 모듈이 붙으면 재측정) | [poc-4-scheduled.md](./poc-4-scheduled.md) |
| 5 | (Defender 축소판) 설치 파일·설치된 실행 파일의 Microsoft Defender 검사와 SmartScreen 동작. V3·알약은 서명 없음 결정으로 범위에서 뺌 → R2 | Defender 결과·시그니처 버전·SmartScreen 관찰 표가 모두 비어 있음 | **미측정** (이유: 설치 파일을 아직 만들지 못했고 MOTW·UAC 관찰은 사람 몫) | [poc-2-installer.md](./poc-2-installer.md) 6·7절 |

**항목별 메모**

- PoC 3은 자동 테스트가 메모리 레지스트리로 같은 로직을 확인하지만, UAC·파이프 ACL·부모 종료 시 작업자 종료 같은 OS 동작은 실기가 아니면 확인되지 않는다.
- **O-3(`/DEPENDENTLOADFLAG` 링커 전달)**은 ADR-001이 'M0 PoC에서 그대로 확인'하기로 한 항목이다. RO-52(2026-12-11)에서 `Nimbus.Elevated`·`Nimbus.Scheduled` csproj에 `<LinkerArg Include="/DEPENDENTLOADFLAG:0x800" />`를 추가하고, `build/verify-pe-flags.ps1`(build.ps1 `pe-flags` 단계)이 산출 exe의 Load Config `DependentLoadFlags`가 0x800인지 검사하게 했다. **실행 결과는 6장: win-x64 AOT exe 두 개 모두 0x800 통과**.

---

## 3. M0 완료 기준 ①~⑥ 점검

기준 원문은 [roadmap.md 1.1절](../planning/roadmap.md)이다. 판정: **통과** / **미통과** / **대체**(결정으로 기준 내용이 바뀌어 바뀐 기준으로 판정) / **보류**(근거는 있으나 실행 결과 없음).

| # | 기준(원문 요약) | 판정 | 사유 |
|---|---|---|---|
| ① | PoC 5개 항목 통과 또는 대안 결정 기록(R1 실패 시 WinUI 3 전환 여부 결정) | **미통과(보류)** | 통과로 확인된 것은 PoC 4뿐이다. PoC 1·2·3·5는 2장대로 미측정. 'R1 실패'로 확인된 것도 없어 대안 결정은 아직 필요하지 않고, 4장에 잠정 유지 판단만 적는다. 사람이 PoC 1·2·3·5를 실행하면 닫힌다 |
| ② | 상승 작업자 왕복(UAC → 양방향 인증 파이프 → 변경 → 롤백)이 Win10 22H2·Win11 25H2 VM에서 통과 | **미통과(보류)** | 왕복 코드, 수동 체크리스트, VM 구성 가이드, 시스템 테스트 스크립트는 준비됨. 두 VM에서의 실행 결과는 없다. 개인 환경에 맞춰 VM 행렬은 2대(또는 Windows Sandbox)로 줄였고, Sandbox는 호스트와 같은 OS만 확인할 수 있어 Win10 확인에는 쓸 수 없다([vm-setup.md](../testing/vm-setup.md) 1장) |
| ③ | 저널 장애 주입 테스트에서 기록 실패 시 적용되지 않음(C5) | **보류(코드 있음, 실행 기록 없음)** | `tests/Nimbus.Engine.Tests/TransactionTests.cs`의 `JournalWriteFailure_DoesNotCallApply_C5`가 `FaultingJournal`로 저널 기록 실패 시 `Apply`가 호출되지 않음을 검사한다. 이 작업 환경에서 테스트를 실행하지 못해 통과 사실은 확인하지 못했다. `pwsh build/build.ps1`로 전체 테스트를 돌려 확인한다 |
| ④ | 태그 빌드가 서명·`signtool verify` 통과 | **대체** | ADR-001 결정 1: 배포물에 Authenticode 서명을 하지 않는다. 원격 CI·태그 빌드도 쓰지 않고 로컬 `build/build.ps1`이 대신한다. 바뀐 기준: 빌드 스크립트가 publish 3종과 SHA-256 허용 목록(`trust-manifest.json`)을 만든다. 스크립트 구현은 있으나(RO-42) 이 환경에서 실행하지 못해 **대체 기준의 실행 결과는 미확인**이다 |
| ⑤ | 서명된 PoC 빌드의 Defender·V3·알약 검사 탐지 0건 | **대체** | 서명 없음 결정으로 'Microsoft Defender 수동 검사 + SmartScreen 동작 기록'으로 줄였다(PoC 5 축소판). V3·알약은 범위 밖. 검사 절차와 기록 표는 [poc-2-installer.md](./poc-2-installer.md) 6절에 있고 결과는 비어 있다 → 대체 기준도 아직 미실행 |
| ⑥ | O-1·O-2·O-3 결정 완료 | **대체(O-1·O-2 완료, O-3 미확인)** | O-1(서명 가입 주체)은 개인 사용·서명 없음으로 **해소 불필요로 닫음**, O-2(서명자 신원 확정)는 **해시 허용 목록으로 대체**했다(ADR-001 1·2장). O-3(`/DEPENDENTLOADFLAG`)은 서명과 무관해 ADR이 바꾸지 않았고 M0 PoC에서 확인하기로 했으나 확인 기록이 없다. ⑥ 전체는 O-3 확인 후 닫는다 |

**집계**: 통과 0 · 대체 3(④⑤⑥, 단 ⑥은 O-3 미확인) · 보류 3(①②③). 실행 결과로 확정된 항목이 없다는 점이 M0를 '완료'로 선언하지 못하는 이유다.

> 참고: ④⑤⑥이 '대체'라는 것은 기준을 지우는 것이 아니라 **서명 없는 모델에서 같은 위험(R2·R3)을 막는 검사로 바꾼다**는 뜻이다. 서명을 나중에 붙이는 전환 방법은 [ADR-001 5장](../design/decisions/adr-001-unsigned-trust-model.md)에 있다.

---

## 4. R1 판정

**R1(WPF 유지 여부): 잠정적으로 WPF를 유지하고 WinUI 3 전환은 하지 않는다. 다만 이 판단은 실측이 아니라 사전 추정에 기댄 것이다.** R1의 판정 근거인 설치 파일 크기(NFR-P8 60MB 이하), 콜드 스타트(NFR-P3 3초 이하), 개인 작업 집합(NFR-P5 150MB 이하)이 PoC 2에서 아직 측정되지 않았다. tech-stack.md의 사전 추정(x64 설치 파일 약 45~55MB)은 60MB 안쪽이라 현재까지 WPF를 바꿀 근거는 없다. 두 후보는 뷰모델·도메인 코드를 공유하므로 측정이 실패해도 tech-stack.md 8.3절 R1 대응 순서(① 언어 리소스 제거와 아키텍처별 분리 ② NFR-P8 재협의 ③ 뷰 계층만 WinUI 3 전환)를 그대로 쓸 수 있고 전환 비용은 뷰 계층으로 제한된다. 따라서 `pwsh build/build.ps1 -Installer`와 `build/measure-startup.ps1` 실측을 M1 착수 전 게이트로 두고, 결과가 기준을 넘으면 그때 위 순서로 결정한다.

---

## 5. 남은 위험과 M1 착수 전 할 일

### 5.1 남은 위험

| # | 위험 | 설명 | 관련 |
|---|---|---|---|
| 1 | R1 확정 미뤄짐 | 크기·콜드 스타트·메모리가 미측정이라 WPF 유지가 추정에 기댐 | tech-stack.md R1 |
| 2 | 실기 왕복 미확인 | UAC·파이프 인증·ACL·부모 종료 시 작업자 종료 등 OS 동작은 자동 테스트로 확인되지 않음. Win10 22H2는 아직 한 번도 돌려 보지 않음 | R3, R6, 기준 ② |
| 3 | 서명 없는 배포 수용성 | Defender 오탐·SmartScreen 경고(MOTW가 붙은 파일)는 실제 검사 전에는 알 수 없음. 개인 PC에서만 쓰고 파일을 다른 PC로 옮기지 않으면 영향이 작음 | R2, ADR-001 4장 |
| 4 | O-3 미확인 | DLL 하이재킹 방어 링커 옵션이 AOT 출력에 적용되는지 기록 없음 | ADR-001 O-3 |
| 5 | 단일 PC 측정 | PoC 4 측정이 개발 PC 1대(x64)뿐이다. ARM64는 교차 publish 여부와 실기 모두 미확인, Win10 측정도 없음 | NFR-P6 |
| 6 | 정리 모듈 부재 | PoC 4의 11.97MB는 빈 실행 값이라 실제 열거·삭제 때의 메모리가 빠져 있음 | NFR-P6 |
| 7 | 이 보고서는 코드를 실행해 확인하지 않음 | 테스트 통과 여부(③ 포함)는 코드를 읽은 결과이며 실행 결과가 아님 | — |
| 8 | 문서 정합성 | (RO-46에서 반영 완료) 제품명 자리 표기와 `App.*` 접두사를 Nimbus로 바꾸고, Q-5·Q-6·O-1~O-3과 서명 전제 문구를 고쳤다. 변경 내역은 [README.md 6.1.2절](../README.md) | ADR-001 6장 |

### 5.2 M1 착수 전 할 일

우선순위 순. 모두 사람이 .NET 10 SDK·Inno Setup이 있는 PC에서 한다.

1. `pwsh build/build.ps1`로 빌드·분석·전체 단위 테스트를 한 번 돌리고 결과(특히 `JournalWriteFailure_DoesNotCallApply_C5`)를 ③ 판정에 기록한다. 실패하는 테스트가 있으면 고친다.
2. `dotnet run --project src/Nimbus.Ui`로 [poc-1-wpf-shell.md](./poc-1-wpf-shell.md) 3장 체크리스트를 채운다(내레이터 포함).
3. `winget install JRSoftware.InnoSetup` 후 `pwsh build/build.ps1 -Installer`, 설치, 재부팅, `pwsh build/measure-startup.ps1`로 [poc-2-installer.md](./poc-2-installer.md) 5장 표를 채우고 R1을 확정한다(이 보고서 4장 갱신).
4. [poc-2-installer.md](./poc-2-installer.md) 6장 Defender·SmartScreen 표를 채운다(PoC 5, 기준 ⑤ 대체 검사).
5. [elevation-manual-check.md](../testing/elevation-manual-check.md)를 개발 PC에서 먼저 돌려 결과를 적고, [vm-setup.md](../testing/vm-setup.md)대로 Win10 22H2·Win11 25H2 VM에서 `Invoke-RoundTrip.ps1`을 실행한다(기준 ②, PoC 3).
6. `/DEPENDENTLOADFLAG` 링커 전달을 확인하거나 적용하고 결과를 기록한다(O-3, 기준 ⑥).
7. `pwsh build/build.ps1 -Installer -Arm64` 교차 빌드가 되는지 확인한다(실기 측정은 장비가 있을 때만).
8. 위 결과로 이 보고서의 2·3·4장 '미측정'·'보류'를 갱신하고 M0 완료를 선언한다. 미통과 항목이 남으면 M1에 들어가지 않고 해당 항목의 대안을 먼저 결정한다.

M1(기능 구현·화면 S-01~S-16)은 사용자가 따로 요청하기로 했으므로 이 보고서에서 계획하지 않는다.

---

## 6. 빌드·테스트 실행 기록 (RO-52)

| 날짜 | 명령 | 결과 |
|---|---|---|
| 2026-12-11 | `pwsh build/build.ps1` (.NET SDK 10.0.405, win-x64, Release) | **성공, 종료 코드 0** — restore 25s · build(경고=오류) 123s · test 14s(trx 12개, 479개 중 479 통과·0 실패) · publish 158s · pe-flags 통과 · manifest 성공 |
| 2026-12-11 | `pwsh build/verify-pe-flags.ps1 -Path <exe>` (검사기 자체 동작 확인) | 실행함. 설치된 `pwsh.exe`(DependentLoadFlags 미설정)에서 `0x0`을 읽고 기대값 불일치로 종료 코드 1을 반환 — 파서 동작 확인. AOT exe 대상 검사는 미실행 |

### O-3(`/DEPENDENTLOADFLAG`) 결과

- **적용(코드)**: `src/Nimbus.Elevated`, `src/Nimbus.Scheduled`의 csproj에 `LinkerArg`로 `/DEPENDENTLOADFLAG:0x800` 추가(2026-12-11). Native AOT는 `LinkerArg` 항목을 링커에 전달한다.
- **자동 검사**: `build/verify-pe-flags.ps1`이 publish 산출 exe의 PE Load Config(`DependentLoadFlags`, x64 오프셋 0x4E)를 읽어 0x800이 아니면 종료 코드 1. `build.ps1`의 publish 직후 `pe-flags` 단계에서 자동 실행한다.
- **실측 결과**: **통과(2026-12-11)** — `Nimbus.Elevated.exe`·`Nimbus.Scheduled.exe`(win-x64 AOT) 모두 `DependentLoadFlags=0x800`. `LinkerArg` 전달이 확인되었다. ARM64 산출물은 검사하지 않았다.
