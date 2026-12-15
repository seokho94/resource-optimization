# 로컬 안전 스위치 훈련 절차 (RO-97)

설계 근거: [security-and-release.md](../design/security-and-release.md) 6.2·6.3절의 원격 구성 킬 스위치·규칙 철회를, 서버가 없는 개인용(ADR-001)에 맞게 로컬 파일로 옮긴 것이다.
목표: 문제 규칙 하나를 **2시간 안에** 멈추고(SEV1 목표 시간), 앱·예약 정리기에 반영된 것을 확인한 뒤 해제한다.

## 1. 파일 형식

경로: `%ProgramData%\Nimbus\safety.json` (관리자 전용 쓰기 ACL. 그렇지 않은 파일은 무시되며 예약 정리기는 실행하지 않는다.)

```json
{
  "schemaVersion": 1,
  "sequence": 2,
  "issuedAt": "2026-12-10T03:00:00Z",
  "expiresAt": "2026-12-17T03:00:00Z",
  "disabledModules": [ { "moduleId": "F-03", "reason": "KB-2026-003" } ],
  "revokedRules": [ { "definition": "cleanup-rules", "ruleId": "browser.chrome.cache", "reason": "INC-2026-012" } ]
}
```

| 규칙 | 동작 |
|---|---|
| 끄는 방향만 | 켜기·허용 확대·URL·실행 필드가 없다. 알 수 없는 필드가 있으면 파일 전체를 거부한다 |
| `sequence` | 이미 받아들인 값보다 작으면 거부하고 이전 상태를 유지한다(최고 기록은 `safety-highwater.json`). **해제는 더 큰 sequence의 파일로만** 한다 |
| 손상·거부 | 이전에 읽은 정상 상태를 유지한다. 이전 상태가 없는데 파일이 있고 읽을 수 없으면 '읽을 수 없음'이다 |
| 파일 삭제 | 이미 적용된 스위치를 풀지 않는다(실행 중인 프로세스). 해제하려면 빈 목록과 더 큰 sequence의 파일을 쓴다 |
| `expiresAt` | 만료되어도 끈 항목은 계속 적용한다(끈 것을 만료로 다시 켜지 않음) |
| 서명된 정의 파일 배포 | 이번 범위에서는 로컬 파일만 지원한다. 같은 스키마를 Nimbus.Definitions 로더(서명·최고 버전 기록)로 싣는 것은 후속 작업이다 |

## 2. 적용 지점

| 위치 | 시점 | 동작 |
|---|---|---|
| UI 오케스트레이터 | 스캔 시작, 모듈 적용 직전 | 꺼진 모듈은 스캔하지 않고 목록에 '일시 중지됨'으로 표시. 철회된 규칙 항목은 스캔 결과·적용에서 제외. 진행 중 세션은 남은 모듈·항목만 건너뜀 |
| 상승 작업자 | ApplyBatch 수신 | 꺼진 모듈이나 철회된 규칙 항목이 있으면 배치 전체를 `PolicyViolation`으로 거부 |
| 예약 정리기 | 실행 시작, 모듈마다 | `safety.json`을 읽을 수 없으면 실행하지 않음(결과 `SafetyUnavailable`, 이력 화면에 '안전 스위치로 중지됨'). 꺼진 모듈·철회 규칙은 제외 |

롤백은 막지 않는다. 이미 적용한 변경의 되돌리기는 계속 쓸 수 있다.

## 3. 훈련 절차 (규칙 1개 철회 → 반영 확인 → 해제)

사전 준비: 관리자 PowerShell. 규칙 ID는 정리 화면의 항목 또는 `data/definitions/cleanup-rules.json`의 `id`에서 고른다(예: `browser.chrome.cache`).

1. **시작 시각 기록** (아래 기록 표).
2. **철회 파일 작성** (관리자 전용 ACL로 만든다):
   ```powershell
   $dir = Join-Path $env:ProgramData 'Nimbus'
   New-Item -ItemType Directory -Force $dir | Out-Null
   $json = '{"schemaVersion":1,"sequence":1,"issuedAt":"<UTC 지금>","expiresAt":"<UTC 7일 뒤>","disabledModules":[],"revokedRules":[{"definition":"cleanup-rules","ruleId":"browser.chrome.cache","reason":"DRILL"}]}'
   Set-Content -Path (Join-Path $dir 'safety.json') -Value $json -Encoding utf8
   icacls (Join-Path $dir 'safety.json') /inheritance:r /grant:r 'SYSTEM:(F)' 'BUILTIN\Administrators:(F)' 'BUILTIN\Users:(R)'
   ```
   `%ProgramData%\Nimbus` 폴더도 일반 사용자 쓰기가 없어야 한다(상속된 `Users` 쓰기 권한이 있으면 파일이 무시된다).
3. **앱 확인**: Nimbus를 새로 실행하거나 스캔을 다시 한다 → 정리 화면·스캔 결과에서 해당 규칙 항목이 보이지 않는다. 모듈을 끈 경우(`disabledModules`)에는 목록에 '일시 중지됨'이 보인다.
4. **예약 정리기 확인**: 작업 스케줄러에서 `\Nimbus\ScheduledCleanup`을 수동 실행하고 이력에서 철회한 규칙 항목이 정리되지 않았는지 확인한다.
5. **읽기 실패 확인(선택)**: `safety.json`을 일부러 깨뜨려(예: 내용을 `garbage`로) 예약 정리기를 실행하면 정리하지 않고 이력 화면에 '안전 스위치로 중지됨'이 보여야 한다. 확인 뒤 3단계 파일로 되돌린다.
6. **해제**: 더 큰 sequence의 빈 파일로 교체한다.
   ```powershell
   $json = '{"schemaVersion":1,"sequence":2,"issuedAt":"<UTC 지금>","expiresAt":"<UTC 7일 뒤>","disabledModules":[],"revokedRules":[]}'
   Set-Content -Path (Join-Path $env:ProgramData 'Nimbus\safety.json') -Value $json -Encoding utf8
   ```
   앱에서 다시 스캔해 규칙 항목이 돌아왔는지, 예약 정리기가 다시 실행되는지 확인한다.
7. **종료 시각 기록**. 시작부터 해제 확인까지가 2시간 이내여야 한다(철회 반영까지는 보통 수 분).

## 4. 크래시 루프 안전 모드 확인

1. `%LocalAppData%\Nimbus\startup-log.json`에 안정·정상 종료 표시가 없는 시작 기록 3건을 10분 안에 만든다(앱을 시작 후 10초 안에 작업 관리자에서 강제 종료하는 것을 3회 반복).
2. 4번째 실행에서 상단 인포바에 안전 모드 안내가 보이고, 스캔 [적용]·정리 [정리]가 꺼져 있으며 변경 이력·롤백은 쓸 수 있다.
3. 10초 넘게 켜 두거나 정상 종료하면 다음 실행은 일반 모드다.

## 5. 리허설 기록

| 회차 | 날짜 | 담당 | 철회한 규칙 ID | 시작 시각 | 앱 반영 확인 | 예약 정리기 반영 확인 | 해제 확인 | 소요 시간 | 2시간 목표 충족 | 비고 |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | | | | | | | | | | |
| 2 | | | | | | | | | | |

자동 테스트로 확인되는 부분(규칙 제외·모듈 제외·손상 시 이전 상태 유지·읽기 실패 시 예약 정리 중단·3회 비정상 종료 후 안전 모드)은 `SafetySwitchStoreTests`, `ScheduledCleanerTests`, `ModuleOrchestratorTests`, `CleanupModuleTests`, `CommandDispatcherTests`, `SafeModeTests`에 있다. 위 표는 실기(관리자 ACL·작업 스케줄러) 확인용이다.
