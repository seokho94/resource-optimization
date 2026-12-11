# PoC 4 — Nimbus.Scheduled 최소 AOT 호스트 작업 집합 측정 (NFR-P6)

- 근거: tech-stack.md 8.4절 4번, feature-spec NFR-P6(예약 실행 정리 프로세스 최대 작업 집합 **50MB 이하**)
- 측정일: 2026-12-11
- 재현: `build/measure-scheduled.ps1 -Publish` (publish 후 5회 실행, 중앙값 산출)

## 대상

`src/Nimbus.Scheduled`(.NET 10 Native AOT 콘솔)의 최소 호스트. 동작은 다음과 같다.

1. `scheduler.json` 읽기(없으면 기본값)
2. `ModuleRegistry.Create(HostKind.Scheduled, …)`로 Scheduled 허용 모듈만 필터링
3. 빈 실행(M0에는 Schedulable 모듈이 없어 실행 대상 0건)
4. 사용자 범위 `HistoryStore`에 세션 레코드(`trigger=scheduled`) 저장 후 종료

작업 스케줄러 등록(`\Nimbus\ScheduledCleanup`)은 M1이며 여기서는 수동 실행만 한다. 모듈이 0개이므로 아래 값은 **호스트 기본 비용(런타임·JSON·파일 I/O)** 이다. 실제 정리 모듈이 붙으면 다시 측정해야 한다.

## 빌드

`dotnet publish src/Nimbus.Scheduled -c Release -r win-x64` — **경고 0건, 성공**(`TreatWarningsAsErrors`, `IsAotCompatible`). 실행 파일 크기 3.84 MB.

## 측정 환경

| 항목 | 값 |
|---|---|
| OS | Microsoft Windows 11 Pro 10.0.26300 |
| CPU | 11th Gen Intel Core i5-1135G7 @ 2.40GHz |
| RAM | 31.7 GB |
| 아키텍처 | x64 (win-x64, Release, Native AOT) |
| SDK | .NET SDK 10.0.100 |
| 측정 방법 | 프로세스 종료 직후 핸들로 `GetProcessMemoryInfo`의 `PeakWorkingSetSize`(= `Process.PeakWorkingSet64`) 조회. 이력·설정은 임시 폴더 사용 |

## 결과 (작업 집합 최대값, MB)

| 회차 | PeakWorkingSet64 |
|---|---|
| 1 | 11.97 |
| 2 | 11.95 |
| 3 | 11.98 |
| 4 | 11.98 |
| 5 | 11.96 |
| **중앙값** | **11.97** |
| 최소 / 최대 | 11.95 / 11.98 |

## NFR-P6 판정

| 목표 | 측정 중앙값 | 판정 |
|---|---|---|
| 최대 작업 집합 ≤ 50 MB | 11.97 MB (목표의 약 24%) | **통과** |

여유가 약 38 MB이므로 M1에서 삭제형 정리 모듈과 규칙 정의 로더가 붙어도 목표 안에 들 가능성이 높다. 다만 이 측정은 빈 실행이라 큰 폴더를 열거하는 실제 정리 작업의 메모리는 포함하지 않는다.

## 실패 시 대안 (현재는 통과, 모듈 추가 후 초과할 경우의 계획)

1. 열거를 스트리밍으로 바꾸고 `List` 누적을 피한다(`EnumerateFileSystemEntries`, 배치 크기 제한).
2. 정의·규칙 JSON을 소스 생성 컨텍스트로만 읽고 전체 문자열 복제를 줄인다. 필요하면 `ServerGarbageCollector=false`, `ConcurrentGarbageCollection=false`, `TieredCompilation` 설정과 `GCHeapHardLimit`를 조정한다.
3. 사용하지 않는 어셈블리 참조(Ipc 등)를 Scheduled에서 제거해 이미지 크기를 줄인다.
4. 그래도 초과하면 정리 대상을 나눠 작업 스케줄러가 두 번 실행하게 하거나(프로세스당 처리량 제한), 열거 부분만 얇은 보조 프로세스로 분리한다.

## 남은 확인

- ARM64: `dotnet publish -r win-arm64` 교차 빌드 여부와 실기 측정은 장비가 있을 때 채운다. (미측정)
- Win10 22H2·Win11 25H2 VM 측정: 사람이 같은 스크립트로 실행해 위 표 형식으로 추가한다. (미측정)
- CPU 우선순위(Below Normal)는 호스트가 설정한다. I/O 우선순위 Low는 M1에서 추가한다.
