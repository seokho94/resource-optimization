> **기준 시점: 2026-12 (작성일 2026-12-10). 웹 근거는 각 항목에 출처 URL과 확인 날짜를 적었다.**

# ADR-001: 코드 서명 없는 개인용 배포의 신뢰 모델

- 작업: RO-23 (상위: RO-21 M0 기반 구축)
- 상태: 채택
- 대체 대상: [security-and-release.md](../security-and-release.md) 7장 O-1·O-2, [roadmap.md](../../planning/roadmap.md) Q-6, 그리고 M-1.3·M-2.1·M-3.4가 Authenticode 서명자 지문에 기대던 부분
- 관련: [architecture.md](../architecture.md) 3.2절(IPC 인증), tech-stack.md 8.3절 R3

## 목차

1. [배경](#1-배경-q-6o-1o-3과-r3이-authenticode에-기대던-지점)
2. [결정](#2-결정)
3. [대체 신뢰 모델](#3-대체-신뢰-모델)
4. [남는 위험과 수용 근거](#4-남는-위험과-수용-근거)
5. [나중에 서명을 붙일 때의 전환 방법](#5-나중에-서명을-붙일-때의-전환-방법)
6. [영향받는 문서·작업 목록](#6-영향받는-문서작업-목록)

---

## 1. 배경: Q-6·O-1~O-3과 R3이 Authenticode에 기대던 지점

기존 설계는 "배포물에 Authenticode 서명이 있다"를 전제로 신뢰를 세웠다.

| 항목 | 기존 내용 | 서명에 기대던 지점 |
|---|---|---|
| Q-6 | 코드 서명 방식: Azure Trusted Signing 1순위, 불가 시 EV/OV + 클라우드 HSM | 서명 방식 선택 자체 |
| O-1 | Trusted Signing 가입 가능 여부(국내 법인 요건) | 서명 신원 확보 |
| O-2 | Trusted Signing 서명자 신원(EKU·Subject) 확정, `ISignerPolicy` 구현 | 서명자 지문·신원 허용 목록 |
| O-3 | `/DEPENDENTLOADFLAG` 링커 전달, 장치 맵 리디렉션 대응 | 서명과 무관(DLL 하이재킹 방어). **이 ADR로 바뀌지 않으며 M0 PoC에서 그대로 확인** |
| R3 | 상승 작업자 바이너리 교체·DLL 하이재킹 | UI가 작업자 실행 전 서명자 지문 확인(architecture.md 3.2절) |
| M-1.3 | 파이프 클라이언트 인증 | 상대 이미지의 `WinVerifyTrust` + 서명자 지문 허용 목록 |
| M-2.1 | 실행 전 서명자 지문 확인 | 작업자·업데이트 설치 파일·예약 정리기 |
| M-3.4 | 업데이트 설치 파일 확인 | SHA-256 + Authenticode |

사용자 답변으로 전제가 바뀌었다. 이 제품은 **개인이 자기 PC에서 쓰며**(법인·불특정 다수 배포 없음), **실행 파일은 원격 저장소에 올리지 않는다**. 따라서 O-1(가입 주체·예산)은 해소 불필요로 닫고, O-2는 서명자 신원 대신 해시 허용 목록으로 대체한다.

## 2. 결정

1. 배포물(exe·dll·설치 파일)에 **Authenticode 서명을 하지 않는다.**
2. 상승 작업자와 IPC 상대방은 **"`%ProgramFiles%\Nimbus\` 아래 관리자 전용 경로 + 빌드 시 생성한 SHA-256 허용 목록 + PID·세션·토큰 검사"** 로 확인한다(3장).
3. 신뢰 판정은 `IBinaryTrustVerifier` 인터페이스 뒤에 숨기고, 구현은 `HashAllowlistVerifier`로 시작한다. 나중에 `AuthenticodeThumbprintVerifier`를 추가할 수 있게 한다.
4. **다른 파일의 서명을 읽는 `WinVerifyTrust` 조회**(시작 프로그램 게시자 표시 등)는 그대로 구현한다. 이는 '자기 바이너리 신뢰'와 별개 기능이다.
5. **정의 파일 ECDSA P-256 서명은 유지한다**(M-3.5). 이는 Authenticode가 아니라 자체 키로 하는 서명이다. 개인 키는 로컬에서 만들고 커밋하지 않으며 공개 키만 코드에 넣는다.
6. 개발 중에는 Debug 빌드 전용 **개발 모드 플래그**를 쓰고 Release에서는 컴파일 제외한다(3.5절).
7. 원격 CI·CDN 배포는 쓰지 않는다. 빌드는 로컬 PowerShell 스크립트로 하고 결과물(artifacts/, 설치 파일)은 커밋하지 않는다. 따라서 해시 허용 목록의 신뢰 원점은 '내 PC에서 내가 한 빌드와 설치'다.

## 3. 대체 신뢰 모델

### 3.1 상승 작업자 실행 전 확인

UI가 `ShellExecuteEx(runas)`로 작업자를 올리기 **직전**에 아래를 모두 통과해야 한다. 하나라도 실패하면 실행하지 않고 감사 로그에 사유 코드를 남긴다.

| # | 검사 | 방법 | 막는 것 |
|---|---|---|---|
| W-1 | 경로 | 정규화한 전체 경로가 `%ProgramFiles%\Nimbus\` 아래인가(심볼릭 링크·정션·`\\?\`·8.3 이름 해소 후 비교) | 사용자 쓰기 경로의 가짜 작업자 |
| W-2 | 경로 ACL | 파일과 상위 폴더(`%ProgramFiles%\Nimbus` 포함)의 소유자가 SYSTEM·TrustedInstaller·Administrators이고, `Users`·`Authenticated Users`·`Everyone`·현재 사용자에게 쓰기·삭제·DACL 변경·소유권 변경 권한이 없는가 | 설치 후 파일 교체 |
| W-3 | 해시 | 파일을 `FILE_SHARE_READ`만으로 열어 둔 채 SHA-256을 계산해 `trust-manifest.json`의 값과 대조 | 변조·구버전 교체 |
| W-4 | 핸들 유지 | W-3에서 연 핸들을 닫지 않고 그 파일을 실행(확인과 실행 사이 교체 금지, M-2.2) | TOCTOU |
| W-5 | 허용 목록 무결성 | `trust-manifest.json` 자체가 W-1·W-2를 통과하는 위치에 있는가(3.3절) | 목록 변조 |
| W-6 | 실행 후 재확인 | 실행된 프로세스의 이미지 경로가 W-1 경로와 같고 PID가 `ShellExecuteEx`가 돌려준 값인가 | 경로 바꿔치기 |

### 3.2 파이프 상대방 인증

작업자(서버)가 UI(클라이언트)를, UI가 작업자를 서로 확인한다. 기존 M-1.3에서 '서명'만 '해시'로 바뀌고 나머지는 같다.

| # | 검사 | 방법 | 대상 |
|---|---|---|---|
| P-1 | PID | `GetNamedPipeClientProcessId` / `GetNamedPipeServerProcessId`가 기대 PID와 같은가 | 양방향 |
| P-2 | 프로세스 생성 시각 | `GetProcessTimes` 생성 시각이 기대값과 같은가(PID 재사용 방지) | 양방향 |
| P-3 | 세션 ID | `ProcessIdToSessionId`가 기대 세션과 같은가 | 양방향 |
| P-4 | 토큰 사용자 SID | 클라이언트 토큰 사용자 SID가 설치 시 기록한 UI 사용자 SID와 같은가 | 작업자→UI |
| P-5 | 토큰 상승 여부 | 작업자 토큰은 `TokenElevation`이 켜져 있어야 하고, UI 토큰은 꺼져 있어야 한다(제한 토큰·Low IL 거부) | 양방향 |
| P-6 | 이미지 경로 | `QueryFullProcessImageName`이 `%ProgramFiles%\Nimbus\` 아래 기대 파일명인가 + W-2 ACL | 양방향 |
| P-7 | 이미지 해시 | P-6 파일의 SHA-256이 `trust-manifest.json`과 같은가 | 양방향 |
| P-8 | 일회용 토큰 | 실행마다 만든 난수를 명령줄에는 SHA-256 해시만 넘기고, 연결 직후 원문을 받아 대조(재사용 거부) | UI→작업자 |
| P-9 | 이름 선점 방지 | 실행마다 GUID 파이프 이름 + `FILE_FLAG_FIRST_PIPE_INSTANCE`(M-1.2 그대로) | 서버 |

인증 전 5초 타임아웃, 실패 시 즉시 연결 종료, 사유는 `%ProgramData%\Nimbus\logs\`에 기록한다.

### 3.3 해시 허용 목록의 위치와 무결성

| 항목 | 내용 |
|---|---|
| 파일 | `%ProgramFiles%\Nimbus\trust-manifest.json` |
| 형식 | `{ "schemaVersion": 1, "buildId": "...", "files": { "Nimbus.Elevated.exe": "<sha256 hex>", ... } }` (파일명 → SHA-256). 설치 폴더 상대 경로만 허용하고 `..`·절대 경로 키는 거부 |
| 생성 | 로컬 빌드 스크립트가 publish 직후 `Nimbus.*.exe`·자체 DLL의 해시로 생성하고 설치 파일에 포함(`build/` 스크립트, M0 후속 작업) |
| 위치·권한 | 설치 폴더에 두어 Administrators·SYSTEM만 쓰게 한다(Inno Setup 설치 ACL 기본). 사용자 범위 설치 모드는 지원하지 않는다(상승 작업자를 항상 `%ProgramFiles%`에 두기 때문) |
| 자기 무결성 | 허용 목록 파일 자체는 해시로 보호할 수 없다(닭과 달걀). 대신 W-2의 ACL 검사를 '파일 + 상위 폴더'에 적용한다. 즉 **관리자 쓰기 권한이 있는 공격자만 목록을 바꿀 수 있고, 그 공격자는 범위 밖**이다(4장) |
| 포함 범위 | 상승 작업자·예약 정리기·UI·자체 DLL. 자체 포함 런타임 DLL은 같은 폴더에 있으므로 목록에 포함 |
| 갱신 | 재설치(업그레이드)가 목록과 바이너리를 함께 교체한다. 목록과 파일이 어긋나면 W-3 실패로 실행 거부 |

### 3.4 `IBinaryTrustVerifier` 설계

위치: `Nimbus.Core`(인터페이스·결과 타입), 구현은 `Nimbus.Platform.Windows`. 작업자(Native AOT)에서도 쓰므로 리플렉션·DI 컨테이너에 의존하지 않는다.

```csharp
public interface IBinaryTrustVerifier
{
    /// 실행 전 확인. 파일을 열어 둔 핸들을 결과에 담아 실행까지 유지한다.
    TrustResult VerifyFile(string fullPath, TrustPurpose purpose);

    /// 실행 중 프로세스 확인(파이프 상대방, 실행 직후 재확인).
    TrustResult VerifyProcess(int processId, TrustPurpose purpose);
}

public enum TrustPurpose { ElevatedWorker, ScheduledCleaner, UiClient, UpdateInstaller }

public readonly record struct TrustResult(
    bool IsTrusted,
    TrustFailure Failure,          // None, PathNotAllowed, AclNotAdminOnly, HashMismatch, NotInAllowlist, ManifestInvalid, ...
    string? ImagePath,
    string? Sha256,
    SafeFileHandle? PinnedHandle); // 호출자가 Dispose
```

| 구현 | 책임 | 시기 |
|---|---|---|
| `HashAllowlistVerifier` | W-1~W-6, P-6·P-7 수행. `trust-manifest.json` 로드·검증, SHA-256 계산, ACL 검사, 핸들 고정. PID·세션·토큰(P-1~P-5, P-8)은 IPC 계층이 하고 이미지 판단만 이 구현에 위임 | M0 |
| `AuthenticodeThumbprintVerifier` | `WinVerifyTrust`(`WINTRUST_ACTION_GENERIC_VERIFY_V2`) 성공 + 리프 인증서 지문 또는 서명자 신원이 내장 허용 목록에 있는지 확인. 경로·ACL·핸들 고정은 같은 공통 기반을 재사용 | 나중(5장) |
| `DevModeVerifier`(Debug 전용) | 3.5절 | Debug만 |

경로·ACL·핸들 고정은 서명 방식과 무관하므로 공통 기반 클래스로 둔다. 구현 간 차이는 '파일 내용이 신뢰할 만한가'의 판정뿐이다.

### 3.5 개발 중 신뢰 방법

- Debug 빌드는 개발 폴더(`artifacts\`)에서 실행하므로 W-1·W-2·W-3를 통과할 수 없다. 이때 `DevModeVerifier`가 환경 변수 `NIMBUS_DEV_TRUST=1`이 있을 때만 경로·해시 검사를 건너뛴다.
- 이 코드는 `#if DEBUG`로 감싸 **Release 어셈블리에 컴파일되지 않게** 한다. Release 빌드 스크립트는 산출물에서 `DevModeVerifier` 형식과 `NIMBUS_DEV_TRUST` 문자열이 없는지 검사한다.
- 개발 모드에서도 PID·세션·토큰 검사(P-1~P-5, P-8)는 유지해 IPC 로직은 그대로 검증한다.
- 개발 모드 사용은 로그에 `DEV-TRUST` 경고로 남긴다.

### 3.6 정의 파일 ECDSA 키

| 항목 | 내용 |
|---|---|
| 알고리즘 | ECDSA P-256 + SHA-256(M-3.5 그대로) |
| 생성 | 로컬 스크립트로 생성(`build/`). 개인 키는 `keys/`(`.gitignore`)에 두고 **커밋하지 않는다**. 암호 보호 파일 또는 DPAPI로 보관 |
| 공개 키 | `keyId`와 함께 `Nimbus.Definitions`의 내장 리소스에 넣는다(복수 키 지원, 교체 중첩) |
| 범위 확대 금지 | M-3.6 유지. 키가 유출돼도 정의 파일이 허용 루트·보호 목록을 넘지 못한다 |
| 백업 | 개인 키를 암호 보호해 PC 밖(외장 저장소 등)에 1부 더 보관 권장 |
| **키 분실 시 절차** | 1) 새 키 쌍을 만들고 새 `keyId`를 부여한다 2) 새 공개 키를 코드에 넣고 앱을 다시 빌드·설치한다(옛 키는 목록에서 제거) 3) 정의 파일을 새 키로 다시 서명한다. 설치된 앱은 옛 공개 키만 갖고 있어 새 정의 파일을 거부하므로 재설치가 필요하다. 개인용이라 영향은 본인 PC로 한정된다. 앱은 정의 파일 검증 실패 시 **마지막 정상 정의(또는 내장 기본 정의)** 로 계속 동작해야 하며 삭제 범위를 넓히는 방향으로 실패하지 않는다 |
| **키 유출 시** | 위 절차와 같이 새 키로 교체하고 옛 `keyId`를 앱의 폐기 목록에 넣는다 |

### 3.7 SmartScreen·Defender: 서명 없는 실행 파일의 예상 동작

| 상황 | 예상 동작 | 대응 |
|---|---|---|
| 내 PC에서 직접 빌드해 설치 | 파일에 인터넷 출처 표시(Mark of the Web)가 없으므로 SmartScreen이 개입하지 않을 가능성이 높다 `[확인 필요: 이 PC에서 실측]` | 설치 후 실행해 확인하고 결과를 M0 PoC 보고서에 적는다 |
| 다른 PC로 복사·내려받기 | SmartScreen은 '널리 알려진 파일 목록'에 없는 파일에 경고를 보이며, 평판이 없으면 위험도가 높게 표시된다 | 개인 소유 PC에서는 '추가 정보 → 실행'으로 진행하거나 파일 속성에서 차단 해제. 불특정 다수 배포는 범위 밖 |
| Microsoft Defender 백신 | 서명 없음 + 레지스트리·서비스·작업 스케줄러를 만지는 동작이 휴리스틱에 걸릴 수 있다 | 오탐 시 Microsoft 제출 포털로 제출. 탐지 회피 목적의 패킹·난독화 금지(security-and-release.md 3.3절 유지) |

근거(확인일 2026-12-10):

- SmartScreen은 내려받은 앱을 '알려진 악성 목록'과 '널리 알려지고 자주 내려받는 파일 목록'에 대조하고, 목록에 없으면 경고를 보인다. 평판이 없으면 높은 위험으로 표시한다. 인터넷 파일만 보호하며 내부 위치·UNC 공유는 보호하지 않는다. 오탐이라면 파일을 Microsoft에 제출해 검토받을 수 있다. 출처: <https://learn.microsoft.com/en-us/windows/security/operating-system-security/virus-and-threat-protection/microsoft-defender-smartscreen/> (페이지 갱신 2026-11-17, 확인 2026-12-10)
- `WinVerifyTrust`는 Authenticode 정책(`WINTRUST_ACTION_GENERIC_VERIFY_V2`)으로 파일 서명을 검증하고 반환값 0만 성공으로 취급한다. 따라서 시작 프로그램 게시자 표시 같은 '다른 파일 서명 조회'는 서명 없는 우리 앱에서도 그대로 쓸 수 있다. 출처: <https://learn.microsoft.com/en-us/windows/win32/api/wintrust/nf-wintrust-winverifytrust> (페이지 갱신 2025-08-15, 확인 2026-12-10)
- Mark of the Web 관련 동작은 위 페이지에 명시돼 있지 않아 일반 지식으로 적었고 `[확인 필요]`로 표시했다.

## 4. 남는 위험과 수용 근거

| # | 위험 | 서명 모델 대비 변화 | 수용 근거 |
|---|---|---|---|
| RR-1 | 관리자 권한 악성코드가 `%ProgramFiles%\Nimbus\`의 바이너리와 `trust-manifest.json`을 함께 바꾼다 | 서명 모델에서는 서명 없는 교체본이 거부됐으나 이제는 목록도 같이 바꾸면 통과 | **관리자 권한 악성코드는 범위 밖.** 관리자라면 이미 시스템을 직접 바꿀 수 있어 우리 작업자는 새 권한을 주지 못한다. 서명도 그 공격자가 검증 코드를 패치하면 무력화된다 |
| RR-2 | 같은 사용자 권한 악성코드가 UI 프로세스에 코드를 주입해 정상 채널로 명령 | 변화 없음(기존 M-1 잔여 위험) | M-1.5(열거형 명령·`targetId` 재해석·L1·L2 재평가)로 '제품이 원래 할 수 있는 안전한 변경'까지로 제한 |
| RR-3 | 빌드 PC가 감염돼 해시 목록이 악성 빌드 기준으로 생성 | 서명 키 유출 위험이 사라지는 대신 빌드 환경 신뢰가 원점이 됨 | 개인 PC에서 본인이 빌드·설치하므로 빌드 PC = 사용 PC. 해당 PC가 이미 침해됐다면 범위 밖 |
| RR-4 | 설치 과정(UAC 상승 후 파일 복사)을 사용자 권한 프로세스가 가로챔 | 서명 확인이 없어 설치 파일 교체 탐지 불가 | 설치 파일은 로컬에서 만든 것을 바로 실행하며 외부 배포 없음. 설치 후 3.1 검사가 다시 걸림. 빌드 스크립트가 설치 파일 SHA-256을 출력하므로 필요하면 수동 대조 |
| RR-5 | SmartScreen·Defender 경고·오탐 | 서명이 없어 평판이 없음 | 개인용·MOTW 없는 경로가 기본(3.7절). 사용자가 경고를 이해할 수 있는 본인이다 |
| RR-6 | 허용 목록과 실제 파일 불일치로 정상 실행 거부(가용성) | 해시는 엄격해 업데이트 중간 상태에서 쉽게 실패 | 실패 시 안전하게 실행 거부하고 사유 코드를 안내한다. 복구는 재설치. 보안보다 가용성이 낮아지는 방향이라 수용 |
| RR-7 | 개발 모드 플래그가 Release에 남는다 | 신규 | `#if DEBUG` 컴파일 제외 + Release 빌드 스크립트의 문자열·형식 검사로 방지(3.5절) |
| RR-8 | 정의 파일 개인 키 유출·분실 | 변화 없음 | M-3.6으로 피해 상한이 정해져 있고 3.6절 절차를 따른다 |
| RR-9 | 해시 목록은 '이 파일이 정품인가'만 보고 '신원'은 보지 않는다 | 서명이 주던 출처 신원 증명이 없음 | 출처가 곧 '내가 빌드한 것'이므로 신원 증명이 필요 없다. 외부 배포를 시작하면 5장으로 전환 |

## 5. 나중에 서명을 붙일 때의 전환 방법

불특정 다수에게 배포하거나 다른 사람 PC에 설치하게 될 때만 필요하다.

1. 서명 방식을 정한다(Azure Trusted Signing·OV/EV + 클라우드 HSM 등, security-and-release.md 3.1절 비교 유지). 기존 O-1·O-2를 다시 연다.
2. `AuthenticodeThumbprintVerifier`를 구현한다. 공통 기반(경로·ACL·핸들 고정)은 그대로 쓰고 판정부만 `WinVerifyTrust` + 서명자 지문(또는 서명자 신원) 허용 목록으로 바꾼다.
3. 빌드 스크립트에 서명 단계를 추가한다(`signtool` + RFC 3161 타임스탬프). 서명하면 파일 해시가 바뀌므로 서명 **후에** 해시 목록을 생성한다.
4. 전환 기간에는 두 구현을 묶어 **서명 OR 해시 허용 목록**을 허용하다가, 모든 배포물에 서명이 붙으면 해시 단독 경로를 끈다. 구현 선택은 설정이 아니라 빌드 상수로 고정한다(런타임에 약한 쪽으로 낮출 수 없게).
5. M-3.4(설치 파일: SHA-256 + 서명자 확인)와 업데이트 경로를 서명 기준으로 복원한다. 자체 업데이터·CDN은 그때 설계한다.
6. 문서의 3.1·3.2절 W-3·P-7을 '해시 또는 서명'으로 고치고 이 ADR을 '대체됨'으로 표시한다.

## 6. 영향받는 문서·작업 목록

| 대상 | 영향 | 처리 시점 |
|---|---|---|
| [security-and-release.md](../security-and-release.md) 2.2(M-1.3), 2.3(M-2.1), 2.4(M-3.4), 3장, 5장, 7장(O-1·O-2) | 서명 전제 문구를 이 ADR 참조로 바꿈 | 마지막 문서 정합성 작업(T25) |
| [architecture.md](../architecture.md) 3.2절(IPC 인증·작업자 실행) | '서명자 지문 확인' → `IBinaryTrustVerifier` | T25 |
| [tech-stack.md](../tech-stack.md) 8.3절 R3, 서명 관련 절 | 같음 | T25 |
| [roadmap.md](../../planning/roadmap.md) Q-6, RK-4, E-01-3 | Q-6 결정 완료, 완료 기준에서 서명 항목 조정 | T25 |
| `Nimbus.Core`·`Nimbus.Platform.Windows`·`Nimbus.Ipc`·`Nimbus.Elevated` | `IBinaryTrustVerifier`, `HashAllowlistVerifier`, IPC 인증 구현 | M0 구현 작업 |
| `build/` 스크립트 | `trust-manifest.json` 생성, 개발 모드 문자열 검사, 정의 키 생성, 서명 누락 게이트 제거 | M0 구현 작업 |
| `installer/` | 컴퓨터 범위 설치만, 폴더 ACL 기본 상속, 허용 목록 포함 | M0 구현 작업 |
| `.gitignore` | `keys/`·`artifacts/` 제외 확인 | M0 구현 작업 |
| O-3(`/DEPENDENTLOADFLAG` 등) | 변경 없음 | M0 PoC |
