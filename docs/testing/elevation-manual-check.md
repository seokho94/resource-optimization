# 상승 작업자(Nimbus.Elevated) 수동 확인 체크리스트

UAC 화면과 프로세스 수명은 자동 테스트로 확인할 수 없어 사람이 확인한다. 설계 근거: architecture.md 3.1·3.2, ADR-001.

## 준비

- [ ] Release 설치 경로 확인: `build\new-trust-manifest.ps1`로 `trust-manifest.json`을 만들고 `Nimbus.Elevated.exe`와 함께 `%ProgramFiles%\Nimbus\`에 복사했다(관리자 전용 쓰기 ACL).
- [ ] 개발 확인(Debug)이면 `dotnet build`로 `artifacts\` 아래에 UI와 작업자를 모두 빌드했다.
- [ ] 로그 위치: `%ProgramData%\Nimbus\logs\elevated-yyyyMMdd.log`

| 항목 | 값 |
|---|---|
| 확인 일시 | |
| 확인자 | |
| OS(빌드) | |
| 구성(Debug/Release) | |
| 계정(관리자/표준 사용자+자격 증명) | |

## 1. UAC 동의

- [ ] 시스템 범위 항목이 있는 적용(또는 `ElevationLauncher.Launch()` 호출)에서 UAC 동의 화면이 **세션당 1회** 뜬다.
- [ ] 동의 화면의 게시자 항목은 "알 수 없음"으로 표시된다(코드 서명 없음, 개인용 배포 가정).
- [ ] [예]를 누르면 `Nimbus.Elevated.exe`가 시작되고 작업 관리자에서 "관리자" 권한으로 표시된다.
- [ ] UI가 파이프에 연결해 `QueryElevatedInfo`가 성공한다.
- [ ] 표준 사용자 계정에서 관리자 자격 증명을 입력해도 연결된다(파이프 ACL이 UI 사용자 SID를 허용).

## 2. UAC 취소

- [ ] UAC 화면에서 [아니요]를 누르면 `ElevationOutcome.UserCancelled`(Win32 오류 1223)이 반환된다.
- [ ] 시스템 범위 항목은 "권한 없음으로 건너뜀"으로 표시되고 사용자 범위 항목은 계속 처리된다.
- [ ] 작업자 프로세스가 남아 있지 않다(작업 관리자에 `Nimbus.Elevated.exe` 없음).
- [ ] 다시 시도하면 새 UAC 화면이 뜬다(이전 파이프 이름·토큰을 재사용하지 않는다).

## 3. 신뢰 검증 실패 시 실행하지 않음

- [ ] Release: `Nimbus.Elevated.exe`를 1바이트 바꾼 뒤 시도하면 UAC 화면이 **뜨지 않고** `TrustFailed(HashMismatch)`가 된다.
- [ ] Release: `trust-manifest.json`에서 항목을 지우면 `TrustFailed(NotInAllowlist)`가 된다.
- [ ] Release: 일반 사용자 쓰기 가능 폴더로 복사한 작업자는 `PathNotAllowed`로 거부된다.

## 4. 부모(UI) 종료 시 작업자 종료

- [ ] UI와 작업자가 연결된 상태에서 UI를 작업 관리자로 강제 종료하면 몇 초 안에 `Nimbus.Elevated.exe`도 사라진다.
- [ ] 로그에 "UI 프로세스가 종료되어 작업자도 종료합니다."가 남는다.
- [ ] UI를 정상 종료(창 닫기)해도 작업자가 남지 않는다.

## 5. 유휴 종료와 일회용 연결

- [ ] 연결 후 요청 없이 60초가 지나면 작업자가 종료된다.
- [ ] UI가 연결하지 않으면 60초 뒤 작업자가 종료된다.
- [ ] 같은 파이프에 두 번째 클라이언트(다른 프로세스)가 연결되지 않는다.

## 6. F-06 시작 프로그램 왕복(UAC → 파이프 → 변경 → 롤백)

`tools\Nimbus.DevCli`로 시스템 범위(HKLM) StartupApproved 변경과 롤백을 실기에서 확인한다. 설계 근거: modules.md 3.2절, architecture.md 4절.
Debug 구성 전용이다(작업자가 빌드 출력 폴더 `artifacts\`의 DevCli를 UI 역할로 받아들인다). 이 절의 모든 값은 이름이 `NimbusDevDummy.`로 시작하는 더미 Run 값이며, 다른 시작 프로그램은 읽지도 바꾸지도 않는다.

### 6.1 준비

1. `dotnet build Nimbus.slnx`로 DevCli와 `Nimbus.Elevated.exe`를 함께 빌드한다(DevCli가 작업자를 같은 빌드에 포함한다).
2. DevCli 실행 파일: `artifacts\bin\Nimbus.DevCli\debug\Nimbus.DevCli.exe` (아래에서는 `devcli`로 줄여 쓴다).
3. **관리자 권한으로 연 터미널**에서 HKLM 더미 값을 만든다. 이름은 매번 새로 정한다.

   ```powershell
   devcli startup seed-machine --name NimbusDevDummy.manual1
   ```

   `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`에 더미 Run 값이, `...\Explorer\StartupApproved\Run`에 사용 상태 값 `06000000AABBCCDD01020304`가 만들어진다(시각 자리를 일부러 비표준 값으로 둔 12바이트).

### 6.2 시스템 범위 왕복

**일반(상승하지 않은) 터미널**에서 실행한다. UAC는 DevCli가 띄운다.

```powershell
devcli startup roundtrip --scope machine --name NimbusDevDummy.manual1
```

- [ ] `[2]` 단계에서 UAC 동의 화면이 1회 뜬다. [예]를 누른다.
- [ ] `[3]` 파이프 연결 후 작업자 PID가 출력되고 `상승 확인 예`가 나온다.
- [ ] `[4]` 변경 성공. 승인 값이 `03000000` + 시각 8바이트로 바뀐다(첫 바이트 홀수 = 사용 안 함).
- [ ] 같은 시점에 작업 관리자 > 시작 앱에서 더미 항목이 "사용 안 함"으로 보이지 않아도 정상이다(파일이 없는 더미라 목록에 안 뜰 수 있다). 판정은 레지스트리 바이트로 한다.
- [ ] `[5]` 롤백 성공. 승인 값이 `06000000AABBCCDD01020304`로 돌아온다.
- [ ] 마지막 줄이 `PASS: 원래 바이트와 같습니다.`이고 종료 코드가 0이다.
- [ ] 작업 관리자에 `Nimbus.Elevated.exe`가 남아 있지 않다(DevCli 종료 후 작업자도 종료).

### 6.3 세션 JSON·저널 확인

`[6]`에 출력된 세션 ID로 **관리자 터미널**에서 확인한다(시스템 범위 이력 폴더는 관리자만 읽을 수 있다).

```powershell
$id = '<출력된 세션 ID>'
Get-ChildItem "$env:ProgramData\Nimbus\history\sessions" -Recurse -Filter "$id.json" | Get-Content
Get-Content "$env:ProgramData\Nimbus\history\journal\$id.jsonl"
```

- [ ] 세션 JSON: `scope`가 `machine`, 항목 1건(`moduleId` `F-06`, `state` `rolledBack`, `requiredPrivilege` `admin`), `before`·`after`에 base64 바이트가 있다.
- [ ] 저널: `sessionStarted` → `prepared` → `applied` → `verified` → `sessionEnded` 순서다.
- [ ] 롤백 세션 JSON(`kind` `rollback`, `rollbackOf`가 위 세션 ID)과 저널(`rolledBack`)이 따로 있다.
- [ ] `%ProgramData%\Nimbus\history` 폴더 ACL이 SYSTEM·Administrators만 허용한다(`icacls`).

### 6.4 UAC 취소·실패 경로

- [ ] 6.2를 다시 실행하고 UAC에서 [아니요]를 누르면 `FAIL: 상승 작업자를 시작하지 못했습니다: UserCancelled ... Win32 1223`이 나오고 종료 코드가 1이다. HKLM 승인 값은 원래대로다.
- [ ] `--name`이 `NimbusDevDummy.`로 시작하지 않으면 시작하기 전에 거부한다.
- [ ] HKLM 더미 Run 값이 없는 이름이면 UAC를 띄우기 전에 `seed-machine`을 먼저 하라는 메시지로 끝난다.

### 6.5 사용자 범위 왕복과 정리

사용자 범위는 UAC 없이 DevCli 프로세스 안에서 처리된다(HKCU 더미 값을 만들고 끝나면 지운다).

```powershell
devcli startup roundtrip --scope user
```

- [ ] `[2]` Verified, `[3]` RolledBack, `PASS`가 출력되고 `[5]`에서 더미 값을 지운다.
- [ ] 출력된 세션 JSON·저널 경로(`%LocalAppData%\Nimbus\history\...`)에 파일이 있다. 확인 후 지워도 된다.

끝나면 **관리자 터미널**에서 HKLM 더미 값을 지운다.

```powershell
devcli startup cleanup-machine --name NimbusDevDummy.manual1
```

- [ ] `HKLM\...\Run`과 `...\StartupApproved\Run`에서 `NimbusDevDummy.*` 값이 남아 있지 않다.

## 7. F-22 관리되는 PC·에디션 감지, F-21 복원 지점

### 7.1 감지 결과 출력(읽기 전용, 일반 권한 터미널)

```powershell
devcli env detect
```

- [ ] `[신호별 조회]`에 도메인 가입·Entra ID 가입·MDM 등록·그룹 정책 이력이 각각 `예`/`아니요`로 나온다.
- [ ] `[판정 결과]`의 `관리되는 PC`가 신호와 맞다. 신호가 하나라도 `예`면 `예`이고 `근거`에 해당 항목(`Domain`, `EntraJoined`, `MdmEnrolled`, `GroupPolicy`)이 나온다.
- [ ] 에디션(`Core`=Home, `Professional`, `Enterprise` 등)과 빌드가 `winver`·설정 앱과 일치한다.
- [ ] 개인 PC(가입·등록 없음)에서는 `관리되는 PC: 아니요`, `근거: None`이다. 회사·학교 계정을 연결한 PC에서는 `MdmEnrolled`나 `EntraJoined`가 나오는지 가능하면 한 번 확인한다.
- [ ] 어느 신호라도 `조회 실패`로 나오면 판정은 `예`이고 `근거`에 `DetectionFailed`가 포함된다(P-6).

### 7.2 복원 지점 정책(관리자 권한 터미널)

```powershell
devcli restore-point check
```

복원 지점을 **실제로 만든다**(설명 `Nimbus DevCli 확인`). 시스템 보호가 켜진 PC에서 실행한다.

- [ ] 처음 실행: `결과 Created`, `순번`이 0이 아니다. 시스템 복원(`rstrui.exe`) 목록에 지점이 보인다.
- [ ] 24시간 안에 다시 실행: `결과 NeedsUserConfirmation`, `건너뜀 사유 FrequencyLimited`, 선택지 `UseRecentRestorePoint, ContinueWithoutRestorePoint, Cancel`. 빈도 제한 레지스트리 값(`SystemRestorePointCreationFrequency`)은 바꾸지 않는다.
- [ ] 시스템 보호를 끈 드라이브(제어판 → 시스템 보호)에서 실행: `NeedsUserConfirmation`, `SystemProtectionDisabled`, 선택지 `EnableSystemProtection, ContinueWithoutRestorePoint, Cancel`. 확인 후 시스템 보호를 원래대로 되돌린다.
- [ ] 일반 권한 터미널에서 실행하면 실패 사유(`Failed`)와 선택지 `ContinueWithoutRestorePoint, Cancel`이 나온다.

> 빈도 제한 판정은 'API 성공 + 순번 0'을 근거로 한다. 이 응답이 Windows 빌드별로 다른지는 위 두 번째 항목 결과로 확인하고, 다르면 결과란에 빌드와 출력 값을 적는다.

## 결과

- 통과 / 실패 / 보류:
- 비고(실패 시 로그 위치·재현 절차):
