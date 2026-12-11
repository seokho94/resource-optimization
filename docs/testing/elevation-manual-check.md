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

## 결과

- 통과 / 실패 / 보류:
- 비고(실패 시 로그 위치·재현 절차):
