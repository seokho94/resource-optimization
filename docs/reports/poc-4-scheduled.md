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

## 추가 측정: F-19 실제 정리 실행 (RO-90, 2026-12-14)

빈 실행(위 표)과 달리 정리 모듈(F-02)·HealthSnapshot 수집·세션 저장까지 실제로 돌린 상태의 최대 작업 집합이다.

- 측정 명령: `build\measure-scheduled.ps1 -Publish -Configuration Debug` (기본 5회, 회차마다 샌드박스 TEMP에 16KB짜리 오래된 파일 3000개를 새로 채움)
- 샌드박스: TEMP·TMP·LOCALAPPDATA·APPDATA 환경 변수를 임시 폴더로 돌려 실제 사용자 폴더는 건드리지 않는다(`UserAllowedRoots`가 환경 변수를 우선한다).
- 확인: 같은 조건으로 200개 파일을 수동 실행하면 `outcome=Completed freed=204800`으로 전부 삭제되고 `scheduler-state.json`이 남았다.
- Debug 빌드를 쓰는 이유: Release 빌드는 설치 경로(Program Files) 밖에서 무결성 검사(ADR-001, TrustPurpose.ScheduledCleaner)에 걸려 아무것도 지우지 않고 `IntegrityFailed`로 끝난다. Debug만 빌드 출력 폴더를 허용하고 `--ignore-conditions`로 전원·유휴 검사를 건너뛴다. Debug도 Native AOT 게시본이라 메모리 특성은 같지만 최적화 수준은 다르다.

| 항목 | 값 |
|---|---|
| 실행 파일 | 20.34 MB (Debug AOT) |
| 최대 작업 집합 (5회) | 최소 32.0 / 중앙값 **32.0** / 최대 32.0 MB |
| 환경 | Windows 11 Pro 10.0.26300, i5-1135G7, RAM 31.7GB |

판정: 목표 50MB 이하 → **통과** (목표의 약 64%, 여유 약 18MB). 빈 실행(11.97MB)보다 약 20MB 늘었다. 늘어난 부분은 정리 모듈·정의 로더·HealthSnapshot(이벤트 로그 조회)·세션 JSON 직렬화와 3000개 파일 열거 결과다.

주의:
- 파일이 훨씬 많은 실제 TEMP(수만 개)는 열거 결과를 메모리에 모으므로 더 클 수 있다. 50MB에 가까워지면 위 '실패 시 대안' 1번(스트리밍 열거)을 적용한다.
- Release 빌드 + 설치 경로 실기 측정, Win10 22H2 VM, ARM64는 여전히 미측정이다.
