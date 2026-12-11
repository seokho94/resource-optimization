# PoC 2·5: Inno Setup 최소 설치 파일 · 크기·콜드 스타트 측정 · Defender 검사

근거: [tech-stack.md 8.4절](../design/tech-stack.md) 2번(R1, NFR-P3·P5·P8)과 5번(R2, 서명 없음 결정에 맞춰 축소). 작업: RO-43.

## 1. 구현 요약

| 항목 | 내용 |
|---|---|
| 설치 스크립트 | `installer/setup.iss` — 컴퓨터 범위(`PrivilegesRequired=admin`), `{autopf}\Nimbus`(=`%ProgramFiles%\Nimbus`), 경로 선택 페이지 없음, 서명 없음 |
| 설치 내용 | 프로그램 파일만. `%LocalAppData%\Nimbus`·`%ProgramData%\Nimbus` 같은 사용자 데이터 폴더는 만들지 않는다 |
| 제거 | 프로그램 파일만 삭제. `%ProgramData%\Nimbus`(이력)가 있으면 삭제 여부를 묻는다(기본 아니요, 무음 제거는 항상 보존) |
| 빌드 | `pwsh build/build.ps1 -Installer` — publish 3종을 `artifacts\stage\<rid>`에 합치고 설치 루트 기준 `trust-manifest.json`을 새로 만들어 함께 설치. ISCC가 없으면 안내 후 이 단계만 건너뜀 |
| 측정 | `build/measure-startup.ps1` |

신뢰 모델상 `Nimbus.Elevated.exe`와 `trust-manifest.json`은 설치 루트(`%ProgramFiles%\Nimbus\`)에 놓이고, 매니페스트의 키는 설치 루트 기준 상대 경로다(`HashAllowlistVerifier`가 읽는 형식). 세 프로젝트의 publish 폴더를 합칠 때 같은 경로에 내용이 다른 파일이 있으면 빌드가 실패한다.

## 2. 검증 상태

- 이 작업 환경에는 Inno Setup(ISCC)이 없어 **설치 파일을 실제로 만들거나 설치하지 못했다.** 스크립트 구문(PowerShell 파서)만 확인했고 `setup.iss`는 컴파일해 보지 못했다. 아래 절차는 사람이 한다.
- 아래 모든 실측 칸은 비어 있다.

## 3. 사용법

```powershell
winget install JRSoftware.InnoSetup           # 1회: ISCC 설치
pwsh build/build.ps1 -Installer               # artifacts\installer\Nimbus-Setup-<버전>-x64.exe
pwsh build/build.ps1 -Installer -Arm64        # (선택) ARM64 설치 파일, 교차 빌드만
# 설치 파일을 실행(관리자 권한 요청) 후:
pwsh build/measure-startup.ps1                # 크기·시작 시간·메모리 표 출력 (-Runs 5 -SettleSeconds 5)
```

측정 요령(기준 PC A, [feature-spec.md](../planning/feature-spec.md) NFR):

1. **크기**: `measure-startup.ps1`이 설치 파일 크기와 스테이징 합계(설치 후 디스크 사용 추정)를 출력한다.
2. **콜드 스타트**: 설치 후 **재부팅 직후 첫 실행**의 1회차 값이 콜드, 이후 값이 웜이다. 스크립트는 프로세스 시작 → 주 창 핸들 확보까지를 잰다. M0에는 대시보드 타일이 없어 ETW '첫 타일 렌더' 대신 근사치다.
3. **메모리**: 창 표시 5초 후 작업 집합과 개인 작업 집합(`Process V2\Working Set - Private` 카운터)을 읽는다. NFR-P5는 개인 작업 집합 기준.

## 4. 설치 확인 체크리스트

| # | 확인 | 결과 | 메모 |
|---|---|---|---|
| I1 | 설치 파일 실행 시 UAC 승격 요청, 설치 폴더가 `C:\Program Files\Nimbus` | | |
| I2 | `Nimbus.Elevated.exe`가 `%ProgramFiles%\Nimbus\` 아래에 있다 | | |
| I3 | `(Get-FileHash 'C:\Program Files\Nimbus\Nimbus.Elevated.exe').Hash`가 같은 폴더 `trust-manifest.json`의 `Nimbus.Elevated.exe` 값과 일치(대소문자 무시) | | |
| I4 | 설치 후 `%LocalAppData%\Nimbus`·`%ProgramData%\Nimbus`가 생기지 않았다 | | |
| I5 | `icacls "C:\Program Files\Nimbus"`에서 Users는 읽기·실행만(쓰기 없음) | | |
| I6 | 제거: 프로그램 폴더 삭제됨, 이력 폴더가 있으면 삭제 여부를 묻는다(아니요 → 보존) | | |
| I7 | 한국어·영어 Windows에서 설치 마법사 언어 | | |

매니페스트 대조 한 줄 예:

```powershell
$m = Get-Content 'C:\Program Files\Nimbus\trust-manifest.json' | ConvertFrom-Json
$m.files.'Nimbus.Elevated.exe' -ieq (Get-FileHash 'C:\Program Files\Nimbus\Nimbus.Elevated.exe').Hash
```

## 5. 측정 결과 (사람이 채움)

측정 환경: 기준 PC A 사양 ______ / OS 빌드 ______ / 일자 ______ / 커밋 ______

| 항목 | 기준(NFR) | x64 실측 | ARM64 실측(장비 있을 때) | 판정 |
|---|---|---|---|---|
| 설치 파일 크기 | 60MB 이하 (P8) | | | |
| 설치 후 디스크 사용 | 200MB 이하 (P8) | | | |
| 콜드 스타트(주 창 표시) | 3초 이하 (P3) | | | |
| 웜 스타트 | 1.5초 이하 (P3) | | | |
| 개인 작업 집합(대시보드) | 150MB 이하 (P5) | | | |

R1 판정(WPF 유지 / 언어 리소스 제거 / NFR-P8 재협의 / WinUI 3 전환): ______

## 6. Defender 검사·SmartScreen (PoC 5 축소판, 사람이 채움)

서명하지 않으므로 V3·알약은 범위에서 뺐다. 설치 파일과 설치된 실행 파일을 Microsoft Defender로 수동 검사한다.

```powershell
$mp = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe"
& $mp -Scan -ScanType 3 -File "<경로>\artifacts\installer\Nimbus-Setup-<버전>-x64.exe"
& $mp -Scan -ScanType 3 -File "C:\Program Files\Nimbus\Nimbus.Elevated.exe"
& $mp -Scan -ScanType 3 -File "C:\Program Files\Nimbus\Nimbus.Ui.exe"
& $mp -Scan -ScanType 3 -File "C:\Program Files\Nimbus\Nimbus.Scheduled.exe"
```

| 대상 | Defender 결과(`found no threats` / 탐지명) | 시그니처 버전·일자 | 비고 |
|---|---|---|---|
| 설치 파일 | | | |
| Nimbus.Ui.exe | | | |
| Nimbus.Elevated.exe (Native AOT) | | | |
| Nimbus.Scheduled.exe (Native AOT) | | | |

SmartScreen 동작(인터넷에서 내려받아 Mark of the Web이 붙은 상태에서 실행, 로컬 빌드는 MOTW 없음):

| 시나리오 | 관찰한 동작 | 우회 방법·메모 |
|---|---|---|
| 빌드한 PC에서 직접 실행(MOTW 없음) | | |
| 다른 PC로 복사(브라우저·메신저 경유, MOTW 있음) | | |
| 설치된 Nimbus.Elevated.exe의 UAC 승격 대화 상자(게시자 '알 수 없음') | | |

## 7. 결론 (사람이 채움)

- NFR-P3·P5·P8 충족 여부와 R1 결정: ______
- 서명 없는 배포의 Defender·SmartScreen 수용 가능 여부: ______
