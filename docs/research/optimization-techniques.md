> **기준 시점: 2026-12 (모델 지식 기준, Windows 빌드별 동작·지원 일정은 재확인 필요)**

# Windows 최적화 기법별 기술 동작·효과·위험도 조사

- 작업: RO-4 (상위: RO-1 PC 최적화 서비스 시장 리서치 및 제품 기획, 선행: RO-3 경쟁 제품 비교)
- 입력 자료: [docs/research/competitors.md](./competitors.md) 3장 기능 매트릭스
- 작성 방식: 데스크 리서치(모델 사전 지식, Microsoft Learn·지원 문서로 알려진 동작 기준, 웹 검색 미사용)
- 대상 OS: Windows 10 22H2, Windows 11 23H2 / 24H2 / 25H2 (x64 기준, ARM64는 3장에서 따로 다룸)

---

## 1. 개요와 평가 기준

### 1.1 목적
- 경쟁 제품들이 공통으로 내세우는 '최적화' 기능이 Windows 10/11에서 **실제로 무엇을 바꾸는지**(API, 경로, 레지스트리, 서비스)를 정리한다.
- 기능마다 **실제 효과, 위험, 되돌릴 수 있는지, 관리자 권한이 필요한지**를 판정해 MVP 범위를 정하는 근거로 쓴다.
- RO-3에서 정한 차별화 방향인 '정직한 진단'과 'Windows 내장 기능 오케스트레이터'를 기술적으로 뒷받침한다.

### 1.2 평가 기준

| 기준 | 등급 | 정의 |
|---|---|---|
| **효과** | 상 | 일반 사용자가 체감하거나 측정할 수 있는 개선이 꾸준히 나타난다(예: 수 GB 확보, 로그온 시간 수 초 단축, 보안 패치 적용) |
| | 중 | 특정 조건(HDD, 저사양, 노트북, 특정 사용 패턴)에서만 의미 있는 개선이 있다 |
| | 하 | 측정할 수는 있지만 체감이 어렵거나, 효과가 일시적이다 |
| | 근거 부족 | 효과를 뒷받침하는 신뢰할 만한 측정·공식 근거가 없거나, 역효과 보고가 더 많다 |
| **위험도** | 상 | 잘못 적용하면 부팅 실패, 업데이트·보안 기능 손상, 데이터 손실이 생길 수 있고 일반 사용자가 원인을 찾기 어렵다 |
| | 중 | 특정 앱·기능이 동작하지 않거나 로그아웃 등 불편이 생길 수 있지만 원인 파악·복구가 비교적 쉽다 |
| | 하 | 잘못 적용해도 영향이 작고 OS가 스스로 복구하거나 다시 만든다 |
| **롤백** | 가능 | 변경 전 상태를 기록해 두면 도구가 정확히 되돌릴 수 있다 |
| | 부분 | 재설치·재다운로드 같은 우회 복구만 가능하거나 일부 상태가 사라진다 |
| | 불가 | 삭제 등 되돌릴 수 없는 작업(복구하려면 백업이 필요) |
| **관리자 권한** | 필요 / 불필요 / 일부 | UAC 상승(elevation)이 필요한지. '일부'는 사용자 범위(HKCU, 본인 프로필)는 불필요하고 시스템 범위(HKLM, C:\Windows)는 필요한 경우 |

### 1.3 경쟁 제품 기능 매트릭스와의 대응

| competitors.md 매트릭스 범주 | 이 문서의 기법 |
|---|---|
| 정크 파일 정리 | 2.1 임시/캐시 파일, 2.2 Windows 업데이트 캐시, 2.3 휴지통, 2.19 Prefetch/SysMain |
| 브라우저 정리 | 2.4 브라우저 캐시 |
| 레지스트리 정리 | 2.5 레지스트리 정리 |
| 시작 프로그램 관리 | 2.6 시작 프로그램 |
| 예약 실행 / 서비스 최적화 | 2.7 예약 작업, 2.8 서비스 |
| 메모리 정리 | 2.9 메모리 정리 |
| 디스크 조각 모음/TRIM | 2.10 디스크 최적화 |
| (성능 모드 계열: Turbo/Economy 모드) | 2.11 전원 계획, 2.12 시각 효과 |
| 프라이버시/텔레메트리 차단 | 2.13 프라이버시/텔레메트리 |
| 소프트웨어 업데이트 | 2.14 앱 업데이트(WinGet) |
| 드라이버 업데이트 | 2.15 드라이버 |
| 프로그램 제거 | 2.16 블로트웨어(AppX) 제거 |
| 게임 모드 | 2.17 게임 모드 / GPU 스케줄링 |
| 네트워크 최적화 | 2.18 네트워크(DNS 캐시 등) |
| 백업/복원 | 2.20 시스템 복원 지점(모든 기법의 안전장치) |

'대용량/중복 파일 탐색'과 '실시간 모니터링'은 OS 설정을 바꾸지 않는 조회 기능이라 위험 평가 대상에서 뺐다. 이 둘은 위험도 '하'로 보고 MVP 기획에서 따로 다룬다.

### 1.4 한계
- 효과 판정은 Microsoft 공식 문서, 널리 알려진 벤치마크·커뮤니티 검증, OS 동작 원리에 근거한 정성 판정이다. **우리 제품 환경에서 직접 측정한 값이 아니다.** MVP 개발 때 부팅 시간(이벤트 로그), 확보 용량, 백그라운드 CPU/메모리를 실측해 보정해야 한다.
- 레지스트리 경로, 정책 이름, 서비스 이름은 Windows 기능 업데이트(연 1회)마다 바뀔 수 있다. 특히 Copilot·Recall·광고 관련 정책은 변화가 잦으므로 구현 직전에 재확인한다.
- 비공개(undocumented) API는 표시해 두었다. 제품에서 쓰면 업데이트 후 깨질 수 있다.

---

## 2. 기법별 상세

### 2.1 임시/캐시 파일 정리

| 항목 | 내용 |
|---|---|
| 동작 원리 | 앱과 OS가 작업 중에 만들고 지우지 않은 임시 파일, 오류 보고서, 로그, 썸네일 캐시 등을 삭제한다. 사용 중(잠긴) 파일은 건너뛴다. |
| API·도구·경로 | 사용자 임시: `%TEMP%`(= `%LOCALAPPDATA%\Temp`) · 시스템 임시: `C:\Windows\Temp` · 오류 보고: `%ProgramData%\Microsoft\Windows\WER\ReportArchive`, `ReportQueue` · 썸네일 캐시: `%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db` · 덤프: `C:\Windows\MEMORY.DMP`, `C:\Windows\Minidump` · 내장 도구: `cleanmgr.exe /sageset:n`, `/sagerun:n`, `/verylowdisk`(레지스트리 `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\VolumeCaches\<핸들러>`의 `StateFlags####` 값으로 항목 선택) · **저장소 센스**(Storage Sense: 설정 > 시스템 > 저장소, 정책 `HKLM\SOFTWARE\Policies\Microsoft\Windows\StorageSense`) · 파일 삭제는 `DeleteFileW` / `SHFileOperation` / `IFileOperation` |
| 효과 | **중** — 저장 공간 확보 효과는 확실하다(보통 수백 MB~수 GB, 오래 정리하지 않은 PC는 더 많음). 다만 **속도 향상 효과는 하**다. 디스크가 거의 가득 찬(여유 10% 미만) 경우에만 체감 성능 개선이 있다. 썸네일 캐시는 지워도 다시 만들어지므로 오히려 탐색기가 잠시 느려진다. |
| 위험도 | **하** — 잠긴 파일은 삭제되지 않고, 대부분 앱이 임시 파일이 없어도 다시 만든다. 단, 설치 프로그램 실행 중 `%TEMP%`를 지우면 설치가 실패할 수 있고, 일부 앱이 `%TEMP%`에 작업 중 문서(자동 저장본)를 두기도 한다. 메모리 덤프는 장애 분석 자료이므로 기본 선택에서 뺀다. |
| 롤백 | **불가** — 삭제는 되돌릴 수 없다. 대신 **경과일 필터**(예: 마지막 수정 24시간~7일 이상)와 **미리보기·항목 선택**으로 위험을 줄인다. |
| 관리자 권한 | **일부** — `%TEMP%`, 썸네일 캐시는 불필요. `C:\Windows\Temp`, WER(시스템), 덤프는 필요. |
| 구현 메모 | 저장소 센스와 cleanmgr 핸들러를 재사용하면 OS가 안전하다고 판단한 범위만 지울 수 있다. 직접 구현할 때는 재분석 지점(reparse point, junction)을 따라가지 않아야 한다(심볼릭 링크를 따라가 다른 폴더를 지우는 사고 방지). |

### 2.2 Windows 업데이트 캐시 정리

| 항목 | 내용 |
|---|---|
| 동작 원리 | (1) 이미 설치된 업데이트의 다운로드 원본, (2) 전송 최적화(Delivery Optimization) 캐시, (3) 구성 요소 저장소(WinSxS)에서 새 버전으로 대체된(superseded) 구성 요소, (4) 기능 업데이트 후 남는 이전 Windows(`Windows.old`)를 지운다. |
| API·도구·경로 | 다운로드 원본: `C:\Windows\SoftwareDistribution\Download`(삭제 전 `wuauserv`, `bits` 서비스 중지 필요) · 전송 최적화: `Delete-DeliveryOptimizationCache` cmdlet(캐시 위치 `C:\Windows\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache`) · WinSxS: `DISM /Online /Cleanup-Image /AnalyzeComponentStore`, `DISM /Online /Cleanup-Image /StartComponentCleanup`(예약 작업 `\Microsoft\Windows\Servicing\StartComponentCleanup`이 같은 일을 함) · 이전 Windows: cleanmgr '이전 Windows 설치' 핸들러, 저장소 센스 · 디스크 정리의 'Windows 업데이트 정리' 핸들러 |
| 효과 | **중** — 업데이트를 오래 쌓은 PC에서 수 GB까지 확보된다. `Windows.old`는 보통 10GB 이상이다. 성능 효과는 없다. |
| 위험도 | **중** — `StartComponentCleanup`은 안전하다(공식 정리 경로). 하지만 **`/ResetBase`를 붙이면 설치된 업데이트를 제거할 수 없게 된다.** `Windows.old`를 지우면 **기능 업데이트 롤백(기본 10일)이 불가능**해진다. `SoftwareDistribution` 폴더 전체를 지우거나 이름을 바꾸면 업데이트 기록(DataStore)이 초기화되고 진행 중인 업데이트가 깨질 수 있다. |
| 롤백 | **불가** — 다운로드 원본과 DO 캐시는 필요하면 다시 받으므로 사실상 무해하지만, `ResetBase`와 `Windows.old` 삭제는 되돌릴 수 없다. |
| 관리자 권한 | **필요** |
| 구현 메모 | `SoftwareDistribution\Download`만 대상으로 하고 `DataStore`는 건드리지 않는다. 업데이트 설치 대기(재부팅 필요) 상태면 정리를 막는다(`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired` 존재 여부로 확인). `ResetBase`와 `Windows.old` 삭제는 **결과를 명시한 별도 확인** 뒤에만 실행한다. Windows 11 24H2 초기에 디스크 정리가 'Windows 업데이트 정리 8.63GB'를 지워도 계속 표시하는 표시 오류가 보고됐으므로, 확보 용량은 정리 전후 실제 여유 공간으로 계산한다. |

### 2.3 휴지통 비우기

| 항목 | 내용 |
|---|---|
| 동작 원리 | 볼륨마다 있는 휴지통 폴더의 파일을 영구 삭제한다. 사용자 SID별 하위 폴더가 따로 있다. |
| API·도구·경로 | `X:\$Recycle.Bin\<SID>\`(`$I*` 메타데이터 + `$R*` 원본) · `SHQueryRecycleBinW`(크기·개수 조회), `SHEmptyRecycleBinW`(비우기, `SHERB_NOCONFIRMATION` 등 플래그) · PowerShell `Clear-RecycleBin` · 저장소 센스 '휴지통에 n일 이상 있는 파일 삭제' |
| 효과 | **중** — 공간 확보는 확실하지만 사용자마다 편차가 크다. 성능 효과는 없다. |
| 위험도 | **중** — 사용자가 복구할 생각으로 남겨 둔 파일이 영구 삭제된다. 기술적 위험은 낮지만 **데이터 손실 위험**이 있어 기본 원클릭 대상에 넣을 때는 주의해야 한다. |
| 롤백 | **불가** |
| 관리자 권한 | **불필요**(본인 휴지통). 다른 사용자의 휴지통은 필요하지만 대상에서 제외한다. |
| 구현 메모 | 원클릭 정리에서는 **'n일 이상 지난 항목만'**(저장소 센스와 같은 방식, `$I` 파일의 삭제 시각 사용)을 기본으로 하고, 전체 비우기는 개수·용량을 보여 준 뒤 확인을 받는다. |

### 2.4 브라우저 캐시 정리

| 항목 | 내용 |
|---|---|
| 동작 원리 | 브라우저가 디스크에 저장한 HTTP 캐시, 스크립트 컴파일 캐시(Code Cache), GPU 셰이더 캐시를 삭제한다. 확장 범위로 쿠키·방문 기록·세션·저장된 비밀번호까지 지울 수 있다. |
| API·도구·경로 | Chrome: `%LOCALAPPDATA%\Google\Chrome\User Data\<프로필>\Cache\Cache_Data`, `Code Cache`, `GPUCache` · Edge: `%LOCALAPPDATA%\Microsoft\Edge\User Data\<프로필>\...`(구조 동일) · Firefox: `%LOCALAPPDATA%\Mozilla\Firefox\Profiles\<프로필>\cache2` · 쿠키(Chromium): `<프로필>\Network\Cookies`(SQLite, 값은 DPAPI/App-Bound 암호화) · 브라우저 실행 여부: 프로세스 목록 또는 프로필 잠금 파일(`lockfile`, Firefox `parent.lock`) |
| 효과 | **하** — 공간은 수백 MB~수 GB 확보되지만 브라우저가 캐시 크기를 스스로 제한하고 곧 다시 채운다. 지운 직후에는 페이지 로딩이 **오히려 느려진다.** 손상된 캐시로 인한 표시 오류 해결용으로는 유효하다. |
| 위험도 | **하**(캐시만) / **중**(쿠키·세션 포함) — 쿠키·세션을 지우면 모든 사이트에서 로그아웃되고 2단계 인증을 다시 해야 한다. 한국 환경에서는 금융·공공 사이트 설정이 초기화되는 불편이 크다. 저장된 비밀번호 삭제는 데이터 손실이다. |
| 롤백 | **불가**(캐시는 자동 재생성되므로 사실상 무해) |
| 관리자 권한 | **불필요** |
| 구현 메모 | 기본값은 **캐시만**, 쿠키·기록은 사용자가 명시적으로 선택할 때만. 브라우저가 실행 중이면 종료를 요청하고 강제 종료는 하지 않는다. Chromium 쿠키 DB를 직접 파싱·수정하지 않는다(암호화 방식 변경이 잦고, 보안 제품이 정보 탈취 행위로 탐지할 수 있음). 브라우저 내장 'Clear browsing data' 안내가 가장 안전하다. |

### 2.5 레지스트리 정리

| 항목 | 내용 |
|---|---|
| 동작 원리 | 존재하지 않는 파일을 가리키는 항목(고아 COM/ActiveX 등록, 파일 확장자 연결, 제거된 프로그램의 Uninstall 키, 공유 DLL 카운터, MRU 목록 등)을 찾아 삭제한다. |
| API·도구·경로 | `RegOpenKeyEx` / `RegEnumKeyEx` / `RegDeleteTree` · 대상 예: `HKCR\CLSID`, `HKCR\.<ext>`, `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall`, `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\SharedDLLs`, `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs` · 백업: `reg export`, `RegSaveKey` |
| 효과 | **근거 부족** — 레지스트리 하이브는 필요한 부분만 메모리에 매핑되고 키 조회는 인덱스 기반이라, 수천 개의 사용되지 않는 키를 지워도 측정 가능한 성능 차이가 없다. **Microsoft는 레지스트리 클리너 사용을 지원하지 않으며 문제가 생기면 OS 재설치가 필요할 수 있다고 공식 안내하고 있다**(Microsoft 지원 문서 'Microsoft support policy for the use of registry cleaning utilities'). |
| 위험도 | **상** — '고아'로 판단한 키가 실제로는 지연 로딩되는 COM 서버, 이동식 드라이브의 앱, 다른 사용자 프로필의 앱일 수 있다. 잘못 지우면 앱 실행 실패, 파일 연결 손상, 드물게 부팅 문제가 생기고 원인을 찾기 어렵다. 경쟁사의 '문제 n,000건 발견' 과장 마케팅의 주 재료이기도 하다(competitors.md 5.3). |
| 롤백 | **부분** — 삭제 전 `.reg` 백업으로 되돌릴 수 있지만, 앱이 이미 상태를 바꿨거나 부팅이 안 되면 복원이 어렵다. |
| 관리자 권한 | **일부** — HKCU는 불필요, HKLM/HKCR(시스템)은 필요. |
| 구현 메모 | 제품에 넣지 않는다. 대신 '레지스트리 정리를 하지 않는 이유'를 설명하는 콘텐츠로 정직한 진단 포지셔닝에 활용한다. 프로그램 제거 후 **해당 프로그램이 남긴 키만** 정리하는 기능은 별개로 검토할 수 있다(근거가 명확하므로). |

### 2.6 시작 프로그램 관리

| 항목 | 내용 |
|---|---|
| 동작 원리 | 로그온할 때 자동 실행되는 프로그램을 끄거나 켠다. 진짜로 삭제하지 않고 **OS가 쓰는 '승인 상태' 플래그**만 바꾸면 작업 관리자·설정 앱과 같은 방식으로 동작하고 되돌릴 수 있다. |
| API·도구·경로 | 실행 키: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, `RunOnce`, `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`, `HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run` · 시작 폴더: `shell:startup`(`%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup`), `shell:common startup`(`%ProgramData%\...\Startup`) · 사용/사용 안 함 상태: `HKCU(HKLM)\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run`, `Run32`, `StartupFolder`(REG_BINARY, 첫 바이트 `02`=사용, `03`=사용 안 함, 뒤 8바이트는 비활성화 시각 FILETIME) · 패키지 앱: AppX 매니페스트의 `StartupTask`, `Windows.ApplicationModel.StartupTask` API(설정 > 앱 > 시작 프로그램에 표시) · 그 밖의 자동 실행 경로: 로그온 트리거 예약 작업(2.7), 서비스(2.8), Winlogon `Userinit`/`Shell`, `AppInit_DLLs` 등(Sysinternals Autoruns가 다루는 범위) · 효과 측정: 이벤트 로그 `Microsoft-Windows-Diagnostics-Performance/Operational` 이벤트 ID 100(부팅 시간), 작업 관리자 '시작 시 영향' |
| 효과 | **상** — 메신저, 클라우드 동기화, 제조사 유틸, 업데이터, 국내 금융·보안 에이전트 등이 쌓인 PC에서 로그온 후 사용 가능해지는 시간과 상주 메모리·CPU가 눈에 띄게 줄어든다. 측정 지표(부팅 이벤트, 상주 프로세스 수)로 전후 비교를 보여 주기도 쉽다. |
| 위험도 | **하** — `StartupApproved` 방식이면 원래 항목이 그대로 남는다. 다만 백신, 입력기(IME), 터치패드·오디오 드라이버 유틸, 클라우드 동기화를 끄면 기능이 빠질 수 있으므로 **필수 항목 표시**가 필요하다. Winlogon·AppInit 같은 시스템 경로는 위험도 상이므로 대상에서 뺀다. |
| 롤백 | **가능** — 플래그를 `02`로 되돌리면 된다. 실행 키 값을 직접 삭제한 경우에는 백업한 값을 다시 써야 한다. |
| 관리자 권한 | **일부** — HKCU·사용자 시작 폴더는 불필요, HKLM·공용 시작 폴더는 필요. |
| 구현 메모 | 실행 키 값을 삭제하지 말고 `StartupApproved`만 쓴다(작업 관리자와 상태가 일치). 앱 서명자·설치 경로·'시작 시 영향'을 보여 주고, 한국 금융·보안 에이전트 같은 알려진 상주 프로그램에 대한 설명 DB를 두면 차별화가 된다(competitors.md 5.2-3). |

### 2.7 예약 작업 관리

| 항목 | 내용 |
|---|---|
| 동작 원리 | Task Scheduler에 등록된 작업(로그온·유휴·주기 트리거)을 사용 안 함으로 바꾼다. 서드파티 업데이터(예: Google/Edge/Adobe 업데이트 작업)가 대표 대상이다. |
| API·도구·경로 | COM `ITaskService` / `IRegisteredTask::put_Enabled` · `schtasks.exe /Change /TN <이름> /DISABLE` · PowerShell `Get-ScheduledTask`, `Disable-ScheduledTask`, `Enable-ScheduledTask`, `Export-ScheduledTask` · 저장 위치: `C:\Windows\System32\Tasks\`(XML), `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Schedule\TaskCache` |
| 효과 | **하** — 대부분 작업은 짧게 실행되고 끝난다. 로그온 트리거 작업은 시작 프로그램과 같은 효과가 있어 '시작 프로그램' 화면에 함께 보여 주면 효과가 **중**까지 올라간다. |
| 위험도 | **중** — 서드파티 업데이터 작업을 끄면 해당 앱이 보안 업데이트를 받지 못한다. `\Microsoft\Windows\` 아래 작업(유지 관리, `Defrag\ScheduledDefrag`, `Servicing\StartComponentCleanup`, `UpdateOrchestrator`, `WindowsUpdate` 등)을 끄면 디스크 최적화, 구성 요소 정리, 업데이트가 멈춘다. 일부는 TrustedInstaller/SYSTEM만 바꿀 수 있게 보호돼 있다. 텔레메트리 관련 작업(`Customer Experience Improvement Program\*`, `Application Experience\Microsoft Compatibility Appraiser`)은 끌 수 있지만 업데이트 후 다시 켜지는 경우가 있다. |
| 롤백 | **가능** — `Enable-ScheduledTask`, 변경 전 XML 내보내기 보관. |
| 관리자 권한 | **일부** — 본인이 만든 작업은 불필요, 시스템·다른 사용자·대부분 서드파티 작업은 필요. |
| 구현 메모 | `\Microsoft\` 폴더 작업은 기본적으로 목록에서 숨기고 변경을 막는다. 업데이터를 끌 때는 '이 앱은 업데이트를 받지 못합니다'를 경고하고, 2.14 WinGet 업데이트로 대체할 수 있음을 안내한다. |

### 2.8 서비스 최적화

| 항목 | 내용 |
|---|---|
| 동작 원리 | Windows 서비스의 시작 유형을 자동 → 수동/사용 안 함으로 바꾸거나 실행 중인 서비스를 중지한다. 게임 부스터류는 게임 실행 중에만 일시 중지한다(competitors.md 2.7 Razer Cortex). |
| API·도구·경로 | Service Control Manager: `OpenSCManager`, `OpenService`, `ChangeServiceConfig`(시작 유형), `ChangeServiceConfig2`(`SERVICE_CONFIG_DELAYED_AUTO_START_INFO`, 트리거 정보), `ControlService`(중지) · `sc.exe config <이름> start= demand|disabled|delayed-auto`, `sc.exe qtriggerinfo` · PowerShell `Get-Service`, `Set-Service -StartupType` · 레지스트리 `HKLM\SYSTEM\CurrentControlSet\Services\<이름>\Start`(0 부팅, 1 시스템, 2 자동, 3 수동, 4 사용 안 함), `DelayedAutostart` |
| 효과 | **하** — Windows 10/11은 이미 다수 서비스를 수동·트리거 시작·지연 자동 시작으로 운영하고, 여러 서비스가 `svchost` 프로세스를 공유한다. 서비스를 꺼서 얻는 메모리는 보통 수십 MB 수준이다. 예외적으로 **서드파티 상주 서비스**(업데이터, 제조사 텔레메트리, 사용하지 않는 주변기기 유틸)는 끌 가치가 있다. |
| 위험도 | **상** — 의존 관계가 복잡하다. Windows Update(`wuauserv`), BITS, 암호화(`CryptSvc`), Windows Search, Defender, 오디오(`Audiosrv`), 네트워크 목록 서비스 등을 끄면 업데이트 실패, 검색·Store·인쇄·Bluetooth 고장 같은 원인 파악이 어려운 문제가 생긴다. `WaaSMedicSvc`처럼 보호된 서비스는 변경이 거부되며, 일부 서비스는 업데이트 때 기본값으로 되돌아간다. '서비스 일괄 비활성화'는 competitors.md 5.3-5의 대표 안티패턴이다. |
| 롤백 | **가능** — 변경 전 시작 유형·지연 여부를 기록해 두면 정확히 복구할 수 있다. 단, 부팅에 필요한 서비스를 끄면 도구 자체를 실행하지 못할 수 있으므로 복원 지점이 필요하다. |
| 관리자 권한 | **필요** |
| 구현 메모 | Microsoft 서비스는 변경 대상에서 제외하고, 서명자가 Microsoft가 아닌 서비스만 다룬다. 시작 유형은 '사용 안 함'보다 **'수동'**을 기본으로 권장한다(필요하면 앱이 다시 시작할 수 있음). 게임 중 일시 중지는 게임 종료 시 반드시 원복하고, 도구가 비정상 종료돼도 원복되도록 상태를 디스크에 기록한다. |

### 2.9 메모리 정리 (RAM 최적화)

| 항목 | 내용 |
|---|---|
| 동작 원리 | (1) 다른 프로세스의 작업 집합(working set)을 강제로 비워 '사용 중 메모리' 수치를 낮추거나, (2) 대기 목록(standby list, 파일 캐시)을 비운다. |
| API·도구·경로 | `EmptyWorkingSet`(psapi), `SetProcessWorkingSetSize(hProcess, (SIZE_T)-1, (SIZE_T)-1)` — 대상 프로세스에 `PROCESS_SET_QUOTA` 권한 필요 · 대기 목록 비우기: `NtSetSystemInformation(SystemMemoryListInformation, MemoryPurgeStandbyList)` — **비공개 API**, `SeProfileSingleProcessPrivilege` 필요(Sysinternals RAMMap 'Empty Standby List'와 같은 동작) · 확인 도구: 작업 관리자, 리소스 모니터, RAMMap |
| 효과 | **근거 부족 / 역효과** — 작업 집합을 비운 페이지는 메모리에서 사라지는 것이 아니라 대기·수정 목록으로 옮겨지고, 프로세스가 다시 쓰면 페이지 폴트로 되돌아온다. 결과적으로 숫자만 좋아지고 앱 전환 시 끊김, 디스크 읽기가 늘어난다. 대기 목록은 SuperFetch/SysMain이 미리 읽어 둔 캐시라 비우면 앱 실행이 느려진다. Windows는 메모리 압박이 생기면 스스로 작업 집합을 줄이고 메모리 압축을 한다. 과거 Windows 10 1903 무렵 일부 게임에서 대기 목록 관련 끊김이 보고돼 ISLC 같은 도구가 유행했지만 일반화할 수 있는 근거는 약하다. |
| 위험도 | **하** — 데이터를 파괴하지 않고 일시적이다. 다만 성능 저하라는 **실질적 부작용**이 있고, 다른 프로세스 메모리를 조작하는 동작은 보안 제품의 행위 탐지에 걸릴 수 있다. |
| 롤백 | **해당 없음** — 상태가 일시적이며 OS가 자동으로 원래대로 되돌린다. |
| 관리자 권한 | **일부** — 같은 사용자의 일반 프로세스는 불필요, 상승된 프로세스·다른 사용자·대기 목록 비우기는 필요. |
| 구현 메모 | 제품에 넣지 않는다. 대신 '메모리를 많이 쓰는 프로세스'를 보여 주고 사용자가 앱을 닫거나 시작 프로그램을 끄도록 유도하는 것이 정직하다. MS PC Manager의 'Boost'도 같은 계열이므로 차별화 설명 소재가 된다. |

### 2.10 디스크 최적화 (조각 모음 / TRIM)

| 항목 | 내용 |
|---|---|
| 동작 원리 | HDD는 파일 조각을 연속 배치(조각 모음)해 탐색 시간을 줄인다. SSD는 삭제된 블록 정보를 컨트롤러에 알리는 TRIM(재트림, retrim)으로 쓰기 성능과 수명을 유지한다. Windows는 매체 종류를 감지해 알맞은 작업을 고른다. |
| API·도구·경로 | `defrag.exe C: /O`(매체에 맞는 최적화), `/L`(재트림), `/D`(전통적 조각 모음), `/A`(분석), `/U /V`(진행·상세) · PowerShell `Optimize-Volume -DriveLetter C -ReTrim` / `-Defrag` / `-Analyze` · 예약 작업 `\Microsoft\Windows\Defrag\ScheduledDefrag`(기본 주 1회) · TRIM 상태: `fsutil behavior query DisableDeleteNotify`(0 = TRIM 사용) · 매체 종류: `Get-PhysicalDisk`의 `MediaType` · COM/WMI: `MSFT_Volume.Optimize`(Storage 관리 API) |
| 효과 | HDD: **중** — 조각이 심한 HDD에서 부팅·파일 열기가 개선된다. SSD: **하** — TRIM은 Windows가 삭제 시 즉시 보내고 주기적으로 재트림도 하므로 추가 효과가 거의 없다. 다만 예약 작업이 꺼져 있거나 TRIM이 비활성인 PC를 찾아 고치는 '점검' 가치는 있다. |
| 위험도 | **하**(OS 도구 사용 시) — Windows는 볼륨 섀도 복사본이 켜진 SSD에서 메타데이터 한계 때문에 드물게 조각 모음을 하지만 이는 의도된 동작이다. 서드파티 '전체 조각 모음'을 SSD에 반복 실행하면 불필요한 쓰기로 수명을 소모하므로 하지 않는다. HDD 조각 모음 도중 전원 차단은 OS 도구가 트랜잭션 방식으로 처리해 데이터 손실 위험이 낮다. |
| 롤백 | **해당 없음**(데이터 배치만 바뀜). 예약 작업 설정 변경은 원복 가능. |
| 관리자 권한 | **필요** |
| 구현 메모 | 직접 조각 모음 엔진을 만들지 않고 `defrag /O` 또는 `Optimize-Volume`을 호출한다. 기능은 '드라이브 상태 점검'(매체 종류, 마지막 최적화 시각, 예약 작업·TRIM 활성 여부)과 '지금 최적화' 버튼으로 충분하다. Windows 11의 Dev Drive(ReFS)는 별도 처리가 필요하므로 대상에서 제외하거나 OS에 맡긴다. |

### 2.11 전원 계획

| 항목 | 내용 |
|---|---|
| 동작 원리 | 전원 구성표(power scheme)를 바꿔 CPU 최소 상태, 코어 파킹, 부스트 정책, 디스크·USB 절전, PCIe 링크 상태 전원 관리 등을 조정한다. Modern Standby(S0) 노트북은 '균형 조정' 하나만 있고 **전원 모드 오버레이**(최고 성능 / 균형 / 최고 전력 효율)로 동작을 바꾼다. |
| API·도구·경로 | `powercfg /list`, `/getactivescheme`, `/setactive <GUID>`, `/duplicatescheme`, `/query`, `/hibernate off`, `/energy`, `/batteryreport` · 기본 GUID: 균형 조정 `381b4222-f694-41f0-9685-ff5bb260df2e`, 고성능 `8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c`, 절전 `a1841308-3541-4fab-bc81-f71556f20b4a`, 최고의 성능(Ultimate) `e9a42b02-d5df-448d-aa00-03f14749eb61`(기본 숨김, `/duplicatescheme`으로 생성) · API: `PowerGetActiveScheme`, `PowerSetActiveScheme`, `PowerReadACValueIndex`/`PowerWriteACValueIndex`(powrprof.dll) · 전원 모드 오버레이: `PowerSetActiveOverlayScheme`(**비공개 API**), 설정 > 시스템 > 전원 및 배터리 · 최대 절전 파일: `C:\hiberfil.sys` |
| 효과 | 데스크톱: **하** — 최신 CPU는 '균형 조정'에서도 부하가 생기면 수 ms 안에 최고 클럭으로 올라가므로 체감 차이가 작다. 일부 지연 민감 작업(게임 프레임타임, 오디오)에서 고성능이 약간 유리하다. 노트북: **중** — 전원 모드에 따라 성능·발열·배터리 시간이 확실히 달라진다(트레이드오프). `powercfg /h off`는 메모리 크기의 약 40% 수준의 디스크 공간을 확보한다. |
| 위험도 | **하** — 노트북에서 고성능을 고정하면 배터리 시간·발열이 나빠진다. 최대 절전을 끄면 **빠른 시작(Fast Startup)도 함께 꺼지고** 노트북의 최대 절전 동작이 사라진다. 제조사 전원 관리 앱(Lenovo Vantage, Armoury Crate 등)과 충돌할 수 있다. |
| 롤백 | **가능** — 이전 활성 GUID를 기록해 `/setactive`로 복구. 최대 절전은 `powercfg /h on`. |
| 관리자 권한 | **일부** — 구성표 전환·오버레이 변경은 대부분 불필요, `/hibernate`, 시스템 기본값 변경, 숨김 구성표 생성은 필요. |
| 구현 메모 | 전원 연결 상태(AC/DC)를 구분하고, '게임/작업 모드'를 켤 때만 일시적으로 성능 모드로 바꿨다가 끝나면 원복하는 방식이 가장 안전하다. Modern Standby 기기에서는 구성표를 새로 만들지 말고 오버레이만 쓴다(구성표 추가가 막혀 있거나 무시됨). |

### 2.12 시각 효과

| 항목 | 내용 |
|---|---|
| 동작 원리 | 창 애니메이션, 투명 효과, 그림자, 부드러운 글꼴 등 UI 효과를 끄거나 줄인다. |
| API·도구·경로 | 시스템 속성 > 성능 옵션(`SystemPropertiesPerformance.exe`) · `HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects\VisualFXSetting`(0 자동, 1 모양 우선, 2 성능 우선, 3 사용자 지정) · `HKCU\Control Panel\Desktop\UserPreferencesMask` · `SystemParametersInfo`(`SPI_SETCLIENTAREAANIMATION`, `SPI_SETUIEFFECTS`, `SPI_SETDRAGFULLWINDOWS`, `SPI_SETFONTSMOOTHING`, `SPI_SETANIMATION`) · 투명 효과: `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\EnableTransparency` · 설정 > 접근성 > 시각 효과(애니메이션 효과) |
| 효과 | **하** — 최신 GPU가 있는 PC에서는 DWM 합성 부하가 무시할 수준이라 체감 차이는 '반응이 빨라진 느낌'(애니메이션 시간 단축) 정도다. 내장 그래픽 저사양 PC, 원격 데스크톱·VM 환경에서는 **중**. |
| 위험도 | **하** — 화면이 덜 보기 좋아지는 것 외에 부작용이 거의 없다. `UserPreferencesMask`를 잘못 쓰면 여러 효과가 한꺼번에 바뀌므로 `SystemParametersInfo`를 우선 쓴다. 글꼴 다듬기(ClearType)를 끄면 가독성이 크게 나빠지므로 끄지 않는다. |
| 롤백 | **가능** — 변경 전 값 기록 후 복구. |
| 관리자 권한 | **불필요**(사용자 범위) |
| 구현 메모 | 프리셋(기본 / 균형 / 성능 우선)과 복원 버튼으로 제공한다. `SystemParametersInfo`에 `SPIF_SENDCHANGE`를 주면 로그오프 없이 즉시 반영된다. |

### 2.13 프라이버시 / 텔레메트리 설정

| 항목 | 내용 |
|---|---|
| 동작 원리 | 진단 데이터 수준, 광고 ID, 맞춤형 환경, 활동 기록, 위치, 시작 메뉴 추천·광고, Copilot/Recall 같은 AI 기능을 문서화된 설정·그룹 정책(레지스트리 정책 값)으로 끈다. 강한 도구는 서비스 비활성화, 예약 작업 비활성화, hosts 파일 차단, 방화벽 규칙까지 쓴다. |
| API·도구·경로 | 진단 데이터 정책: 컴퓨터 구성 > 관리 템플릿 > Windows 구성 요소 > 데이터 수집 및 미리 보기 빌드 > '진단 데이터 허용' → `HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection\AllowTelemetry`(0 보안 = Enterprise/Education/Server만 유효, Home/Pro는 1 '필수'로 취급, 1 필수, 3 선택) · 광고 ID: `HKCU\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo\Enabled`, 정책 `HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo\DisabledByGroupPolicy` · 맞춤형 환경: `HKCU\Software\Microsoft\Windows\CurrentVersion\Privacy\TailoredExperiencesWithDiagnosticDataEnabled` · 활동 기록: 정책 `HKLM\SOFTWARE\Policies\Microsoft\Windows\System\PublishUserActivities`, `UploadUserActivities` · 소비자 경험(추천 앱 자동 설치 등): `HKLM\SOFTWARE\Policies\Microsoft\Windows\CloudContent\DisableWindowsConsumerFeatures`(Enterprise/Education 중심) · 시작 메뉴·잠금 화면 추천: `HKCU\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager\*` 값들 · Copilot: 정책 `HKCU\Software\Policies\Microsoft\Windows\WindowsCopilot\TurnOffWindowsCopilot`(Copilot이 Store 앱으로 바뀐 뒤에는 효과가 제한적, 앱 제거로 대응) · Recall(Copilot+ PC): 정책 `HKLM(HKCU)\SOFTWARE\Policies\Microsoft\Windows\WindowsAI\DisableAIDataAnalysis` · 서비스: `DiagTrack`(Connected User Experiences and Telemetry), `dmwappushservice` · 정책 적용 확인: `gpresult`, 설정 앱의 '조직에서 관리하는 설정' 표시 |
| 효과 | 성능: **하** — 텔레메트리 전송은 부하가 작다. 프라이버시: **중** — 광고 ID·맞춤형 환경·추천 콘텐츠를 끄면 광고성 알림과 시작 메뉴 추천이 줄어 사용자 만족도가 높다. 다만 Home/Pro에서는 진단 데이터를 '필수' 아래로 낮출 수 없다는 한계를 정직하게 알려야 한다. |
| 위험도 | **중**(문서화된 설정만 쓸 때 하) — 정책 값을 쓰면 설정 앱에 '일부 설정은 조직에서 관리합니다'가 표시돼 사용자가 혼란스러워한다. 과도하게 적용하면 Windows Insider, Store, Windows Update 일부, 위치 기반 기능(날씨, 내 디바이스 찾기)이 동작하지 않는다. **hosts 파일로 Microsoft 도메인을 차단하면 Defender가 `SettingsModifier:Win32/HostsFileHijack` 등으로 탐지**하고 업데이트·활성화가 깨질 수 있다. `DiagTrack` 서비스 비활성화는 기능 업데이트 호환성 검사에 영향을 줄 수 있다. |
| 롤백 | **가능** — 정책 값은 삭제하면 기본값으로 돌아간다. 변경 전 값(값 없음 포함)을 기록해야 한다. hosts·방화벽 차단은 복구 누락이 잦아 위험하다. |
| 관리자 권한 | **일부** — HKCU 설정(광고 ID, 맞춤형 환경, 추천)은 불필요, HKLM 정책·서비스는 필요. |
| 구현 메모 | O&O ShutUp10++처럼 **'권장 / 주의 / 비권장' 등급**을 두되, MVP에서는 설정 앱에 대응 항목이 있는 사용자 범위 설정과 문서화된 정책만 다룬다. 기능 업데이트 후 값이 초기화되거나 이름이 바뀌는지 매 업데이트마다 검증하는 회귀 테스트가 필요하다. 회사 PC(도메인/Intune 가입, `HKLM\SOFTWARE\Microsoft\Enrollments` 등)에서는 정책을 덮어쓰지 않도록 감지 후 비활성화한다. |

### 2.14 앱 업데이트 (WinGet)

| 항목 | 내용 |
|---|---|
| 동작 원리 | 설치된 프로그램의 버전을 패키지 저장소(커뮤니티 매니페스트 `winget` 소스, Microsoft Store `msstore` 소스)와 비교해 오래된 앱을 찾고, 공식 설치 파일로 업데이트한다. |
| API·도구·경로 | `winget list --upgrade-available`, `winget upgrade --id <ID> --silent --accept-package-agreements --accept-source-agreements`, `winget upgrade --all`, `winget pin`(버전 고정), `winget export/import` · COM API `Microsoft.Management.Deployment`(WinGet COM, 앱 설치 관리자 패키지에 포함) · PowerShell `Microsoft.WinGet.Client` 모듈(`Get-WinGetPackage`, `Update-WinGetPackage`) · 제공 패키지: 앱 설치 관리자(App Installer, `Microsoft.DesktopAppInstaller`) · 설치된 Win32 앱 목록: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall`, `HKLM\SOFTWARE\WOW6432Node\...\Uninstall`, `HKCU\...\Uninstall`(winget이 ARP 항목과 매니페스트를 대응시킴) |
| 효과 | 보안: **상** — 브라우저, PDF 뷰어, 압축 프로그램, 런타임의 취약점 패치는 실질적인 보안 효과가 크다. 성능: **하**. |
| 위험도 | **중** — 업데이트로 앱 동작이 바뀌거나 플러그인 호환성이 깨질 수 있다. 매니페스트가 커뮤니티 기여라 드물게 잘못된 매칭(다른 에디션·언어로 업데이트)이 생긴다. 실행 중인 앱은 업데이트 실패나 강제 종료가 생길 수 있다. 머신 범위 설치는 UAC 프롬프트가 뜬다. 공급망 측면에서 매니페스트는 해시 검증을 하지만 원본 배포처가 오염되면 막지 못한다. |
| 롤백 | **부분** — `winget install --id <ID> --version <이전 버전>`으로 재설치할 수 있지만, 저장소에 이전 버전 매니페스트가 남아 있어야 하고 앱 설정이 새 버전 형식으로 바뀌었으면 완전히 되돌릴 수 없다. |
| 관리자 권한 | **일부** — 사용자 범위 설치 앱은 불필요, 머신 범위(대부분 MSI/Program Files 설치) 앱은 필요. |
| 구현 메모 | 직접 업데이트 DB를 운영하지 않고 WinGet COM API를 쓴다(유지 비용·법적 위험 감소). 기본은 '업데이트 가능 목록 표시 + 사용자가 고른 앱만 업데이트', 자동 업데이트는 사용자가 앱별로 허용한 경우만. 한국 환경에서 많이 쓰는 앱(카카오톡, 반디집, 한컴오피스 등)의 매니페스트 존재·정확성을 별도로 확인해야 한다. Windows 10 일부 PC는 앱 설치 관리자가 오래돼 winget이 없거나 구버전이므로 존재 여부를 점검한다. |

### 2.15 드라이버 업데이트

| 항목 | 내용 |
|---|---|
| 동작 원리 | 장치(PnP)별로 설치된 드라이버 버전을 확인하고 더 새로운 드라이버 패키지를 찾아 드라이버 스토어에 추가·설치한다. 오래된 드라이버 패키지를 드라이버 스토어에서 제거해 공간을 확보하기도 한다. |
| API·도구·경로 | `pnputil /enum-devices /drivers`, `/enum-drivers`, `/add-driver <inf> /install`, `/delete-driver oemNN.inf`, `/export-driver` · SetupAPI(`SetupDiGetClassDevs`, `SetupDiGetDeviceProperty`), `UpdateDriverForPlugAndPlayDevices`, `DiInstallDriver`(newdev.dll) · 드라이버 스토어: `C:\Windows\System32\DriverStore\FileRepository` · Windows Update 드라이버: Windows Update Agent API(`IUpdateSearcher::Search("IsInstalled=0 and Type='Driver'")`), 설정 > Windows Update > 고급 옵션 > 선택적 업데이트 · 장치 관리자 '드라이버 롤백' · GPU는 제조사 도구(NVIDIA App, AMD Software, Intel Driver & Support Assistant) |
| 효과 | **하~중** — 대부분 장치는 Windows Update 드라이버로 충분하다. GPU 드라이버는 신작 게임 성능·호환성에 의미가 있고(**중**), 노트북은 제조사 드라이버(전원·터치패드·오디오)가 중요하다. 드라이버 스토어 정리는 수백 MB~수 GB 공간 확보. |
| 위험도 | **상** — 잘못된 하드웨어 ID 매칭, 제조사 커스텀 드라이버(노트북 OEM)를 범용 드라이버로 덮어쓰기, 서명은 됐지만 품질이 낮은 드라이버 설치로 블루스크린·장치 고장·절전 문제가 생긴다. 서드파티 '드라이버 업데이터'가 자체 수집한 드라이버 DB는 출처·무결성이 불명확하다(경쟁사 PUP 논란의 원인 중 하나). 드라이버 스토어에서 **현재 사용 중인 패키지를 지우면 장치가 동작하지 않는다**(`/force` 사용 금지). |
| 롤백 | **부분** — 장치 관리자 '드라이버 롤백'은 직전 1개 버전만 보관하고, 부팅이 안 되면 안전 모드·복원 지점이 필요하다. 삭제한 드라이버 패키지는 원본이 없으면 복구할 수 없다. |
| 관리자 권한 | **필요**(조회는 불필요) |
| 구현 메모 | 자체 드라이버 DB·자동 설치는 하지 않는다. MVP는 '장치·드라이버 날짜/버전 표시 + Windows Update 선택적 드라이버 존재 알림 + GPU 제조사 도구 링크'로 제한한다. 드라이버 스토어 정리는 '사용 중이 아닌 같은 클래스의 이전 버전'만, 복원 지점 생성 후 고급 기능으로 둔다. |

### 2.16 블로트웨어(AppX) 제거

| 항목 | 내용 |
|---|---|
| 동작 원리 | 기본 설치된 Store 앱(게임, 뉴스, 제휴 앱, 제조사 앱)을 현재 사용자에게서 제거하고, 선택적으로 **프로비저닝 패키지**에서도 지워 새 사용자 프로필에 다시 설치되지 않게 한다. 제조사(OEM) Win32 번들 앱은 일반 제거 경로를 쓴다. |
| API·도구·경로 | PowerShell `Get-AppxPackage [-AllUsers]`, `Remove-AppxPackage [-AllUsers]`, `Get-AppxProvisionedPackage -Online`, `Remove-AppxProvisionedPackage -Online -PackageName <이름>` · WinRT `Windows.Management.Deployment.PackageManager`(`FindPackagesForUser`, `RemovePackageAsync`) · 패키지 위치 `C:\Program Files\WindowsApps` · 제거 불가 패키지: `SignatureKind=System`/`NonRemovable` 속성(셸 구성 요소 등) · 재설치: Microsoft Store, `winget install --source msstore <ID>` · OEM Win32 앱: Uninstall 레지스트리의 `UninstallString`/`QuietUninstallString`, `msiexec /x {ProductCode}` · Windows 11 25H2 Enterprise/Education용 정책 '기본 Microsoft Store 패키지 제거'(재확인 필요) |
| 효과 | 성능: **하** — Store 앱 대부분은 실행되지 않을 때 리소스를 쓰지 않는다. 다만 백그라운드 작업·시작 작업을 가진 앱, OEM 상주 유틸은 제거 효과가 있다(**중**). 디스크 공간·시작 메뉴 정리 측면의 만족도는 높다. |
| 위험도 | **중** — Microsoft Store, 앱 설치 관리자(winget), 프레임워크 패키지(VCLibs, UI.Xaml, .NET Native)를 지우면 다른 앱 설치·실행이 깨진다. Xbox 관련 구성 요소를 지우면 Game Bar·게임 녹화·일부 PC 게임 로그인이 실패한다. 사진·계산기·캡처 도구 같은 앱은 사용자가 나중에 찾는다. `-AllUsers`·프로비저닝 제거는 다른 사용자에게도 영향을 준다. 기능 업데이트 때 일부 앱이 다시 설치된다. |
| 롤백 | **부분** — Store/winget으로 재설치할 수 있지만 앱 데이터는 사라진다. 프로비저닝에서 지운 앱은 OS 재설치나 수동 재프로비저닝이 필요할 수 있다. |
| 관리자 권한 | **일부** — 현재 사용자 제거는 불필요, `-AllUsers`·프로비저닝 제거·머신 범위 Win32 제거는 필요. |
| 구현 메모 | **화이트리스트 방식**(제거해도 되는 것으로 검증된 패키지 목록)만 허용하고 프레임워크·Store·셸 구성 요소는 목록에서 아예 숨긴다. 기본은 현재 사용자 제거, 프로비저닝 제거는 고급 옵션. 제거 목록과 재설치 링크(Store ID)를 남겨 '되돌리기' 화면에서 재설치를 지원한다. |

### 2.17 게임 모드 / 하드웨어 가속 GPU 스케줄링(HAGS)

| 항목 | 내용 |
|---|---|
| 동작 원리 | **게임 모드**: 게임으로 인식된 전면 프로세스에 CPU·GPU 자원을 우선 배분하고, 게임 중 Windows Update 드라이버 설치·재시작 알림을 억제한다. **HAGS**: GPU 작업 스케줄링을 CPU 쪽 커널 대신 GPU의 전용 스케줄링 프로세서가 맡게 해 지연과 CPU 오버헤드를 줄인다. **창 모드 게임 최적화**(Windows 11): DirectX 10/11 창 모드 게임에 플립 모델을 적용해 지연을 줄이고 VRR·Auto HDR을 쓸 수 있게 한다. |
| API·도구·경로 | 게임 모드: 설정 > 게임 > 게임 모드, `HKCU\Software\Microsoft\GameBar\AutoGameModeEnabled`(1/0) · HAGS: 설정 > 시스템 > 디스플레이 > 그래픽 > 기본 그래픽 설정, `HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers\HwSchMode`(2 켜기, 1 끄기), WDDM 2.7 이상 드라이버와 지원 GPU 필요, **재부팅 필요** · 창 모드 게임 최적화·앱별 GPU 기본 설정: `HKCU\Software\Microsoft\DirectX\UserGpuPreferences`(`DirectXUserGlobalSettings`, 앱 경로별 `GpuPreference=n;`) · 지원 확인: `dxdiag /t`, D3DKMT 어댑터 정보 |
| 효과 | 게임 모드: **하~중** — 백그라운드 작업이 많은 저사양 PC에서 프레임 하락 방지 효과가 있지만 고사양에서는 차이가 작다. Windows 10/11에서 기본으로 켜져 있다. HAGS: **근거 부족~하** — 벤치마크 결과가 GPU·게임마다 엇갈리고 평균 FPS 변화는 오차 범위인 경우가 많다. 다만 **NVIDIA DLSS 프레임 생성 등 일부 기능은 HAGS를 요구**하므로 조건부로 의미가 있다. |
| 위험도 | 게임 모드: **하**(가끔 녹화·스트리밍 앱 성능이 떨어진다는 보고가 있어 끄는 옵션도 필요). HAGS: **중** — 일부 GPU·드라이버 조합에서 끊김, 화면 깜박임, 멀티 모니터·VR 문제가 보고된다. 재부팅이 필요해 원인 연결이 어렵다. 게임 성능을 위해 **VBS/메모리 무결성(HVCI)을 끄는 트윅**은 보안 위험이 상이므로 제외한다. |
| 롤백 | **가능** — 값 원복(HAGS는 재부팅 필요). |
| 관리자 권한 | 게임 모드·앱별 GPU 설정: **불필요** / HAGS: **필요** |
| 구현 메모 | 게임 모드 상태 표시·토글, HAGS는 '지원 여부와 현재 상태를 보여 주고 DLSS 프레임 생성 등 필요한 경우에만 켜기를 안내'하는 방식. RO-3 5.2-6의 '부스트 실측 검증'을 위해 PresentMon 계열(ETW 기반) 프레임타임 측정을 후속 과제로 검토한다. |

### 2.18 네트워크 최적화 (DNS 캐시 등)

| 항목 | 내용 |
|---|---|
| 동작 원리 | (1) DNS 클라이언트 캐시를 비워 잘못된·오래된 이름 해석 결과를 지운다. (2) Winsock 카탈로그·TCP/IP 스택을 초기화한다. (3) TCP 레지스트리 값(Nagle 알고리즘, ACK 빈도, 자동 튜닝)이나 멀티미디어 네트워크 제한 값을 바꾼다. (4) DNS 서버를 공용 DNS로 바꾸거나 DNS over HTTPS(DoH)를 켠다. |
| API·도구·경로 | DNS 캐시: `ipconfig /flushdns`, `ipconfig /displaydns`, PowerShell `Clear-DnsClientCache`, `DnsFlushResolverCache`(dnsapi.dll, **비공개 내보내기**) · 스택 초기화: `netsh winsock reset`, `netsh int ip reset`(재부팅 필요) · TCP 전역: `netsh int tcp show global`, `netsh int tcp set global autotuninglevel=normal` · 인터페이스별 트윅: `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{GUID}\TcpAckFrequency`, `TCPNoDelay` · 멀티미디어: `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\NetworkThrottlingIndex` · QoS 예약 대역폭(`NonBestEffortLimit` 정책) · DNS 서버: `Set-DnsClientServerAddress`, `SetInterfaceDnsSettings`(iphlpapi, Windows 10 2004+) · DoH: Windows 11 설정 > 네트워크 > 어댑터 속성 > DNS 서버 할당, `netsh dns add encryption` |
| 효과 | DNS 캐시 비우기: **하** — 평소 속도는 오히려 첫 조회가 느려진다. 사이트 접속 오류·DNS 변경 직후 같은 **문제 해결용으로만** 의미가 있다. Winsock 초기화: 문제 해결용(네트워크가 아예 안 될 때). TCP 레지스트리 트윅: **근거 부족** — 현대 Windows는 수신 창 자동 튜닝·혼잡 제어(CUBIC 기본)를 스스로 하며, 'QoS가 대역폭 20%를 예약한다'는 주장은 오해다. Nagle 끄기는 일부 구형 온라인 게임에서만 효과가 보고된다. DNS 서버 변경: **하~중** — ISP DNS가 느리거나 불안정한 경우에만 개선되고, 프라이버시 측면 선택지다. |
| 위험도 | DNS 캐시 비우기: **하**. Winsock/IP 초기화: **중** — 고정 IP·VPN·보안 소프트웨어(LSP, 필터 드라이버) 설정이 초기화될 수 있고 재부팅이 필요하다. 한국 금융 보안 프로그램·회사 VPN과 충돌 가능성이 있다. TCP 트윅: **중** — 효과는 불확실한데 처리량 저하·지연 증가가 생기면 원인을 찾기 어렵다. DNS 서버 변경: **중** — 회사·학교 내부 DNS, 공유기 기반 자녀 보호, 캡티브 포털을 깨뜨릴 수 있다. |
| 롤백 | DNS 캐시: 해당 없음(자동 재생성) · Winsock 초기화: **불가**(이전 카탈로그 백업 수단 제한) · TCP 트윅·DNS 서버: **가능**(변경 전 값 기록) |
| 관리자 권한 | DNS 캐시 비우기(`ipconfig /flushdns`): **불필요** · Winsock/IP 초기화, TCP 레지스트리, DNS 서버 변경: **필요** |
| 구현 메모 | '네트워크 최적화'라는 성능 기능으로 팔지 않는다. 대신 **'네트워크 문제 해결' 도구**(DNS 캐시 비우기 → 어댑터 재시작 → Winsock 초기화 순으로 단계적, 각 단계 설명 포함)로 제공한다. DNS 서버 변경은 고급 옵션, TCP 트윅은 제외. |

### 2.19 Prefetch 삭제 / SysMain(SuperFetch) 비활성화

| 항목 | 내용 |
|---|---|
| 동작 원리 | Windows가 앱 실행 패턴을 기록한 Prefetch 파일(`.pf`)을 지우거나, 자주 쓰는 데이터를 메모리에 미리 올리는 SysMain 서비스를 끈다. 오래된 '최적화 팁'에 자주 등장한다. |
| API·도구·경로 | `C:\Windows\Prefetch\*.pf`, `Layout.ini` · 서비스 `SysMain`(구 SuperFetch) · `HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters\EnablePrefetcher`, `EnableSuperfetch` |
| 효과 | **근거 부족 / 역효과** — Prefetch는 OS가 스스로 개수를 관리하고(Windows 8 이후 최대 1,024개 수준), 지우면 다음 실행·부팅 때 오히려 느려진다. SysMain은 SSD 환경을 감지해 동작을 조정하며, 끄면 앱 실행이 느려질 수 있다. 일부 저사양 HDD PC에서 디스크 100% 문제의 원인으로 지목된 사례가 있지만 일반화할 수 없다. |
| 위험도 | **하** — 시스템 손상은 없지만 성능이 나빠지는 부작용이 있다. Prefetch는 포렌식 증거이기도 해서 삭제 행위가 보안 제품 경고 대상이 될 수 있다. |
| 롤백 | Prefetch: **불가**(자동 재생성) · SysMain: **가능**(시작 유형 원복) |
| 관리자 권한 | **필요** |
| 구현 메모 | 정크 정리 대상에서 제외한다. 경쟁 제품이 '정크'로 집계하는 대표 항목이라 정직한 진단 설명 소재로 쓴다. |

### 2.20 시스템 복원 지점 (모든 기법의 안전장치)

| 항목 | 내용 |
|---|---|
| 동작 원리 | 시스템 보호(볼륨 섀도 복사본)로 레지스트리 하이브·시스템 파일·설치된 프로그램·드라이버 상태를 스냅숏으로 남긴다. 개인 파일은 대상이 아니다. |
| API·도구·경로 | `SRSetRestorePointW`(srclient.dll, `BEGIN_SYSTEM_CHANGE`/`END_SYSTEM_CHANGE`) · WMI `SystemRestore.CreateRestorePoint` · PowerShell `Checkpoint-Computer`, `Enable-ComputerRestore` · 생성 빈도 제한: 기본 24시간에 1개(`HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore\SystemRestorePointCreationFrequency`, 분 단위) · 복원: `rstrui.exe`, 고급 시작 옵션(WinRE) |
| 효과 | (안전장치) — 2.5·2.8·2.13·2.15·2.16처럼 HKLM·서비스·드라이버를 바꾸는 작업의 최후 복구 수단. |
| 위험도 | **하** — 디스크 공간(기본 시스템 드라이브의 수 %)을 쓴다. **Windows 11은 새 설치에서 시스템 보호가 꺼져 있는 경우가 많아** 켜지 않으면 생성이 실패한다. 24시간 빈도 제한 때문에 조용히 생성이 건너뛰어질 수 있다. |
| 롤백 | **가능**(복원 지점 자체가 롤백 수단). 복원 지점 복원도 되돌리기 가능. |
| 관리자 권한 | **필요** |
| 구현 메모 | 시스템 범위 변경 전에 복원 지점 생성을 시도하고, 실패(보호 꺼짐, 빈도 제한)하면 사용자에게 알린 뒤 진행 여부를 묻는다. 복원 지점과 별개로 **도구 자체의 변경 기록(변경 전 값 JSON)** 을 남겨 항목별 롤백을 제공한다(경쟁사 Rescue Center, Restore Center와 같은 수준). |

---

## 3. Windows 10과 11의 차이와 주의점

### 3.1 지원 상태 (2026-12 기준)

| 구분 | 상태 | 제품에 주는 의미 |
|---|---|---|
| Windows 10 22H2 (Home/Pro 등 일반 에디션) | **2025-10-14 지원 종료.** 소비자용 ESU(확장 보안 업데이트)는 1년, **2026-10-13까지**였다(Windows 백업 동기화, Microsoft Rewards 포인트, 또는 유료로 등록) | 2026-12 현재 일반 소비자 Windows 10 PC는 **보안 업데이트가 끊긴 상태**다. 최적화보다 '보안 위험 안내 + Windows 11 업그레이드 가능 여부 점검'이 더 큰 가치다 |
| Windows 10 상용 ESU (기업·교육) | 유료로 최대 3년(2028-10까지) 제공 | 기업 관리 PC가 대부분이므로 정책 변경 기능을 비활성화해야 한다(3.3) |
| Windows 10 LTSC / IoT Enterprise LTSC | 버전별 별도 지원 일정(예: Enterprise LTSC 2021은 2027-01, IoT Enterprise LTSC 2021은 2032-01까지로 알려짐, 재확인 필요) | 기능 업데이트가 없고 Store 앱이 기본 설치돼 있지 않은 경우가 많다. AppX·WinGet 기능이 없는 환경을 고려 |
| Windows 10에서의 Microsoft 365 앱·Defender 정의 업데이트 | OS 지원 종료 후에도 일정 기간(2028년까지로 알려짐) 보안 업데이트·정의 업데이트 제공 | OS 패치는 없어도 앱·백신은 업데이트되므로 WinGet 앱 업데이트(2.14) 가치가 오히려 커진다 |
| Windows 11 23H2 | Home/Pro는 2025-11 지원 종료, Enterprise/Education은 2026-11 종료 | 2026-12 기준 대부분 24H2/25H2로 옮겨 가야 하는 상태. 업데이트 캐시 정리 시 기능 업데이트 진행을 방해하지 않도록 주의 |
| Windows 11 24H2 / 25H2 | 지원 중(25H2는 24H2와 같은 코드 베이스에 기능을 켜는 enablement package 방식) | 주 개발·테스트 대상 |

### 3.2 기법별 차이

| 기법 | Windows 10 | Windows 11 | 주의점 |
|---|---|---|---|
| 임시 파일 / 저장소 센스 | 설정 > 시스템 > 저장소. cleanmgr 사용 가능 | 설정 > 시스템 > 저장소 > **정리 권장 사항** 추가. cleanmgr는 남아 있지만 설정 앱 중심으로 이동 | cleanmgr는 장기적으로 축소·제거될 수 있으므로 핵심 로직을 cleanmgr에 의존하지 않는다 |
| Windows 업데이트 캐시 | 지원 종료 후 새 업데이트가 없어 캐시가 늘지 않는다(ESU PC 제외) | 24H2부터 **체크포인트 누적 업데이트** 방식이 도입돼 구성 요소 저장소 구조가 바뀜. 24H2 초기 디스크 정리의 8.63GB 표시 오류 | 확보량은 실제 여유 공간 변화로 계산. `ResetBase`는 Windows 11에서 더더욱 비권장 |
| 시작 프로그램 | 작업 관리자 '시작프로그램' 탭, 설정 > 앱 > 시작 프로그램 | 22H2부터 새 작업 관리자 '시작 앱' 페이지 | `StartupApproved` 방식은 두 OS 모두 같다 |
| 서비스 / 예약 작업 | 서비스 구성이 고정(지원 종료로 더 바뀌지 않음) | 버전마다 새 서비스·작업이 추가(예: AI·Copilot 관련, Windows Backup) | Microsoft 서비스 제외 원칙이 두 OS 모두에 필요한 이유 |
| 메모리 | 메모리 압축, SysMain 동일 | 동일. VBS/HVCI 기본 켜짐으로 메모리 사용량이 약간 높게 보임 | 'Windows 11이 메모리를 많이 먹는다'는 불만에 메모리 정리로 대응하지 말 것 |
| 디스크 최적화 | `defrag`, 드라이브 최적화 | 동일 + **Dev Drive(ReFS)** (23H2+) | Dev Drive는 대상에서 제외하거나 OS 기본 동작 유지 |
| 전원 | 배터리 플라이아웃의 전원 모드 슬라이더 | 설정 > 시스템 > 전원 및 배터리 > 전원 모드, 에너지 절약 모드(24H2) | Modern Standby 기기 비율이 Windows 11 노트북에서 높다 → 오버레이 방식 우선 |
| 시각 효과 | 성능 옵션, 투명 효과 | 동일 + Mica/Acrylic 재질 효과, 접근성 > 애니메이션 효과 | 투명 효과 끄기가 Windows 11에서 체감이 더 크다 |
| 프라이버시 | 진단 데이터 설정, 광고 ID, 타임라인(활동 기록) | **Copilot·Recall(Copilot+ PC)·시작 메뉴 추천/광고·위젯**이 추가. Home 에디션은 Microsoft 계정·인터넷 연결이 설치 시 사실상 필수 | Copilot은 셸 기능 → Store 앱으로 바뀌어 정책 효과가 바뀌었다. Recall은 Copilot+ PC에서만 해당. 정책 이름 변화가 잦으므로 버전별 매핑 표 유지 |
| WinGet | Windows 10 1809+에서 앱 설치 관리자 업데이트로 사용, 일부 PC는 없거나 구버전 | 기본 포함 | Windows 10은 사전 점검·설치 안내 필요 |
| 드라이버 | Windows Update 선택적 드라이버 | 동일. Copilot+ PC(ARM64)는 x64 드라이버를 쓸 수 없음 | ARM64에서는 드라이버 관련 기능을 조회 전용으로 |
| AppX 기본 앱 | 3D 뷰어, 그림판 3D, Skype, 사람 앱 등 | Clipchamp, Teams(개인), 새 Outlook, Copilot, Xbox 앱 등. 24H2에서 WordPad 제거, Cortana 앱 제거 | 화이트리스트를 **OS 버전별로** 관리 |
| 게임 / GPU | 게임 모드, HAGS(2004+) | 동일 + 창 모드 게임 최적화, Auto HDR, 지원 GPU 새 설치에서 HAGS 기본 켜짐 사례 | HAGS 기본값이 환경마다 다르므로 '켜기' 권고가 아니라 상태 점검 위주 |
| 네트워크 | DoH는 레지스트리·정책으로만 | 설정 앱에서 DoH 구성 가능 | DNS 기능은 Windows 11에서 OS 설정 화면 안내로 대체 가능 |
| 복원 지점 | 업그레이드 PC는 시스템 보호가 켜져 있는 경우가 많음 | 새 설치에서 꺼져 있는 경우가 많음 | 생성 실패 처리 필수(2.20) |

### 3.3 공통 주의점
1. **에디션 차이**: Home에는 `gpedit.msc`가 없다. 정책 레지스트리 값은 대부분 Home에서도 읽히지만 `AllowTelemetry=0`, `DisableWindowsConsumerFeatures`처럼 **Enterprise/Education에서만 유효한 정책**이 있다. 효과 없는 설정을 '적용 완료'로 표시하면 안 된다.
2. **관리되는 PC 감지**: 도메인 가입(`NetGetJoinInformation`), Entra ID/Intune 등록(`dsregcmd /status`, `HKLM\SOFTWARE\Microsoft\Enrollments`)이면 정책·서비스·업데이트 관련 변경을 막는다. 조직 정책과 충돌하면 다음 정책 새로 고침 때 덮어써지고 IT 부서 문의로 이어진다.
3. **기능 업데이트 후 재검증**: 연 1회 기능 업데이트 때 서비스·예약 작업·AppX가 기본값으로 돌아오거나 새로 생긴다. 제품은 '변경이 되돌려졌다'는 사실을 감지해 알리되 **자동으로 다시 적용하지 않는다**(사용자 동의 없는 반복 변경은 PUA 판정 요인).
4. **ARM64(Copilot+ PC)**: 우리 앱은 ARM64 네이티브 빌드가 필요하다(에뮬레이션으로 시스템 API를 다루면 레지스트리 리디렉션 등 차이 발생). 드라이버 기능은 조회 전용.
5. **Windows 10 지원 종료 PC에 대한 원칙**: 업데이트 비활성화·Defender 비활성화 같은 '종료된 OS를 더 위험하게 만드는' 트윅은 절대 제공하지 않는다. 대신 PC Health Check와 같은 기준(TPM 2.0, 보안 부팅, 지원 CPU 목록)으로 Windows 11 업그레이드 가능 여부를 보여 주는 기능이 Windows 10 사용자에게 가장 쓸모 있다.

---

## 4. 효과·위험 매트릭스 요약

| # | 기법 | 효과 | 위험도 | 롤백 | 관리자 권한 | 권고 |
|---|---|---|---|---|---|---|
| 2.1 | 임시/캐시 파일 | 중(공간) / 하(속도) | 하 | 불가(경과일 필터로 완화) | 일부 | **MVP** |
| 2.2 | Windows 업데이트 캐시 | 중(공간) | 중(ResetBase·Windows.old는 상) | 불가 | 필요 | **MVP**(안전 범위) / ResetBase 제외 |
| 2.3 | 휴지통 | 중(공간) | 중(데이터 손실) | 불가 | 불필요 | **MVP**(n일 경과분 기본) |
| 2.4 | 브라우저 캐시 | 하 | 하(캐시) / 중(쿠키) | 불가(재생성) | 불필요 | **MVP**(캐시만 기본) |
| 2.5 | 레지스트리 정리 | 근거 부족 | 상 | 부분 | 일부 | **제외** |
| 2.6 | 시작 프로그램 | 상 | 하 | 가능 | 일부 | **MVP** |
| 2.7 | 예약 작업 | 하(로그온 트리거는 중) | 중 | 가능 | 일부 | **조건부** |
| 2.8 | 서비스 | 하 | 상 | 가능 | 필요 | **조건부**(서드파티만) |
| 2.9 | 메모리 정리 | 근거 부족 / 역효과 | 하 | 해당 없음 | 일부 | **제외** |
| 2.10 | 디스크 최적화 | 중(HDD) / 하(SSD) | 하 | 해당 없음 | 필요 | **MVP**(OS 도구 호출·점검) |
| 2.11 | 전원 계획 | 하(데스크톱) / 중(노트북) | 하 | 가능 | 일부 | **MVP**(표시·전환), 최대 절전 끄기는 조건부 |
| 2.12 | 시각 효과 | 하(저사양·VM은 중) | 하 | 가능 | 불필요 | **MVP** |
| 2.13 | 프라이버시/텔레메트리 | 하(성능) / 중(프라이버시) | 중(문서화 설정만이면 하) | 가능 | 일부 | **MVP**(권장 등급) / 나머지 조건부 / hosts 차단 제외 |
| 2.14 | 앱 업데이트(WinGet) | 상(보안) / 하(성능) | 중 | 부분 | 일부 | **MVP**(선택 업데이트) |
| 2.15 | 드라이버 | 하~중 | 상 | 부분 | 필요 | **조건부**(조회·WU 안내만), 자체 DB 설치 제외 |
| 2.16 | 블로트웨어(AppX) 제거 | 하(성능) / 중(정리·OEM 상주) | 중 | 부분 | 일부 | **조건부**(화이트리스트) |
| 2.17 | 게임 모드 / HAGS | 하~중 / 근거 부족~하 | 하 / 중 | 가능 | 불필요 / 필요 | 게임 모드 **MVP**(상태·토글), HAGS **조건부** |
| 2.18 | 네트워크(DNS 캐시 등) | 하(문제 해결용) / TCP 트윅 근거 부족 | 하(DNS 비우기) / 중 | 일부 불가 | 일부 | DNS 비우기 **조건부**(문제 해결 도구), TCP 트윅 **제외** |
| 2.19 | Prefetch 삭제 / SysMain 끄기 | 근거 부족 / 역효과 | 하 | 불가 / 가능 | 필요 | **제외** |
| 2.20 | 시스템 복원 지점 | (안전장치) | 하 | 가능 | 필요 | **MVP**(필수 기반 기능) |

**효과 × 위험 사분면**

| | 위험 하 | 위험 중 | 위험 상 |
|---|---|---|---|
| **효과 상** | 시작 프로그램 | 앱 업데이트(WinGet) | — |
| **효과 중** | 임시 파일, 디스크 최적화(HDD), 전원(노트북) | 업데이트 캐시, 휴지통, 프라이버시(프라이버시 가치), AppX 제거(OEM 상주) | — |
| **효과 하** | 브라우저 캐시, 시각 효과, 게임 모드, DNS 캐시 비우기 | 예약 작업, HAGS, 네트워크 초기화 | 서비스, 드라이버 |
| **근거 부족** | 메모리 정리, Prefetch/SysMain | TCP 트윅 | 레지스트리 정리 |

읽는 법: 왼쪽 위로 갈수록 MVP 1순위, 오른쪽 아래(효과 낮음·위험 높음)는 제외 대상이다. 경쟁 제품이 마케팅에 가장 많이 쓰는 레지스트리 정리·메모리 정리가 '근거 부족' 줄에 몰려 있다는 점이 RO-3의 '정직한 진단' 포지셔닝을 기술적으로 뒷받침한다.

---

## 5. 권고

### 5.1 MVP 포함

| 기법 | 범위 | 근거 |
|---|---|---|
| 시스템 복원 지점 + 항목별 변경 기록 (2.20) | 시스템 범위 변경 전 자동 생성 시도, 실패 시 알림. 모든 변경의 이전 값을 저장해 항목별 되돌리기 | 다른 모든 기능의 신뢰 기반. competitors.md 5.1-5에서 '사실상 표준'으로 정리 |
| 시작 프로그램 관리 (2.6) | `StartupApproved` 방식 켜기/끄기, 영향도·서명자 표시, 로그온 트리거 예약 작업 함께 표시(조회), 부팅 시간 이벤트(ID 100) 전후 비교 | 효과 상·위험 하·롤백 가능. 실측으로 효과를 보여 주기 가장 쉬운 기능. 한국 금융·보안 에이전트 설명 DB로 차별화 |
| 임시/캐시 파일 정리 (2.1) | 사용자·시스템 TEMP(경과일 필터), WER, 썸네일 캐시. 미리보기·항목 선택. 메모리 덤프는 기본 선택 해제 | 공통 필수 기능(competitors.md 5.1-1). 위험 하 |
| Windows 업데이트 캐시 정리 (2.2) | `SoftwareDistribution\Download`(서비스 중지 후), DO 캐시 cmdlet, `DISM /StartComponentCleanup`. 재부팅 대기 중에는 차단 | 확보 공간이 크고 공식 경로만 쓰면 안전. **`/ResetBase`, `Windows.old` 삭제는 MVP에서 제외**(되돌릴 수 없음) |
| 휴지통 (2.3) | 원클릭은 'n일 경과분'만, 전체 비우기는 확인 후 | 저장소 센스와 같은 방식으로 데이터 손실 위험을 줄임 |
| 브라우저 캐시 (2.4) | Chrome·Edge·Firefox 캐시만 기본, 쿠키·기록은 명시 선택. 브라우저 실행 중이면 종료 요청 | 공통 필수 기능. 쿠키 기본 삭제는 국내 금융 사이트 재로그인 불편이 커서 제외 |
| 디스크 최적화 점검 (2.10) | 매체 종류·마지막 최적화·예약 작업·TRIM 상태 표시, `defrag /O` 실행 | OS 도구 호출이라 안전. '꺼진 예약 작업 찾기'가 실질 가치 |
| 전원 계획 (2.11) | 현재 구성표·전원 모드 표시, 전환, 게임/작업 모드 시 일시 전환 후 원복 | 위험 하·롤백 가능. 노트북에서 효과가 분명함 |
| 시각 효과 (2.12) | 기본/균형/성능 우선 프리셋 + 복원 | 위험 하, 저사양 PC 체감 개선, 관리자 권한 불필요 |
| 프라이버시 '권장' 등급 (2.13) | 광고 ID, 맞춤형 환경, 시작 메뉴·잠금 화면 추천, 활동 기록 등 **설정 앱에 대응 항목이 있는 사용자 범위 설정** 중심 | RO-3 차별화 2번(프라이버시 대중화). 문서화된 설정만 쓰면 위험 하·롤백 가능 |
| 앱 업데이트 (2.14) | WinGet COM API로 업데이트 가능 목록 표시, 사용자 선택 업데이트 | 보안 효과 상. 자체 DB 운영 부담 없음. Windows 10 지원 종료 PC에서 가치 상승 |
| 게임 모드 상태·토글 (2.17) | 게임 모드 상태 표시·토글 | 위험 하·관리자 불필요. 경쟁사 '게임 부스트' 대비 OS 기능 기반의 정직한 대안 |

### 5.2 조건부 포함 (안전장치를 갖춘 뒤, 또는 고급 모드에서)

| 기법 | 포함 조건 | 근거 |
|---|---|---|
| 서비스 (2.8) | Microsoft 서명 서비스 제외, 서드파티만, '수동' 기본, 이전 시작 유형 기록, 복원 지점 필수 | 서드파티 상주 서비스는 끌 가치가 있지만 시스템 서비스는 위험 상 |
| 예약 작업 (2.7) | `\Microsoft\` 폴더 제외, 업데이터 비활성화 시 보안 경고 + WinGet 대체 안내 | 효과 하·위험 중. 시작 프로그램 화면에 통합하면 효용 상승 |
| 블로트웨어(AppX) 제거 (2.16) | OS 버전별 검증된 화이트리스트, 현재 사용자 제거 기본, 재설치 링크 제공, 프레임워크·Store·셸 숨김 | 사용자 만족도는 높지만 잘못 지우면 Store·Game Bar 손상 |
| 드라이버 (2.15) | 조회(버전·날짜) + Windows Update 선택적 드라이버 알림 + 제조사 도구 링크까지만. 드라이버 스토어 이전 버전 정리는 고급 모드 | 자체 설치는 위험 상. 조회·안내만으로도 '드라이버 업데이트' 기대를 일부 충족 |
| HAGS (2.17) | 지원 GPU·드라이버 확인, DLSS 프레임 생성 등 필요한 경우에만 안내, 재부팅 고지 | 효과 근거가 엇갈리고 일부 환경에서 부작용 |
| 프라이버시 '주의' 등급 (2.13) | HKLM 정책(진단 데이터 필수 수준, Recall 등)은 관리자 권한·관리되는 PC 감지·에디션별 유효성 확인 후 | '조직에서 관리' 표시, 기능 손상 가능성 |
| 네트워크 문제 해결 (2.18) | 성능 기능이 아니라 문제 해결 마법사로: DNS 캐시 비우기 → 어댑터 재시작 → Winsock 초기화(경고·재부팅). DNS 서버 변경은 고급 | 평상시 효과 없음, 문제 해결용으로는 유효 |
| 최대 절전 끄기 (2.11) | 데스크톱에서만, 빠른 시작이 함께 꺼짐을 고지 | 수 GB 공간 확보 vs 기능 손실 트레이드오프 |
| Windows.old 삭제 (2.2) | 기능 업데이트 후 롤백 기간이 지났거나 사용자가 결과를 이해하고 확인한 경우 | 공간 효과 크지만 되돌릴 수 없음 |

### 5.3 제외

| 기법 | 제외 이유 |
|---|---|
| 레지스트리 정리 (2.5) | 효과 근거 부족 + 위험 상. Microsoft가 공식적으로 지원하지 않음. 경쟁사 과장 마케팅의 핵심이라 '하지 않는 이유'를 알리는 것이 오히려 차별화 |
| 메모리 정리 (2.9) | 숫자만 좋아지고 실제로는 페이지 폴트·캐시 손실로 느려짐. 비공개 API 의존. 대신 메모리 많이 쓰는 앱 안내 |
| Prefetch 삭제 / SysMain 끄기 (2.19) | OS가 자체 관리, 삭제하면 다음 실행이 느려짐 |
| TCP/IP 레지스트리 트윅·QoS 예약 대역폭 해제 (2.18) | 근거 부족, 현대 Windows 자동 튜닝과 충돌 가능, 문제 원인 추적 어려움 |
| hosts 파일·방화벽으로 Microsoft 도메인 차단 (2.13) | Defender 탐지(HostsFileHijack), Windows Update·활성화·Store 손상 |
| Windows Update·Defender·SmartScreen 비활성화 | 보안 기능 무력화. 특히 지원 종료된 Windows 10에서 치명적. 신뢰·PUA 판정 리스크 |
| VBS/메모리 무결성(HVCI) 끄기 | 게임 성능 몇 % 대신 커널 보안 보호를 포기. 위험 상 |
| 자체 드라이버 DB 기반 자동 설치 (2.15) | 잘못된 드라이버로 BSOD·장치 고장, 드라이버 출처·배포 법적 문제, 경쟁사 PUP 논란 원인 |
| `DISM /ResetBase` (2.2) | 업데이트 제거 불가. 확보 용량 대비 복구 불가능성이 큼 |
| SSD 전체 조각 모음(서드파티 엔진) (2.10) | OS가 이미 매체별 최적화를 하며, 불필요한 쓰기로 수명 소모 |
| Microsoft 서비스·`\Microsoft\` 예약 작업 일괄 비활성화 (2.7, 2.8) | competitors.md 5.3-5 안티패턴. 업데이트·검색·Store 손상, 원인 파악 어려움 |

### 5.4 구현 원칙 (권고 공통)
1. **OS 기능 우선**: 같은 일을 하는 Windows 내장 경로(저장소 센스 핸들러, `defrag`, `DISM`, `powercfg`, `StartupApproved`, WinGet)가 있으면 직접 구현하지 않고 호출한다. 안전성과 업데이트 호환성이 높다.
2. **측정 가능한 효과만 주장**: 확보 용량은 정리 전후 여유 공간으로, 부팅 개선은 이벤트 ID 100으로, 상주 리소스는 프로세스 스냅숏 전후 비교로 보여 준다.
3. **모든 변경은 기록하고 되돌릴 수 있게**: 변경 전 값을 저장하고, 삭제처럼 되돌릴 수 없는 작업은 실행 전에 '되돌릴 수 없음'을 명시한다.
4. **관리자 권한 최소화**: 기본 UI는 일반 권한으로 실행하고, HKLM·서비스·시스템 폴더 작업만 별도 상승된 작업자 프로세스(또는 서비스)로 처리한다. 상주 서비스를 둘 경우 공격 표면이 되므로 IPC 인증과 코드 서명 검증을 설계에 포함한다.
5. **관리되는 PC·에디션 감지**: 도메인/Intune 관리 PC에서는 정책 관련 기능을 끄고, 에디션에서 효과 없는 설정은 노출하지 않는다.
6. **기능 업데이트 회귀 테스트**: Windows 11 기능 업데이트(연 1회)와 월간 누적 업데이트 후 레지스트리 경로·정책·AppX 목록이 바뀌었는지 검증하는 테스트 행렬(Win10 22H2, Win11 24H2, 25H2, ARM64)을 운영한다.

---

## 6. 참고 자료 (공식 문서, 재확인 필요)

> 문서 제목 기준으로 적었다. URL과 내용은 바뀔 수 있으므로 구현 전에 Microsoft Learn에서 다시 확인한다.

| 주제 | 문서 |
|---|---|
| 디스크 정리 | Microsoft Learn: `cleanmgr` 명령 문서 (https://learn.microsoft.com/windows-server/administration/windows-commands/cleanmgr) |
| 구성 요소 저장소 정리 | Microsoft Learn: 'Clean Up the WinSxS Folder', 'Determine the Actual Size of the WinSxS Folder' |
| 전송 최적화 | Microsoft Learn: 'Delivery Optimization reference', `Delete-DeliveryOptimizationCache` |
| 레지스트리 클리너 지원 정책 | Microsoft 지원: 'Microsoft support policy for the use of registry cleaning utilities' |
| 휴지통 API | Win32 API: `SHEmptyRecycleBinW`, `SHQueryRecycleBinW` |
| 서비스 제어 | Win32 API: Service Control Manager, `ChangeServiceConfig`, `sc.exe config` |
| 예약 작업 | Win32 API: Task Scheduler 2.0 (`ITaskService`), PowerShell `ScheduledTasks` 모듈 |
| 작업 집합 | Win32 API: `EmptyWorkingSet`, `SetProcessWorkingSetSize`, 'Working Set' 개념 문서 |
| 드라이브 최적화 | Microsoft Learn: `defrag` 명령, `Optimize-Volume` |
| 전원 구성 | Microsoft Learn: 'Powercfg command-line options', 'Power Setting GUIDs' |
| 진단 데이터 | Microsoft Learn: 'Configure Windows diagnostic data in your organization', 'Manage connections from Windows operating system components to Microsoft services' |
| WinGet | Microsoft Learn: 'Use WinGet to install and manage applications', `winget upgrade` |
| 드라이버 | Microsoft Learn: `PnPUtil` 명령 문서, 'Driver Store' |
| AppX | Microsoft Learn: `Remove-AppxPackage`, `Remove-AppxProvisionedPackage` |
| HAGS | Microsoft DirectX 개발자 블로그: 'Hardware Accelerated GPU Scheduling' (2020) |
| 시스템 복원 | Win32 API: `SRSetRestorePointW`, PowerShell `Checkpoint-Computer` |
| Windows 10 지원 종료·ESU | Microsoft Learn: 'Windows 10 Extended Security Updates (ESU) program', Microsoft 수명 주기 정책 문서 |
| 부팅 성능 이벤트 | Microsoft-Windows-Diagnostics-Performance 이벤트 로그(이벤트 ID 100) |
