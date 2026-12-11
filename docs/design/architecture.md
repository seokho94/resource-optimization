> **기준 시점: 2026-12 (작성일 2026-12-09). Windows API 동작·제약은 이 시점의 공개 문서 기준이며, 0주차 PoC(tech-stack.md 8.4절)로 확인한다. `[가정]` 표시는 아직 결정 근거가 없어 가정으로 둔 항목이다.**

# 시스템 아키텍처 설계: Windows PC 최적화 서비스

- 작업: RO-8 (상위: RO-2 PC 최적화 서비스 시스템 설계)
- 입력 자료: [기능 명세서(RO-6)](../planning/feature-spec.md), [기술 스택 선정(RO-7)](./tech-stack.md), [Windows 최적화 기법 조사(RO-4)](../research/optimization-techniques.md)
- 참조 표기: `F-06`, `C5`, `NFR-S3` 등은 feature-spec.md의 ID, `TS-4.2`는 tech-stack.md 4.2절, `R3`은 tech-stack.md 8.3절 리스크, `AD-n`은 이 문서의 아키텍처 결정(1.3절)을 뜻한다.
- 제품명은 **Nimbus**로 확정됐다(roadmap.md Q-5). 프로젝트·네임스페이스 접두사는 `Nimbus.`, 경로·파이프 이름도 같은 이름을 쓴다.

---

## 1. 아키텍처 개요와 설계 원칙

### 1.1 개요

제품은 **일반 권한으로 실행되는 UI 앱**과, 관리자 권한이 필요한 변경만 처리하는 **최적화 엔진 호스트**로 나뉜다. 최적화 로직(스캔·미리보기·적용·검증·롤백)은 호스트에 독립적인 라이브러리 `Nimbus.Engine`에 있고, 이 라이브러리를 아래 호스트들이 같은 코드로 실행한다.

| 호스트 | 권한 | 실행 시점 | 처리 범위 | 릴리스 |
|---|---|---|---|---|
| `Nimbus.Ui` (WPF) | 일반(Medium IL) | 사용자가 실행 | 모든 스캔, 사용자 범위 변경(HKCU, 사용자 폴더, 휴지통, 브라우저 캐시) | MVP |
| `Nimbus.Elevated` (Native AOT) | 관리자(High IL) | 적용 시점에 UAC 1회로 실행, 작업 후 종료 | 시스템 범위 변경(HKLM, 서비스, 시스템 폴더, 시스템 예약 작업, 복원 지점) | MVP |
| `Nimbus.Scheduled` (Native AOT) | 일반 또는 '가장 높은 권한' | 작업 스케줄러 트리거 | 위험도 '하' 삭제형 정리만(F-19) | MVP |
| `Nimbus.ServiceHost` (Windows Service) | LocalSystem + 서비스 SID | 상시(지연 시작) | `Nimbus.Elevated`와 같음 + 원격 정책 적용 | v2(B2B, F-38) |

모든 데이터는 로컬에 저장하고(NFR-S1), 클라우드는 배포물(앱·정의 파일) 전달, 라이선스, 동의한 텔레메트리만 맡는다.

### 1.2 설계 원칙

| # | 원칙 | 구체적 규칙 | 근거 |
|---|---|---|---|
| P-1 | **최소 권한** | UI는 항상 `asInvoker`로 실행한다. 관리자 권한은 시스템 범위 항목이 있는 적용 세션에만, 세션당 1회만 얻는다. 상승 프로세스는 상주하지 않고(MVP), 열거형 화이트리스트 명령만 받는다. 사용자 범위 변경은 상승 프로세스에서 하지 않는다(다른 관리자 계정으로 상승한 경우 HKCU가 달라지기 때문, 3.1절) | C6, NFR-S3 |
| P-2 | **UI와 권한 엔진 분리** | 뷰·뷰모델은 엔진을 인터페이스(`IEngineClient`)로만 호출한다. 시스템 범위 명령은 프로세스 경계(Named Pipe)를 넘어서만 실행된다. 상승 쪽은 UI가 보낸 값(경로, 변경 전 값)을 믿지 않고 `Nimbus.Core` 정책으로 다시 검증·캡처한다(이중 검증) | NFR-R8, TS-3.2 |
| P-3 | **모든 변경의 트랜잭션화·롤백** | Windows에는 레지스트리·서비스·파일을 묶는 트랜잭션이 없으므로(TxF/TxR은 사용 중단 권고 API라 쓰지 않음) **보상 트랜잭션(saga)**으로 구현한다. 항목마다 '변경 전 값 캡처 → 저널에 먼저 기록(flush) → 적용 → 검증 → 실패 시 보상(롤백)' 순서를 지킨다 | C5, C11, F-20 |
| P-4 | **읽기와 쓰기의 분리** | Scan은 어떤 상태도 바꾸지 않는다. 쓰기 API는 Apply/Rollback 단계에서만 호출할 수 있게 모듈 인터페이스를 나눈다(Scan 단계 컨텍스트에는 쓰기 객체를 주지 않음) | C1 |
| P-5 | **데이터로 범위를 넓힐 수 없음** | 정의 파일(정리 규칙 DB 등)은 서명 검증 후 쓰지만, 코드에 컴파일된 보호 목록과 허용 루트를 **넓힐 수 없다**(좁히기만 가능). 서명 키가 유출돼도 피해 범위가 제한된다 | NFR-R8, C10 |
| P-6 | **실패에 안전한 기본값** | 감지 실패 → 관리되는 PC로 간주(F-22), 저널 쓰기 실패 → 적용 안 함(C5), 서명 검증 실패 → 실행·로드 안 함, 정의 파일 로드 실패 → 이전 버전·내장 기본값 사용 | P1, F-22 |
| P-7 | **호스트 독립 엔진** | 엔진은 프로세스 모델(작업 단위 프로세스/서비스)을 모른다. v2에서 Windows Service 호스트를 추가해도 모듈 코드는 바뀌지 않는다 | TS-3.1 |

### 1.3 주요 아키텍처 결정

| ID | 결정 | 대안과 기각 사유 |
|---|---|---|
| AD-1 | MVP의 최적화 엔진은 **작업 단위 상승 프로세스**(`Nimbus.Elevated`)로 호스팅한다. Windows Service 호스트(`Nimbus.ServiceHost`)는 v2(B2B)에서 추가한다 | 상주 서비스: NFR-P4(상주 0개)·NFR-S3 위반, SYSTEM IPC 엔드포인트가 항상 열려 공격 표면이 큼(TS-3.1). 단, 컴포넌트 구조에는 서비스 호스트 자리를 미리 두고 3.3절에 설치·통신 방식을 정의한다 |
| AD-2 | 모듈(플러그인)은 **컴파일 시점에 등록되는 정적 모듈**로 만든다. 외부 DLL 동적 로드는 지원하지 않는다 | 동적 플러그인: Native AOT에서 불가, DLL 심기 공격 표면, 서명되지 않은 코드가 상승 프로세스에 들어올 위험. '확장'은 서명된 정의 파일(데이터)로 한다 |
| AD-3 | 변경 이력은 **세션 단위 JSON + 추가 전용 JSONL 저널**로 저장한다. SQLite는 쓰지 않는다 | SQLite: 네이티브 DLL(e_sqlite3) 동반으로 AOT 단일 파일·DLL 하이재킹 표면(R3)과 충돌, 보존량(최대 500세션)이 작아 색인 DB가 필요 없음. feature-spec F-20의 'JSON 레코드' 정의와도 일치. F-35(기간별 리포트, v1.x)에서 조회 성능 문제가 생기면 UI 쪽에만 SQLite 색인을 추가하는 것을 재검토 |
| AD-4 | 시스템 범위 이력·복구 플래그·정의 파일 기준본은 `%ProgramData%\Nimbus\`에 **쓰기는 관리자 전용 ACL**로 둔다 | 사용자 폴더에 두면 일반 권한 악성 코드가 변경 전 값을 조작해 롤백 시 임의 값을 HKLM에 쓰게 만들 수 있음 |
| AD-5 | IPC는 Named Pipe + 길이 접두 JSON(TS-4.2)을 쓰되, **양방향 인증**(작업자는 UI를, UI는 작업자를 확인)과 **토큰 해시 전달** 방식으로 보완한다(3.2절) | TS-4.2 원안은 토큰을 명령줄에 넣지 않아 작업자가 토큰을 검증할 기준이 없음. 해시만 명령줄로 넘기면 명령줄이 노출돼도 토큰은 안전하다 |

---

## 2. 컴포넌트 다이어그램

### 2.1 전체 구성

```mermaid
flowchart TB
    USER(["사용자"])

    subgraph MED["일반 권한 · Medium IL · 로그온 사용자"]
        UI["Nimbus.Ui (WPF)<br/>뷰 · 뷰모델"]
        UENG["엔진 호스트 · 사용자 범위<br/>Nimbus.Engine in-proc<br/>HKCU · 사용자 폴더 · 휴지통"]
        UPD["업데이트 에이전트<br/>UI 내장 · 상주 없음"]
        SCHU["스케줄러 실행기<br/>Nimbus.Scheduled · Native AOT"]
    end

    subgraph HIGH["관리자 권한 · High IL / SYSTEM"]
        EW["최적화 엔진 · 시스템 범위<br/>MVP: Nimbus.Elevated 작업 단위 프로세스"]
        SVC["최적화 엔진 · Windows Service<br/>v2: Nimbus.ServiceHost (SYSTEM)"]
    end

    subgraph LIB["공유 라이브러리 · 모든 호스트에 정적 포함"]
        CORE["Nimbus.Core<br/>정책 · 보호 목록 · 경로 검증 · IPC 계약"]
        MREG["모듈 레지스트리<br/>컴파일 시점 등록 모듈 F-02 ~ F-26"]
        TXN["트랜잭션 실행기<br/>저널 · 검증 · 보상 롤백"]
        LOGC["로깅<br/>파일 로그 · ETW EventSource"]
        DEFL["정의 파일 로더<br/>ECDSA 서명 검증"]
    end

    subgraph STORE["로컬 저장소"]
        UHIST[("변경 이력 · 사용자 범위<br/>LocalAppData/history")]
        MHIST[("변경 이력 · 백업 · 시스템 범위<br/>ProgramData/history · 관리자 쓰기 전용")]
        CFG[("설정 · 스캔 캐시 · 로그<br/>LocalAppData")]
        DEFS[("정의 파일<br/>정리 규칙 DB · 설명 DB · 매핑 표")]
    end

    subgraph WIN["Windows"]
        TS["작업 스케줄러"]
        SR["시스템 복원 SRSetRestorePointW"]
        OSR["레지스트리 · 서비스 · 파일 시스템 · 예약 작업"]
        WG["WinGet COM API"]
    end

    subgraph CLOUD["(선택) 클라우드 백엔드"]
        CDN["CDN<br/>서명된 매니페스트 · 설치 파일 · 정의 파일"]
        LIC["라이선스 SaaS"]
        TEL["크래시 · 텔레메트리<br/>동의 시에만"]
        CON["B2B 관리 콘솔<br/>v2 가정"]
    end

    USER --> UI
    UI --> UENG
    UI ==>|"runas · UAC 1회<br/>Named Pipe: ACL · PID · 해시 허용 목록 · 토큰"| EW
    UI -.->|"v2: 서비스 파이프"| SVC
    UI -.->|"일반 권한에서 호출"| WG
    UI --> UPD
    UPD -.->|"HTTPS"| CDN
    UI -.->|"HTTPS"| LIC
    UI -.->|"동의 시"| TEL
    SVC -.->|"v2: 아웃바운드 HTTPS · mTLS"| CON

    TS --> SCHU
    UI -->|"등록 · 사용 안 함 전환"| TS

    UENG --> MREG
    EW --> MREG
    SVC --> MREG
    SCHU --> MREG
    MREG --> TXN
    MREG --> CORE
    MREG --> DEFL
    TXN --> CORE
    TXN --> LOGC

    UENG --> UHIST
    UENG --> CFG
    EW --> MHIST
    EW --> SR
    SVC --> MHIST
    SCHU --> UHIST
    DEFL --> DEFS
    UPD --> DEFS

    UENG --> OSR
    EW --> OSR
    SCHU --> OSR
```

### 2.2 컴포넌트 책임

| 컴포넌트 | 책임 | 하지 않는 것 |
|---|---|---|
| **Nimbus.Ui** | 화면, 사용자 입력, 스캔 실행, 미리보기(ChangePlan) 표시, 사용자 범위 적용, 상승 작업자 실행·연결, 이력 화면, WinGet 호출(F-12) | 관리자 권한 획득·유지, HKLM·서비스 직접 변경 |
| **Nimbus.Engine (사용자 범위 호스트)** | UI 프로세스 안에서 사용자 범위 모듈의 Scan~Rollback 실행 | 시스템 범위 항목 실행(요청 시 `NotPermittedInHost` 오류) |
| **Nimbus.Elevated** | 시스템 범위 명령 배치 실행, 복원 지점 생성, 시스템 범위 변경 전 값 캡처·저장, 복구 플래그 처리, 검증된 정의 파일을 `%ProgramData%`에 기준본으로 복사 | UI·창 표시, 네트워크 접속, 임의 경로·임의 명령 실행, HKCU 변경 |
| **Nimbus.ServiceHost (v2)** | `Nimbus.Elevated`와 같은 명령 처리 + 관리 콘솔 정책 수신. 명령 처리부(`CommandDispatcher`)는 `Nimbus.Elevated`와 공유 | MVP에서 설치되지 않음 |
| **스케줄러 (Nimbus.Scheduled + 작업 스케줄러)** | F-19 예약 정리. 작업 스케줄러에 `\Nimbus\ScheduledCleanup` 1개 등록, 트리거 시 조건·라이선스·서명 확인 후 위험도 '하' 삭제형 항목만 실행 | 설정 변경형 모듈 실행(시작 프로그램·프라이버시·서비스·앱 업데이트), 상주 |
| **모듈 레지스트리** | 모듈 목록과 기술자(ModuleDescriptor: ID, 범위, 위험도, 롤백 가능 여부, 필요 권한, 호스트 허용 목록)를 소스 생성기로 등록, 호스트별로 실행 가능한 모듈만 노출 | 런타임 플러그인 로드(AD-2) |
| **트랜잭션 실행기** | 세션·항목 상태 머신, 저널 기록, Verify 호출, 실패 시 자동 롤백, 중단 세션 복구 | 모듈별 변경 로직 |
| **Nimbus.Core** | 보호 목록, 허용 루트, 경로 정규화·재분석 지점 검사, 관리되는 PC 정책(C8), IPC 메시지 계약, 이력 스키마 | OS 호출(플랫폼 계층 `Nimbus.Platform.Windows`가 담당) |
| **변경 이력 저장소** | 세션 JSON, 저널 JSONL, 백업 레코드, 색인 파일 쓰기·읽기, 보존 기간 정리, 손상 파일 격리(`corrupt\`) | 암호화(로컬 전용, OS ACL로 보호) |
| **로깅** | 호스트별 롤링 파일 로그(7일), ETW 성능 마커(NFR-P3), 오류 코드 매핑 | 텔레메트리 전송(동의한 경우 별도 모듈이 집계 지표만 전송, NFR-S2) |
| **업데이트 에이전트** | UI 실행 시 하루 1회 이하 매니페스트 확인, 앱 업데이트 알림·설치, 정의 파일 무중단 교체(7장) | 상주·백그라운드 서비스, 강제 설치 |
| **클라우드 백엔드(선택)** | CDN 정적 배포, 라이선스(3PC·30일 유예), 크래시 보고(동의 시), v2 B2B 콘솔 | 스캔 결과·변경 이력 수집(NFR-S1) |

---

## 3. 프로세스·권한 모델

### 3.1 UAC 처리

| 항목 | 규칙 |
|---|---|
| UI 매니페스트 | `requestedExecutionLevel = asInvoker`. 관리자 계정이 '관리자 권한으로 실행'해도 UI는 시작 시 토큰 상승 여부를 확인해 **상승 상태면 경고 후 일반 권한으로 재실행**(`explorer.exe` 토큰 기반 재실행은 하지 않고 안내만, `[가정]` PoC로 방법 결정) |
| 작업자 매니페스트 | `requireAdministrator`, `uiAccess=false` |
| 상승 시점 | 미리보기에서 '적용'을 누른 뒤, 세션의 시스템 범위 항목이 1개 이상일 때 **세션당 1회**. 스캔 단계에서는 상승하지 않는다(시스템 폴더 크기는 '관리자 권한이 있으면 추가 확인 가능'으로만 표시, F-01). 예외: F-17 TPM 조회처럼 사용자가 '관리자 권한으로 확인'을 누른 경우 |
| 실행 방법 | `ShellExecuteEx`(`lpVerb="runas"`, `SEE_MASK_NOCLOSEPROCESS`)로 실행하고 반환된 프로세스 핸들로 작업자 PID를 얻는다. 실행 전 UI가 `IBinaryTrustVerifier`로 경로·ACL·SHA-256 허용 목록을 확인한다(R3, [ADR-001](./decisions/adr-001-unsigned-trust-model.md) 3.1절. 코드 서명은 하지 않는다. 서명 방식은 '향후 배포 시' security-and-release.md 3.1절) |
| UAC 거부 | `ERROR_CANCELLED(1223)` → 시스템 범위 항목을 '권한 없음으로 건너뜀'으로 표시하고 사용자 범위 항목은 계속(C6) |
| 표준 사용자 + 관리자 자격 증명 입력 | 작업자는 **다른 사용자 계정**으로 실행된다. 그래서 (1) 작업자는 HKCU·사용자 폴더를 바꾸지 않고, (2) 파이프 ACL은 작업자 자신이 아니라 **UI 사용자 SID**(명령줄 인수)를 허용하며, (3) 시스템 범위 이력은 계정과 무관한 `%ProgramData%`에 쓴다 |
| 작업자 실행 위치 | 컴퓨터 범위 설치: `%ProgramFiles%\Nimbus\`. 사용자 범위 설치는 지원하지 않는다(ADR-001 3.3절). 사용자 쓰기 가능 경로의 작업자는 실행하지 않는다. [향후 배포 시: 서명 확인한 작업자를 `%ProgramFiles%\Nimbus\`로 복사하는 사용자 범위 설치를 다시 열 수 있다(원안 R3)] |
| 작업자 수명 | 배치 완료 후 UI가 `Shutdown` 전송 → 종료. UI 연결이 끊기거나 유휴 60초면 스스로 종료(세션 진행 중에는 UI가 사용자 범위 항목을 처리하는 동안에도 15초마다 `Heartbeat`를 보낸다). 진행 중 항목은 저널 상태에 따라 보상 처리 후 종료 |
| DLL 탐색 제한 | 작업자 시작 직후 `SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32)`, 단일 파일 AOT로 동반 DLL 없음 |

### 3.2 IPC 인증 (UI ↔ Nimbus.Elevated)

#### 3.2.1 명령줄 인수

```
Nimbus.Elevated.exe --pipe <GUID> --ui-pid <PID> --ui-start <프로세스 시작 FILETIME>
                 --ui-sid <S-1-5-21-...> --token-hash <SHA-256(token), base64url>
```

- 토큰(256비트, `RandomNumberGenerator`)의 **원문은 명령줄에 넣지 않는다**. 같은 사용자의 다른 프로세스가 명령줄을 읽을 수 있으므로 해시만 넘기고 원문은 파이프로만 보낸다(AD-5).
- `--ui-start`는 PID 재사용 공격을 막기 위해 PID와 함께 프로세스 생성 시각을 비교하는 데 쓴다.

#### 3.2.2 파이프 생성(작업자 = 서버)

| 설정 | 값 | 목적 |
|---|---|---|
| 이름 | `\\.\pipe\Nimbus.elev.<GUID>` (실행마다 새 GUID) | 이름 예측·선점 방지 |
| 플래그 | `FILE_FLAG_FIRST_PIPE_INSTANCE`, `PIPE_REJECT_REMOTE_CLIENTS`, 최대 인스턴스 1 | 파이프 선점(squatting)·원격 접속 차단, 두 번째 클라이언트 차단 |
| DACL | `D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGW;;;<ui-sid>)` | SYSTEM·Administrators·UI 사용자만 접근. Everyone·Anonymous 없음 |
| SACL(무결성 레이블) | `S:(ML;;NW;;;ME)` | High IL 프로세스가 만든 객체는 기본으로 Medium 쓰기가 막히므로 **Medium 쓰기만 명시적으로 허용**. Low IL(브라우저 샌드박스 등)은 차단 |

#### 3.2.3 연결 시 양방향 검증

```mermaid
sequenceDiagram
    autonumber
    participant UI as Nimbus.Ui (Medium)
    participant W as Nimbus.Elevated (High)
    UI->>UI: 작업자 파일 경로·ACL·SHA-256 허용 목록 확인(IBinaryTrustVerifier)
    UI->>W: ShellExecuteEx runas · 인수에 pipe GUID · UI PID · 토큰 해시
    Note over UI,W: UAC 동의 화면 (거부 시 1223 → 시스템 항목 건너뜀)
    W->>W: 파이프 생성 · DACL · Medium 레이블 · 첫 인스턴스 전용
    UI->>W: 파이프 연결
    W->>W: GetNamedPipeClientProcessId == UI PID 그리고 생성 시각 일치
    W->>W: ProcessIdToSessionId 일치 · 클라이언트 토큰 SID == ui-sid
    W->>W: 클라이언트 이미지 경로·ACL·SHA-256 허용 목록(IBinaryTrustVerifier)
    UI->>UI: GetNamedPipeServerProcessId == ShellExecuteEx로 얻은 PID
    UI->>W: Hello · 토큰 원문 · 프로토콜 버전
    W->>W: SHA-256(토큰) == token-hash 고정 시간 비교
    W-->>UI: HelloAck · 서버 nonce · 허용 명령 목록
    loop 명령마다
        UI->>W: Request · seq 증가 · 명령 열거형 · 인수
        W->>W: 명령 화이트리스트 · Nimbus.Core 정책 재검증
        W-->>UI: Progress 여러 건 · Result 1건
    end
    UI->>W: Shutdown
    W-->>UI: Bye 후 종료
```

- 하나라도 실패하면 작업자는 **즉시 연결을 끊고 종료**하며 이유를 `%ProgramData%\Nimbus\logs\`에 남긴다. 재시도는 UI가 새 GUID·새 토큰으로 처음부터 한다.
- `seq`가 1씩 증가하지 않는 메시지, 최대 크기(1 MiB) 초과 메시지, 알 수 없는 필드가 있는 메시지는 거부한다(`System.Text.Json` 소스 생성기 + `UnmappedMemberHandling.Disallow`).

#### 3.2.4 위협 모델과 한계

| 위협 | 대응 |
|---|---|
| 다른 사용자·원격·Low IL 프로세스가 파이프 접속 | DACL, `PIPE_REJECT_REMOTE_CLIENTS`, 무결성 레이블 |
| 악성 프로세스가 같은 이름 파이프를 먼저 만들어 UI를 속임 | 이름이 실행마다 무작위, UI가 서버 PID를 확인(`GetNamedPipeServerProcessId`) |
| PID 재사용 | PID + 프로세스 생성 시각 비교 |
| 같은 사용자 권한의 악성 코드가 UI에 코드를 주입 | **완전히 막을 수 없다**(같은 사용자·같은 IL). 그래서 작업자는 '혼동된 대리인'이 되지 않도록 **열거형 화이트리스트 명령만 받고, 모든 대상·경로를 컴파일된 허용 루트·보호 목록으로 다시 검증**한다. UI가 탈취돼도 할 수 있는 일은 '제품이 원래 할 수 있는 안전한 변경'으로 제한된다 |
| UI가 보낸 '변경 전 값' 조작 | 작업자는 시스템 범위 변경 전 값을 **스스로 캡처**해 관리자 쓰기 전용 `%ProgramData%`에 저장하고, 롤백 시에도 자신의 저장본만 쓴다 |
| 심볼릭 링크·정션으로 삭제 대상 바꿔치기(TOCTOU) | 3.4절 파일 삭제 규칙 |

#### 3.2.5 명령 화이트리스트(MVP)

| 명령 | 대응 기능 | 비고 |
|---|---|---|
| `CreateRestorePoint` / `EndRestorePoint` | F-21 | 설명 문자열은 작업자가 생성(UI 입력 미사용) |
| `ApplyBatch` / `RollbackItems` | 시스템 범위 모듈 전체 | 항목은 `{moduleId, operation, targetId, params}`. `targetId`는 스캔에서 얻은 식별자이며 작업자가 재해석·재검증 |
| `CleanSystemTemp`, `CleanWer`, `CleanUpdateDownload`, `CleanDeliveryOptimization`, `StartComponentCleanup` | F-02, F-03 | 경로를 인수로 받지 않음(허용 루트 고정) |
| `SetStartupApprovedMachine`, `SetTaskEnabled` | F-06, F-07 | `\Microsoft\` 작업 경로 거부 |
| `RunDefragOptimize`, `SetScheduledDefragEnabled` | F-23 | `/O` 외 옵션 없음 |
| `RestoreRiskySetting` | F-17 | WU·Defender 기본값 복원만 |
| `RegisterScheduledCleanup` | F-19 | 최상위 권한 예약 작업 등록 + `%ProgramData%` 예약 설정 저장 |
| `ProcessRecoveryFlags` | NFR-R5 | 중단된 서비스 상태 복구 |
| `QueryElevatedInfo` | F-17, 시스템 폴더 크기 | 읽기 전용 |
| `InstallDefinitions` | 7장 | 서명·버전 검증 후 `%ProgramData%` 기준본 갱신 |

### 3.3 서비스 설치·통신 (v2, `Nimbus.ServiceHost`)

MVP는 서비스를 설치하지 않는다(AD-1). v2 B2B에서 추가할 때의 규칙을 미리 정해 두어 MVP 코드가 이 구조를 막지 않게 한다.

| 항목 | 규칙 |
|---|---|
| 설치 | Inno Setup(또는 v2 MSI)이 컴퓨터 범위 설치 시에만 `sc create`에 해당하는 `CreateService` 호출. 시작 유형 '자동(지연 시작)', 실행 계정 `LocalSystem`, `SERVICE_SID_TYPE_UNRESTRICTED`로 서비스 SID(`NT SERVICE\NimbusSvc`) 부여, 필요한 권한만 남기도록 `SERVICE_CONFIG_REQUIRED_PRIVILEGES_INFO` 설정(`SeBackupPrivilege`, `SeRestorePrivilege`, `SeShutdownPrivilege` 등 목록은 v2 설계에서 확정) |
| 복구 | 서비스 실패 시 재시작 2회 후 중지(`SERVICE_CONFIG_FAILURE_ACTIONS`). 서비스 시작 시 `ProcessRecoveryFlags`를 먼저 실행 |
| 통신 | 고정 이름 파이프 `\\.\pipe\Nimbus.svc`. DACL은 SYSTEM·Administrators + `INTERACTIVE`(대화형 사용자) 연결 허용, `PIPE_REJECT_REMOTE_CLIENTS`. 클라이언트 검증은 3.2.3절과 같다(PID·세션·서명). 토큰 대신 **클라이언트 토큰의 상승 여부와 그룹**으로 명령별 권한을 구분: 일반 사용자는 읽기·자기 세션 사용자 범위 명령만, 시스템 범위 변경은 사용자의 명시 동의 UI(보안 데스크톱 대체로 `CredUIPromptForWindowsCredentials` 또는 UAC 상승한 UI 인스턴스) 후에만 `[가정]` |
| 관리 콘솔 | 서비스가 아웃바운드 HTTPS(mTLS, 장치 인증서)로 정책을 가져온다. 인바운드 포트를 열지 않는다(9장) |
| 제거 | 제거 프로그램이 서비스 중지 → `DeleteService` → 파이프·파일 정리 |

### 3.4 파일 삭제 안전 규칙(상승 프로세스 공통)

일반 사용자가 쓸 수 있는 시스템 폴더(`C:\Windows\Temp` 등)를 관리자 권한으로 지우는 작업은 링크를 이용한 임의 파일 삭제 취약점의 대표 경로다. 다음을 모두 지킨다.

1. 허용 루트는 `Nimbus.Core`에 컴파일된 목록만 쓴다(예: `%WINDIR%\Temp`, `%WINDIR%\SoftwareDistribution\Download`, `%ProgramData%\Microsoft\Windows\WER\ReportArchive`·`ReportQueue`). 정의 파일은 이 루트 아래의 하위 범위·경과일 필터만 지정할 수 있다(P-5).
2. 디렉터리·파일을 **핸들로 열고**(`FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS`) 재분석 지점이면 건너뛴다. 하위 탐색은 열린 디렉터리 핸들 기준(`NtQueryDirectoryFile` 또는 `GetFileInformationByHandleEx`)으로 한다.
3. 삭제 직전 `GetFinalPathNameByHandle`로 최종 경로가 허용 루트 안인지 다시 확인하고, **같은 핸들로** 삭제(`FileDispositionInfoEx`, `FILE_DISPOSITION_FLAG_DELETE | POSIX_SEMANTICS`)한다. 경로 문자열로 다시 열어 지우지 않는다.
4. 하드 링크 수가 1보다 큰 파일(`FILE_STANDARD_INFO.NumberOfLinks > 1`)은 지우지 않는다.

---

## 4. 최적화 모듈 공통 생명주기

### 4.1 모듈 인터페이스

> 상세 시그니처·데이터 모델은 [modules.md](./modules.md) 1~2장이 기준이다(RO-9에서 `Preview`→`PreviewAsync`, `ChangePlan`→`ChangeSet`, `PlanItem`→`PlannedChange`로 이름을 바꾸고 `ReadStateAsync`·`RollbackRequest`를 추가함, modules.md 0.3절).

```csharp
// Nimbus.Engine — 모든 모듈이 구현한다. 단계별 컨텍스트가 달라 Scan에서는 쓰기 API에 접근할 수 없다(P-4).
public interface IOptimizationModule
{
    ModuleDescriptor Descriptor { get; }   // Id("F-06"), Scope(User|Machine|Both), Risk, RollbackKind(Full|Partial|None), AllowedHosts

    Task<ScanResult> ScanAsync(ReadOnlyScanContext ctx, CancellationToken ct);
    ChangePlan Preview(ScanResult scan, Selection selection, PolicyContext policy);   // 순수 함수, OS 호출 없음

    Task<BackupRecord> CaptureAsync(PlanItem item, MutationContext ctx, CancellationToken ct);   // 변경 전 값
    Task<ApplyOutcome> ApplyAsync(PlanItem item, MutationContext ctx, CancellationToken ct);
    Task<VerifyOutcome> VerifyAsync(PlanItem item, BackupRecord before, MutationContext ctx, CancellationToken ct);
    Task<RollbackOutcome> RollbackAsync(BackupRecord before, ExpectedState after, MutationContext ctx, CancellationToken ct);
}
```

| 단계 | 입력 → 출력 | 규칙 |
|---|---|---|
| **Scan** | 시스템 상태 → `ScanResult`(후보 항목, 대상 식별자, 현재 값 요약, 예상 효과) | 읽기 전용(C1). 스캐너별 60초 제한·취소 1초 안 응답(F-01). 결과는 스캔 캐시에 저장(5.4절) |
| **Preview** | `ScanResult` + 사용자 선택 + 정책 → `ChangePlan` | 항목별 위험도, 롤백 종류, 필요 권한, '되돌릴 수 없음' 여부, 보호 목록·관리되는 PC 판정(C2·C3·C8·C10). 계획 전체의 `planHash`(SHA-256)를 계산해 적용 시 스캔 이후 대상이 바뀌지 않았는지 확인 |
| **Apply** | `ChangePlan` → 항목별 `ApplyOutcome` | 세션 시작 → (시스템 설정 변경 포함 시) 복원 지점 → 항목마다 Capture → 저널 `prepared` flush → Apply → 저널 `applied`. 항목 오류는 격리(C11) |
| **Verify** | 적용 결과 → `VerifyOutcome` | 값을 다시 읽어 기대값과 비교(F-10 상세 5). 삭제형은 대상 부재·여유 공간 변화로 확인. 실패하면 해당 항목 자동 롤백(6.3절) |
| **Rollback** | `BackupRecord` + 기대한 변경 후 값 → `RollbackOutcome` | 현재 값이 변경 후 값과 다르면 충돌로 보고하고 사용자 확인을 받는다(F-20 상세 4). 롤백도 새 세션으로 기록 |

### 4.2 항목 상태 머신

```mermaid
stateDiagram-v2
    [*] --> Planned
    Planned --> Skipped: 보호 목록 · 권한 거부 · 정책 잠금
    Planned --> Prepared: 변경 전 값 캡처 · 저널 flush 성공
    Planned --> Failed: 저널 쓰기 실패 (적용 안 함, C5)
    Prepared --> Applied: 변경 성공
    Prepared --> Compensating: 변경 중 예외
    Applied --> Verified: 재확인 일치
    Applied --> Compensating: 재확인 불일치
    Compensating --> RolledBack: 보상 성공
    Compensating --> NeedsAttention: 보상 실패
    Verified --> RolledBack: 사용자 롤백
    RolledBack --> [*]
    Verified --> [*]
    Skipped --> [*]
    Failed --> [*]
    NeedsAttention --> [*]
```

- `NeedsAttention`은 결과 화면과 이력에 '수동 복구 필요'와 복구 방법(설정 앱 위치·변경 전 값)을 표시한다.
- 삭제형 항목은 `Prepared`에서 '삭제 대상 목록·크기'만 기록하고, `Verified` 이후 롤백 전이가 없다(`RollbackKind.None`).

### 4.3 시퀀스 다이어그램: Scan → Preview → Apply → Verify → Rollback

`모듈`은 사용자 범위 항목이면 UI 프로세스 안의 엔진, 시스템 범위 항목이면 `Nimbus.Elevated` 안의 엔진에서 실행된다. 두 경우 모두 같은 트랜잭션 실행기·저널 규칙을 따른다.

```mermaid
sequenceDiagram
    autonumber
    actor U as 사용자
    participant UI as Nimbus.Ui
    participant M as 모듈 (엔진)
    participant J as 변경 저널 · 이력 저장소
    participant W as Nimbus.Elevated
    participant SR as 시스템 복원
    participant OS as Windows

    rect rgb(235, 245, 255)
    Note over U,OS: Scan (읽기 전용)
    U->>UI: 스캔 시작
    UI->>M: ScanAsync
    M->>OS: 상태 읽기 (레지스트리 · 파일 · 예약 작업)
    M-->>UI: ScanResult
    UI->>J: 스캔 캐시 저장
    end

    rect rgb(240, 255, 240)
    Note over U,OS: Preview
    U->>UI: 항목 선택
    UI->>M: Preview (선택 · 정책 컨텍스트)
    M-->>UI: ChangePlan · 위험도 · 롤백 종류 · 필요 권한 · planHash
    UI->>U: 미리보기 표시 (방패 아이콘 · 되돌릴 수 없음 배지)
    U->>UI: 적용 승인
    end

    rect rgb(255, 248, 235)
    Note over U,OS: Apply
    UI->>J: 세션 시작 기록 (sessionId · planHash)
    opt 시스템 범위 항목 포함
        UI->>W: runas 실행 · 인증 (3.2절)
        UI->>W: ApplyBatch (시스템 범위 항목)
        W->>W: 화이트리스트 · 보호 목록 · 허용 루트 재검증
        opt 시스템 설정 변경 포함 (6.1절)
            W->>SR: SRSetRestorePointW BEGIN_SYSTEM_CHANGE
            SR-->>W: 순번 또는 실패
            W-->>UI: 실패 시 사용자 선택 요청
        end
    end
    loop 항목마다 (사용자 범위는 UI 내 엔진, 시스템 범위는 W 내 엔진)
        M->>OS: 변경 전 값 캡처
        M->>J: prepared 기록 · FlushFileBuffers
        alt 저널 쓰기 실패
            M-->>UI: Failed · 적용 안 함 (C5)
        else 저널 기록 성공
            M->>OS: 변경 적용
            M->>J: applied 기록
            Note over M,OS: Verify
            M->>OS: 값 다시 읽기
            alt 검증 일치
                M->>J: verified 기록
            else 불일치 또는 적용 중 예외
                M->>OS: 변경 전 값으로 복원 (자동 롤백)
                M->>J: rolledBack 또는 needsAttention 기록
            end
        end
    end
    opt 복원 지점을 시작한 경우
        W->>SR: END_SYSTEM_CHANGE
    end
    W-->>UI: 항목별 결과 · 종료
    UI->>J: 세션 종료 기록 (여유 공간 전후 포함)
    UI->>U: 결과 화면 (성공 · 건너뜀 · 실패 사유)
    end

    rect rgb(255, 238, 238)
    Note over U,OS: Rollback (사용자 요청)
    U->>UI: 항목 · 세션 · 전체 롤백 선택
    UI->>J: 롤백 세션 시작
    UI->>M: RollbackAsync (백업 레코드 · 기대 변경 후 값)
    M->>OS: 현재 값 읽기
    alt 현재 값이 변경 후 값과 다름
        M-->>UI: 충돌 보고
        UI->>U: 이후 다른 곳에서 바뀜 · 그래도 되돌릴까요
        U->>UI: 확인 또는 건너뜀
    end
    M->>OS: 변경 전 값 복원
    M->>OS: 복원 결과 재확인
    M->>J: 롤백 결과 기록
    UI->>U: 롤백 결과 · 필요 시 시스템 복원 안내
    end
```

### 4.4 세션 실행 순서 규칙

1. 같은 세션 안의 실행 순서는 권한 범위가 아니라 feature-spec F-01 상세 5의 **범주 순서(정크 → 프라이버시 → 시작 프로그램)**를 따른다. 작업자는 세션 시작 시 한 번만 실행해 세션 끝까지 연결을 유지하므로 범주가 바뀌어도 UAC는 1회다.
2. 서비스 중지를 포함하는 항목(F-03 다운로드 원본)은 **'복구 플래그 기록 → 서비스 중지 → 삭제 → finally에서 원래 상태로 재시작 → 플래그 제거'**를 하나의 원자 단위로 실행한다(6.3절).
3. 한 세션의 항목 수 상한 없음. 단, 작업자 배치는 항목당 진행률을 보내고 UI가 '취소'를 누르면 **현재 항목까지 마치고** 나머지를 `Skipped`로 처리한다(적용 중 항목을 중간에 끊지 않음).

---

## 5. 데이터 저장 설계

### 5.1 저장 위치

| 위치 | 내용 | 쓰기 주체 | ACL |
|---|---|---|---|
| `%ProgramFiles%\Nimbus\` | 실행 파일(UI, Elevated, Scheduled), 내장 기본 정의 파일(`defs-baseline\`) | 설치 프로그램 | 기본(관리자 쓰기, 사용자 읽기·실행) |
| `%LocalAppData%\Nimbus\settings.json` | 사용자 설정 | UI | 사용자 프로필 기본 ACL |
| `%LocalAppData%\Nimbus\history\` | **사용자 범위** 세션·저널·백업, 세션 색인 | UI 엔진, Nimbus.Scheduled(사용자 범위) | 사용자 프로필 기본 ACL |
| `%LocalAppData%\Nimbus\cache\` | 스캔 결과 캐시, WinGet 조회 캐시, 부팅 시간 기준값 | UI | 사용자 프로필 기본 ACL |
| `%LocalAppData%\Nimbus\defs\` | UI가 내려받은 정의 파일(서명 포함) | 업데이트 에이전트 | 사용자 프로필 기본 ACL |
| `%LocalAppData%\Nimbus\logs\` | UI 로그(7일 롤링) | UI | 사용자 프로필 기본 ACL |
| `%ProgramData%\Nimbus\history\` | **시스템 범위** 세션·저널·백업(레지스트리 export, 서비스 원본값, 작업 XML), 복원 지점 순번 | Nimbus.Elevated | `D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FR;;;BU)` — 쓰기는 SYSTEM·Administrators만, 사용자는 읽기(이력 화면 표시용) |
| `%ProgramData%\Nimbus\recovery\` | 복구 플래그(`pending-*.json`) | Nimbus.Elevated | history와 같음 |
| `%ProgramData%\Nimbus\defs\` | 시스템 범위 작업이 쓰는 정의 파일 기준본, 버전 최고 기록(`highwater.json`) | Nimbus.Elevated(`InstallDefinitions`) | history와 같음 |
| `%ProgramData%\Nimbus\scheduler.json` | 예약 정리 설정(최상위 권한 작업이 읽음) | Nimbus.Elevated(`RegisterScheduledCleanup`) | history와 같음 |
| `%ProgramData%\Nimbus\logs\` | 작업자·예약 정리기(시스템 범위) 로그 | Nimbus.Elevated, Nimbus.Scheduled | history와 같음 |

- NFR-S4 '관리자 전용 ACL'은 **쓰기 권한**을 관리자 전용으로 해석했다. 읽기까지 막으면 이력 화면을 볼 때마다 UAC가 필요해 F-20 사용성이 크게 떨어진다. 시스템 범위 변경 전 값은 HKLM의 공개 설정 값이며 비밀 정보가 아니다. 이 해석은 RO-2 리뷰에서 확정한다.
- 폴더는 작업자가 처음 만들 때 위 ACL로 만들고, 이미 있으면 소유자가 SYSTEM·Administrators인지 확인한다(일반 사용자가 미리 만들어 둔 폴더를 쓰지 않음 — 폴더 선점 공격 방지).

### 5.2 저장 형식 결정

| 데이터 | 형식 | 이유 |
|---|---|---|
| 설정 | JSON(`settings.json`, `scheduler.json`) | 작고 사람이 읽을 수 있음, `schemaVersion`으로 마이그레이션 |
| 변경 이력 | 세션별 JSON(완료본) + 세션별 JSONL 저널(진행 중) + `index.json`(색인, 언제든 재생성 가능) | AD-3. 추가 전용 저널로 충돌·전원 차단에도 `prepared` 이후 상태를 복구 가능 |
| 백업 | 세션 JSON 안의 `before` 객체 + 큰 데이터(작업 XML 등)는 `backup\<sessionId>\<itemId>.xml` 별도 파일, 세션에 SHA-256 기록 | 세션 파일 크기 제한, 무결성 확인 |
| 스캔 캐시 | 모듈별 JSON(`cache\scan\<moduleId>.json`) | 자주 교체, 손상 시 삭제 후 재스캔 |

**쓰기 규칙**
- 완료본·설정: 임시 파일에 쓰기 → `FlushFileBuffers` → `MoveFileEx(MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)`로 원자 교체.
- 저널: 레코드 1개 = JSON 1줄, 쓸 때마다 `FlushFileBuffers`. 마지막 줄이 잘려 있으면(전원 차단) 그 줄만 버리고 앞 레코드로 복구한다.
- 모든 파일 최상위에 `schemaVersion`(정수). 읽을 수 없는 상위 버전은 '새 버전에서 만든 기록'으로 표시하고 수정하지 않는다.

### 5.3 변경 이력·백업 스키마

#### 5.3.1 세션 파일 (`history\sessions\<yyyyMMdd>\<sessionId>.json`)

```json
{
  "schemaVersion": 1,
  "sessionId": "01JF3K8Z7Q9V2N4X6B8C0D1E2F",
  "scope": "user",
  "linkedSessionId": "01JF3K8Z7Q9V2N4X6B8C0D1E2F-m",
  "trigger": "manual",
  "kind": "apply",
  "rollbackOf": null,
  "startedAt": "2026-12-09T10:21:33.512+09:00",
  "endedAt": "2026-12-09T10:21:41.090+09:00",
  "appVersion": "1.0.0",
  "osBuild": "26200.1234",
  "osEdition": "Professional",
  "isManagedPc": false,
  "planHash": "sha256:9f2c…",
  "restorePoint": null,
  "freeSpace": { "volume": "C:", "beforeBytes": 51234567890, "afterBytes": 54321098765 },
  "result": { "succeeded": 12, "skipped": 1, "failed": 0, "needsAttention": 0 },
  "items": [
    {
      "itemId": "i-0003",
      "moduleId": "F-06",
      "operation": "SetStartupApproved",
      "target": {
        "type": "registryValue",
        "hive": "HKCU",
        "view": "64",
        "key": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\StartupApproved\\Run",
        "valueName": "ExampleUpdater"
      },
      "displayName": "Example Updater",
      "risk": "low",
      "rollbackKind": "full",
      "requiredPrivilege": "user",
      "before": { "exists": true, "kind": "REG_BINARY", "data": "AgAAAAAAAAAAAAAA" },
      "after": { "exists": true, "kind": "REG_BINARY", "data": "AwAAAP7k3m1f1NsB" },
      "state": "verified",
      "error": null,
      "appliedAt": "2026-12-09T10:21:38.004+09:00"
    }
  ]
}
```

| 필드 | 규칙 |
|---|---|
| `sessionId` | ULID(시간순 정렬 가능). 시스템 범위 세션은 같은 ID에 `-m` 접미사를 붙여 `linkedSessionId`로 서로 연결 |
| `scope` | `user`(LocalAppData) / `machine`(ProgramData) |
| `trigger` | `manual` / `oneClick` / `scheduled` / `rollback` / `recovery` / `uninstall` |
| `kind` | `apply` / `rollback` |
| `restorePoint` | `{ "sequenceNumber": 42, "createdAt": "…", "status": "created" \| "reusedRecent" \| "disabled" \| "failed" \| "skippedByUser" }` (machine 세션만) |
| `items[].rollbackKind` | `full` / `partial`(F-12 앱 업데이트) / `none`(삭제형) |
| `items[].state` | 4.2절 상태 머신 값 |
| `items[].before` / `after` | 대상 유형별 백업 레코드(5.3.3절). 삭제형은 `before`에 `{ "fileCount", "totalBytes", "sampleCount" }`만 기록하고 파일 경로 목록은 남기지 않는다(개인정보·크기) |

#### 5.3.2 저널 (`history\journal\<sessionId>.jsonl`)

```
{"seq":1,"t":"2026-12-09T10:21:33.600+09:00","ev":"sessionStarted","planHash":"sha256:9f2c…"}
{"seq":2,"t":"…","ev":"prepared","itemId":"i-0003","before":{"exists":true,"kind":"REG_BINARY","data":"AgAAAAAAAAAAAAAA"}}
{"seq":3,"t":"…","ev":"applied","itemId":"i-0003","after":{"exists":true,"kind":"REG_BINARY","data":"AwAAAP7k3m1f1NsB"}}
{"seq":4,"t":"…","ev":"verified","itemId":"i-0003"}
{"seq":5,"t":"…","ev":"sessionEnded"}
```

- 세션이 끝나면 저널 내용을 세션 파일로 확정하고 저널을 지운다. **`sessionEnded`가 없는 저널 = 중단된 세션**이다(6.3.3절).

#### 5.3.3 대상 유형별 백업 레코드

| `target.type` | 백업(`before`) 내용 | 롤백 방법 |
|---|---|---|
| `registryValue` | `exists`, `kind`(`REG_SZ`·`REG_EXPAND_SZ`·`REG_DWORD`·`REG_QWORD`·`REG_BINARY`·`REG_MULTI_SZ`), `data`(DWORD·QWORD는 숫자, 나머지는 원시 바이트 base64) | `exists=false`면 값 삭제, 아니면 같은 종류·같은 바이트로 쓰기(F-10 인수 조건 5) |
| `registryKey` (키 단위 export) | `keyExisted`, 하위 키·값 전체 스냅숏(`values[]`, `subkeys[]` 재귀, 최대 깊이 4·최대 1,000값), 사람이 읽을 수 있는 `.reg` 텍스트를 `backup\<sessionId>\<itemId>.reg`로 함께 저장(수동 복구용) | 스냅숏과 현재 키를 비교해 추가된 값 삭제·바뀐 값 복원·없던 키 삭제. `.reg` 파일은 앱이 고장 났을 때 사용자가 직접 가져올 수 있는 최후 수단 |
| `service` | `serviceName`, `startType`(`auto`·`demand`·`disabled`), `delayedAutoStart`, `triggerStart`(트리거 존재 여부), `currentState`(`running`·`stopped`), `imagePathSha256`(서비스가 바뀌었는지 확인용) | `ChangeServiceConfig` + `SERVICE_CONFIG_DELAYED_AUTO_START_INFO`로 시작 유형 복원. 실행 상태는 '원래 실행 중이었고 지금 멈춰 있으면 시작'만(F-09·F-03) |
| `scheduledTask` | `taskPath`, `enabled`, 작업 XML 전체(`backup\…\<itemId>.xml`, SHA-256) | `IRegisteredTask::put_Enabled`로 상태 복원. XML은 비교·수동 복구용이며 자동 재등록은 하지 않음(작업 소유 앱과 충돌 방지) |
| `powerScheme` | 활성 구성표 GUID, AC/DC 전원 모드 오버레이 GUID | `PowerSetActiveScheme`, 오버레이 API |
| `systemParameter` | `SPI_*` 항목별 현재 값 | `SystemParametersInfo` + `SPIF_UPDATEINIFILE | SPIF_SENDCHANGE` |
| `appPackage` (F-12) | 패키지 ID, 이전 버전, 설치 범위, 소스 | WinGet으로 이전 버전 설치 시도(`partial`) |
| `fileSet` (삭제형) | 개수·총 크기만 | 롤백 없음 |

#### 5.3.4 색인과 보존

- `history\index.json`: 세션 요약 배열(`sessionId`, `startedAt`, `trigger`, `itemCount`, `freedBytes`, `hasRollbackable`). 이력 화면은 색인만 읽고, 상세는 세션 파일을 연다. 색인이 손상되면 세션 파일을 다시 읽어 재생성한다.
- 보존: 1년 또는 500세션 중 먼저 도달하는 쪽(F-20 상세 7). 지우기 전 '내보내기(JSON)' 제안. **롤백 가능 항목이 남아 있는 세션 중 가장 최근의 'verified' 상태 기록은 '모든 설정 되돌리기'를 위해 기간이 지나도 요약 형태로 유지**한다(`retained\baseline.json`: 대상별 최초 변경 전 값).
- 손상 파일(JSON 파싱 실패)은 `history\corrupt\`로 옮기고 이력 화면에 '읽을 수 없음'으로 표시(F-20 예외).

### 5.4 설정 스키마 (`settings.json`)

```json
{
  "schemaVersion": 1,
  "language": "system",
  "telemetry": { "consent": "denied", "decidedAt": "2026-12-09T10:00:00+09:00" },
  "crashReport": "askEveryTime",
  "cleanup": { "recycleBinMinAgeDays": 7, "userTempMinAgeHours": 24 },
  "userExclusions": [
    { "type": "path", "value": "%LOCALAPPDATA%\\Temp\\MyProjectBuild" },
    { "type": "startupItem", "value": "signer:Example Corp|file:example.exe" }
  ],
  "update": { "channel": "stable", "lastCheckAt": null, "notifyAppUpdates": true },
  "ui": { "theme": "system", "lastSeenNoticeIds": [] }
}
```

- 시스템 범위 예약 설정(`scheduler.json`)은 `%ProgramData%`에 두고 작업자만 쓴다. 최상위 권한으로 실행되는 예약 정리기가 일반 사용자가 바꿀 수 있는 설정을 읽지 않게 하기 위해서다.

### 5.5 스캔 결과 캐시 (`cache\scan\<moduleId>.json`)

```json
{
  "schemaVersion": 1,
  "moduleId": "F-02",
  "scannedAt": "2026-12-09T10:20:01+09:00",
  "osBuild": "26200.1234",
  "definitionsVersion": "cleanup-rules@2026.12.01",
  "ttlSeconds": 600,
  "elevatedPartIncluded": false,
  "candidates": [
    { "targetId": "user-temp", "estimatedBytes": 734003200, "itemCount": 1832, "risk": "low", "defaultSelected": true }
  ]
}
```

- 무효화 조건: TTL 경과, OS 빌드·정의 파일 버전 변경, 해당 모듈 적용·롤백 완료. 미리보기는 캐시를 그대로 쓰지만 **Apply 시점에 대상을 다시 열거**하고 `planHash`와 크게 다르면(대상 사라짐 등) 해당 항목만 갱신해 보여 준다.
- 캐시에는 개별 파일 경로를 저장하지 않는다(대상 루트와 집계만). F-14 대용량 파일 목록은 메모리에만 두고 저장하지 않는다.

---

## 6. 안전 장치

### 6.1 시스템 복원 지점 생성 정책 (F-21)

| 세션 내용 | 복원 지점 | 실패 시 |
|---|---|---|
| 사용자 범위 변경만(HKCU, 사용자 폴더) | 만들지 않음 | — |
| 시스템 범위 **삭제형 정리만**(시스템 TEMP, WER, 업데이트 다운로드 원본, DO 캐시, 구성 요소 정리) | 만들지 않음 — 복원 지점은 이 파일들을 되살리지 않고, 24시간 빈도 제한을 낭비해 정작 설정 변경 때 못 만들게 된다 | — |
| 시스템 범위 **설정 변경**(HKLM 값, `StartupApproved` HKLM, 시스템 예약 작업, `ScheduledDefrag`, F-17 위험 설정 복원) | 적용 직전 생성 시도(C7) | [시스템 보호 켜기] [복원 지점 없이 계속] [취소] (F-20 예외) |
| 서비스 시작 유형 변경(F-09, v1.x) | 생성 필수 | **진행 안 함**(계속 선택지 없음) |

- 호출: 작업자가 `SRSetRestorePointW`(`APPLICATION_INSTALL` 대신 `MODIFY_SETTINGS`, `BEGIN_SYSTEM_CHANGE`) → 배치 완료 후 `END_SYSTEM_CHANGE`. 배치 중 작업자가 비정상 종료하면 Windows가 미완료 복원 지점을 정리하므로, 다음 실행에서 해당 세션의 `restorePoint.status`를 `failed`로 기록한다.
- 시스템 보호 꺼짐 감지: `SRSetRestorePointW`의 `ERROR_SERVICE_DISABLED` 또는 시스템 드라이브 보호 설정 확인.
- 24시간 빈도 제한(`SystemRestorePointCreationFrequency`, 기본 1440분): 생성 전 최근 복원 지점 시각을 조회해(작업자에서 CIM `root\default:SystemRestore`) 24시간 안이면 그 시각을 보여 주고 '최근 복원 지점 사용'(`reusedRecent`) 여부를 묻는다. **빈도 제한 레지스트리 값을 바꾸지 않는다.** CIM 호출의 AOT 호환성은 PoC 항목으로 두고, 불가하면 `SRSetRestorePointW` 결과 순번이 직전 기록 순번과 같은지로 판단한다.
- 세션 파일에 복원 지점 순번·시각을 남기고 이력 화면에 'Windows 시스템 복원 열기'(`rstrui.exe`)를 제공한다.

### 6.2 보호 목록(화이트리스트)

보호 목록은 4개 계층으로 평가하며 **하나라도 거부하면 거부**한다. UI(Preview)와 작업자(Apply 직전)가 같은 코드로 두 번 평가한다.

| 계층 | 출처 | 변경 가능 여부 | 내용 |
|---|---|---|---|
| L1 컴파일 거부 규칙 | `Nimbus.Core` 소스 코드 | 앱 업데이트로만 | Microsoft 서명 서비스, `\Microsoft\` 예약 작업, TrustedInstaller 보호 대상, Windows Update·Defender·SmartScreen·VBS/HVCI 관련 키·서비스, `DiagTrack`, hosts·방화벽, `SoftwareDistribution\DataStore`, `DISM /ResetBase`, `RunOnce`·Winlogon·AppInit_DLLs(C10, N4·N5·N7) |
| L2 컴파일 허용 루트 | `Nimbus.Core` 소스 코드 | 앱 업데이트로만 | 삭제 가능 루트·레지스트리 키 접두어 목록. 이 밖의 대상은 어떤 정의 파일로도 변경 불가(P-5, 3.4절) |
| L3 서명된 보호 정의 | 정의 파일 `protection.json` | 데이터 업데이트(추가만) | '끄지 마세요' 항목(백신, IME, 터치패드·오디오·그래픽 유틸, 접근성 도구, 국내 금융·보안 에이전트 필수 항목). 서명자+파일명+제품명 매칭. **L1·L2를 완화하는 항목은 로더가 거부** |
| L4 사용자 제외 목록 | `settings.json`의 `userExclusions` | 사용자 | 사용자가 '이 항목은 건드리지 않음'으로 지정한 경로·시작 항목. 거부 방향으로만 작동(사용자가 L1을 풀 수는 없음) |
| (정책) 관리되는 PC | F-22 감지 결과 | — | 정책·서비스·업데이트 관련 모듈 잠금(C8). 감지 실패 시 잠금 |

- L3의 '끄지 마세요'는 **확인 대화 상자 후 허용**(F-06 상세 5), L1·L2는 **UI에 노출하지 않고 API에서도 거부**(F-07 예외)로 동작 수준이 다르다.
- 평가 결과는 `PolicyDecision { Allowed | AllowedWithConfirmation | Denied(reasonCode) }`로 반환하고, 사유 코드는 사용자 문구 리소스와 매핑한다.

### 6.3 실패 시 자동 롤백

#### 6.3.1 항목 단위

- Apply 중 예외 또는 Verify 불일치 → 해당 항목을 **즉시 보상(Rollback)**하고 다음 항목으로 진행(C11). 보상까지 실패하면 `NeedsAttention`.
- 자동 롤백은 '이 세션에서 우리가 방금 바꾼 값'만 되돌린다. 저널의 `prepared.before`가 기준이다.

#### 6.3.2 원자 그룹(서비스 상태)

- F-03처럼 서비스를 잠시 멈추는 항목은 `try/finally`로 원래 실행 상태를 복원한다. 멈추기 **전에** `%ProgramData%\Nimbus\recovery\pending-<sessionId>.json`에 `{ services: [{ name, startType, wasRunning }] }`를 쓰고 flush한다(NFR-R5).
- 복원이 끝나면 플래그 파일을 지운다.

#### 6.3.3 중단된 세션 복구(앱·작업자 강제 종료, 전원 차단)

| 상황 | 감지 | 처리 |
|---|---|---|
| 복구 플래그 남음(서비스 정지 상태 가능) | UI 시작 시 `recovery\` 확인(읽기 권한) | **자동 복구 대상**. 서비스가 멈춰 있으면 사용자에게 '이전 작업 중 멈춘 Windows 업데이트 서비스를 원래대로 되돌립니다'를 알리고 UAC 1회로 `ProcessRecoveryFlags` 실행. UAC 거부 시 다음 실행에 다시 안내. (wuauserv·bits는 수동 시작 서비스라 OS가 필요 시 다시 시작하므로 시작 유형만 확인하면 됨) |
| 저널에 `sessionEnded` 없음 | UI 시작 시 `history\journal\` 확인 | 항목별로 판정: `prepared`만 있음 → 현재 값이 `before`와 같으면 '적용 안 됨'으로 정리, `after` 예상값과 같으면 '적용됨(검증 안 됨)', 둘 다 아니면 '알 수 없음'. 결과를 '이전 작업이 중간에 멈췄습니다' 화면으로 보여 주고 롤백 버튼 제공(F-01 예외). **설정 변경은 사용자 확인 없이 자동으로 되돌리지 않는다**(사용자가 의도한 적용일 수 있음) |
| 복원 지점 BEGIN 후 END 없음 | machine 세션 저널 | `restorePoint.status = failed`로 기록, 이력에 표시 |

#### 6.3.4 외부 변경 감지

- 앱 실행 시와 기능 업데이트 직후 첫 실행 시 최근 90일 `verified` 항목의 현재 값을 `after`와 비교해 다르면 알림(F-20 상세 5). **자동 재적용하지 않는다**(N12).

### 6.4 그 밖의 안전 장치 요약

| 장치 | 위치 |
|---|---|
| 기본 선택은 위험도 '하'만, 예약 실행은 삭제형 '하'만 | Preview 정책, Nimbus.Scheduled |
| 재부팅 대기·업데이트 진행 중 F-03 비활성화 | F-03 모듈 Scan |
| 실행 중 브라우저·앱 강제 종료 금지 | 모듈 규칙, 코드 검사(`Process.Kill` 사용 금지 분석기 규칙) |
| `/ResetBase`·`DataStore` 경로 사용 금지 | L1 규칙 + 빌드 시 문자열 검사 + 통합 테스트(F-03 인수 조건) |
| 배터리 20% 미만 경고 | Apply 전 UI |
| 서명 검증(실행 파일·정의 파일·업데이트) | 3.1절, 7장 |

---

## 7. 업데이트·정의 파일 배포 구조

> **현재 범위(2026-12 결정)**: 개인용·로컬 빌드이므로 CDN·자체 업데이터·Authenticode 서명은 구현하지 않는다(ADR-001). 이 장은 **향후 배포 시**의 설계로 남기며, 정의 파일 ECDSA 서명(7.1·7.4절의 정의 파일 부분)만 현재 유효하다. 설치 파일·`signerThumbprints`·Authenticode 확인(7.3·7.5절)은 향후 배포 시 적용한다.

### 7.1 배포물 종류

| 배포물 | 내용 | 서명 | 교체 방식 |
|---|---|---|---|
| 앱 설치 파일 | Inno Setup 설치 파일(x64·ARM64 각각) | Authenticode(EV) | 사용자 동의 후 앱 종료 → 무인 설치 |
| `cleanup-rules` | 정리 규칙 DB: 대상 루트 ID, 하위 경로 패턴, 경과일 필터, 범위, 위험도, 기본 선택, 브라우저 프로필 위치 | ECDSA P-256 분리 서명 | 재시작 없이 교체 |
| `descriptions` | F-08 설명 DB(ko/en) | 같음 | 같음 |
| `registry-map` | F-10 OS 빌드별 레지스트리 매핑 표 | 같음 | 같음 |
| `protection` | L3 보호 정의(추가 전용) | 같음 | 같음 |
| `cpu-support`, `health-thresholds` | F-17 CPU 목록, F-16 타일 등급 기준 | 같음 | 같음 |

### 7.2 CDN 구조

```
https://cdn.<product-domain>/
├── channels/
│   ├── stable/
│   │   ├── manifest.json
│   │   └── manifest.json.sig
│   └── beta/
│       ├── manifest.json
│       └── manifest.json.sig
├── app/
│   └── 1.0.3/
│       ├── Nimbus-1.0.3-x64.exe
│       └── Nimbus-1.0.3-arm64.exe
└── defs/
    ├── cleanup-rules/2026.12.01.json
    ├── cleanup-rules/2026.12.01.json.sig
    ├── descriptions/2026.12.05.json
    └── …
```

### 7.3 매니페스트 스키마

```json
{
  "schemaVersion": 1,
  "channel": "stable",
  "sequence": 128,
  "issuedAt": "2026-12-09T00:00:00Z",
  "expiresAt": "2026-12-23T00:00:00Z",
  "keyId": "manifest-2026a",
  "app": {
    "version": "1.0.3",
    "minOsBuild": 19045,
    "installers": [
      { "arch": "x64", "url": "app/1.0.3/Nimbus-1.0.3-x64.exe", "sha256": "…", "size": 58720256 },
      { "arch": "arm64", "url": "app/1.0.3/Nimbus-1.0.3-arm64.exe", "sha256": "…", "size": 57671680 }
    ],
    "signerThumbprints": ["<현재 인증서 지문>", "<다음 인증서 지문>"],
    "releaseNotesUrl": "https://…",
    "rollbackOf": null
  },
  "definitions": [
    { "name": "cleanup-rules", "version": "2026.12.01", "schemaVersion": 1, "minAppVersion": "1.0.0", "url": "defs/cleanup-rules/2026.12.01.json", "sha256": "…" }
  ]
}
```

| 검증 | 규칙 | 막는 공격 |
|---|---|---|
| 서명 | `manifest.json.sig`를 앱에 내장된 공개키 목록(`keyId`별, 복수)으로 검증 | 변조 |
| `sequence` | 마지막으로 받아들인 값보다 작으면 거부(`LocalAppData`에 기록, 시스템 범위는 `%ProgramData%\defs\highwater.json`) | 이전 매니페스트 재생(다운그레이드) |
| `expiresAt` | 지난 매니페스트는 거부(오프라인 동안 마지막 정상값 유지) | 갱신 동결(freeze) |
| 설치 파일 | SHA-256 일치 + Authenticode 서명자 지문이 `signerThumbprints` 안 | 다운로드 바꿔치기 |
| 정의 파일 | 파일별 분리 서명 + SHA-256 + `schemaVersion` 지원 여부 + `minAppVersion` + 스키마 검증 + L1·L2 완화 항목 없음 | 변조·호환 깨짐·범위 확대 |

- 공개키 교체: 새 키를 앱 업데이트로 먼저 배포(중첩 기간)한 뒤 매니페스트 서명 키를 바꾼다. 매니페스트 서명 키는 코드 서명 인증서와 분리(R7).
- 롤백 채널: 문제 릴리스는 `app.rollbackOf`에 이전 버전을 넣은 **더 높은 `sequence`**의 매니페스트로 배포한다(다운그레이드 차단 규칙과 충돌하지 않게 '앞으로 가는 롤백').

### 7.4 정의 파일 교체 흐름

1. 업데이트 에이전트(UI 내장)가 매니페스트를 검증하고 바뀐 정의 파일만 `%LocalAppData%\Nimbus\defs\staging\`에 받는다.
2. 서명·해시·스키마를 검증한 뒤 `defs\<name>\<version>\`로 옮기고 `defs\current.json`(이름 → 버전 포인터)을 원자 교체한다. 이전 버전 1개를 남긴다.
3. 엔진은 다음 Scan부터 새 버전을 쓴다(진행 중인 세션은 시작 시점 버전 고정, 세션 파일에 `definitionsVersion` 기록).
4. 로드 실패(스키마 오류 등) → 이전 버전 → `%ProgramFiles%\Nimbus\defs-baseline\`(설치 시 내장본) 순서로 대체.
5. **시스템 범위 작업**: 작업자는 사용자 폴더의 정의 파일을 그대로 믿지 않는다. 다음 상승 세션에서 UI가 `InstallDefinitions`로 경로를 넘기면 작업자가 **직접 서명·버전(최고 기록 이상)을 검증**한 뒤 `%ProgramData%\Nimbus\defs\`에 복사하고, 시스템 범위 모듈과 최상위 권한 예약 정리기는 이 기준본만 읽는다.

### 7.5 앱 업데이트 흐름

UI 실행 시(하루 1회 이하) 매니페스트 확인 → 새 버전 알림(강제 없음, 공포 유도 문구 없음) → 동의 시 `%LocalAppData%\Nimbus\updates\`에 다운로드 → SHA-256·Authenticode 검증 → UI 종료 후 설치 파일을 `/VERYSILENT /SUPPRESSMSGBOXES`로 실행(설치 파일 자체가 UAC 요청) → 설치 완료 후 UI 재시작. 진행 중 적용 세션이 있으면 업데이트를 미룬다.

---

## 8. 솔루션/프로젝트 폴더 구조안

실제 저장소(M0 구현 결과) 기준이다. 개인용·로컬 빌드 결정([ADR-001](./decisions/adr-001-unsigned-trust-model.md))에 따라 `.github/workflows`·`sign.ps1`은 두지 않고 `build/build.ps1`이 빌드·테스트·publish·허용 목록 생성을 맡는다. 빌드 방법은 [getting-started.md](../development/getting-started.md)를 따른다.

```
(저장소 루트)/
├── Nimbus.slnx                            # 솔루션 (XML 솔루션 형식)
├── global.json                            # .NET 10 SDK 고정
├── Directory.Build.props                  # 공통: Nullable, TreatWarningsAsErrors, 분석기, 출력 경로(artifacts/)
├── Directory.Packages.props               # 중앙 패키지 버전 관리
├── .editorconfig
├── README.md
├── src/
│   ├── Nimbus.Core/                       # 정책·계약 (IsAotCompatible=true, OS 호출 없음)
│   │   ├── Policy/                        # 보호 목록 L1·L2, PolicyEvaluator
│   │   ├── Paths/                         # 허용 루트, 경로·레지스트리 키 정규화
│   │   ├── Contracts/                     # IPC 메시지, 명령 열거형, 상승 실행 인수
│   │   ├── History/                       # 세션·저널·백업 레코드 모델
│   │   ├── Platform/                      # OS 접근 인터페이스(IRegistry, IProcessInspector, ISignatureInspector 등)
│   │   ├── Trust/                         # IBinaryTrustVerifier, IAdminOnlyAclChecker
│   │   └── Serialization/                 # JSON 소스 생성 컨텍스트, 엄격 열거형 변환기
│   ├── Nimbus.Platform.Windows/           # Win32·레지스트리·WinVerifyTrust·파이프 보안, 신뢰 검증 구현(Trust/)
│   ├── Nimbus.Engine/                     # 모듈 인터페이스, 트랜잭션 실행기, 상태 머신, 중단 세션 복구
│   │   ├── Abstractions/                  # IOptimizationModule, ModuleAttribute, ModuleDescriptor, 컨텍스트
│   │   ├── Transactions/                  # SessionRunner, Compensator, 항목 상태 머신
│   │   ├── Recovery/                      # 중단 세션 분석, 외부 변경 감지
│   │   ├── Safety/                        # 복원 지점 정책, 환경 감지
│   │   └── Registry/                      # 모듈 레지스트리 (소스 생성기 출력 사용)
│   ├── Nimbus.Engine.Generators/          # [Module] 특성 → 모듈 등록 코드 소스 생성기
│   ├── Nimbus.Storage/                    # 이력 파일 저장소, 원자 쓰기, ACL 생성
│   ├── Nimbus.Definitions/                # 정의 파일 로더, ECDSA 검증, 버전 최고 기록
│   ├── Nimbus.Ipc/                        # Named Pipe 서버·클라이언트, 인증 핸드셰이크, 프레이밍
│   ├── Modules/
│   │   └── Nimbus.Modules.Startup/        # F-06 (M0 구현). 나머지 모듈은 M1 이후 같은 방식으로 추가
│   ├── Nimbus.Ui/                         # WPF 앱 (asInvoker): Views, ViewModels, Services, Localization, Resources
│   ├── Nimbus.Elevated/                   # Native AOT 콘솔 (requireAdministrator), CommandDispatcher, app.manifest
│   └── Nimbus.Scheduled/                  # Native AOT 콘솔, F-19 예약 정리기
├── tools/
│   └── Nimbus.DevCli/                     # Debug 전용 개발 도구: 상승 왕복·안전 장치 점검
├── data/
│   ├── definitions/                       # 정의 파일 원본 (cleanup-rules.json 등)
│   └── schemas/                           # 정의 파일·이력 JSON Schema
├── tests/
│   ├── Nimbus.<프로젝트>.Tests/           # src/ 프로젝트마다 1개: Core, Engine, Engine.Generators, Storage, Definitions,
│   │                                      #   Ipc, Platform.Windows, Elevated, Modules, Ui, Architecture(참조 규칙 검사)
│   ├── Nimbus.Testing.Fakes/              # 가짜 OS 구현, ModuleRoundTripTests 기반 클래스 (+ .Tests)
│   └── System.Tests/                      # VM·Windows Sandbox 시스템 테스트(Invoke-RoundTrip.ps1)
├── installer/
│   └── setup.iss                          # Inno Setup (컴퓨터 범위 전용, 제거 시 '되돌리기')
├── build/
│   ├── build.ps1                          # restore → build → test → publish → trust-manifest.json → (선택) SBOM·설치 파일. 서명 단계 없음
│   ├── new-trust-manifest.ps1             # SHA-256 허용 목록(trust-manifest.json) 생성
│   ├── new-definition-key.ps1             # 정의 파일 ECDSA P-256 키 쌍 생성(keys/, 커밋 금지)
│   ├── sign-definitions.ps1               # 정의 파일 ECDSA 서명 (로컬 전용)
│   ├── verify-release-no-dev-mode.ps1     # Release 산출물에 개발 모드 코드가 없는지 검사
│   ├── measure-startup.ps1, measure-scheduled.ps1   # PoC 측정
│   └── BannedSymbols*.txt                 # 금지 API 목록(분석기)
├── artifacts/                             # 빌드 결과물 (커밋 안 함)
├── keys/                                  # 정의 파일 개인 키 (커밋 안 함, .gitignore)
└── docs/
    ├── planning/  research/  reports/  testing/  development/
    └── design/                            # tech-stack.md, architecture.md, modules.md, ui-ux.md, security-and-release.md, decisions/ (색인: docs/README.md)
```

**원안 대비 달라진 점**: 솔루션 `ResourceOptimizer.slnx` → `Nimbus.slnx`, 접두사 `App.*` → `Nimbus.*`. `.github/workflows`와 `build/sign.ps1`·`publish.ps1`은 로컬 빌드 `build.ps1`로 대체했다. 모듈 프로젝트는 M0에서 `Nimbus.Modules.Startup`만 있고 나머지(`Cleanup`·`Privacy` 등)는 M1에서 추가한다. `Nimbus.ServiceHost`(v2 예약)와 `installer/winget/`는 아직 만들지 않았다. 설정·캐시 저장소는 M1에서 `Nimbus.Storage`에 추가한다.

**프로젝트 참조 규칙**(분석기로 강제)

| 프로젝트 | 참조 가능 | 참조 금지 |
|---|---|---|
| Nimbus.Core | (없음) | 모든 프로젝트 |
| Nimbus.Platform.Windows | Nimbus.Core | Engine, Ui |
| Nimbus.Engine / Storage / Definitions / Ipc | Core, Platform | Ui, Elevated |
| Modules.* | Core, Platform, Engine, Definitions | Ui, Ipc, 다른 Modules |
| Nimbus.Elevated / Nimbus.Scheduled | 위 전부(AOT 호환 프로젝트만), Modules.*(AppUpdate 제외) | Nimbus.Ui, WPF |
| Nimbus.Ui | 전부 | — |

---

## 9. 확장 고려: B2B 중앙 관리 연동 포인트

F-38(v2, Won't)과 PD-6.4 가정 A2에 따라 B2B는 확장 옵션이다. 아래는 **MVP 구조가 막지 않도록 미리 정한 연동 포인트**이며 모두 `[가정]`이다.

| # | 연동 포인트 | MVP에서 미리 해 둘 것 | v2에서 할 것 `[가정]` |
|---|---|---|---|
| B-1 | **상주 엔진 호스트** | 명령 처리부(`CommandDispatcher`)를 `Nimbus.Elevated`의 진입점과 분리, 호스트 독립 엔진(P-7) | `Nimbus.ServiceHost`(3.3절) 추가. 관리 콘솔 명령은 UAC 없이 서비스에서 실행 |
| B-2 | **정책 템플릿** | `ChangePlan`이 사람 입력 없이도 만들어지도록 `Selection`을 직렬화 가능한 모델로 정의 | 콘솔이 서명한 정책(JWS)을 `Selection` + 일정으로 변환해 실행. 서명 키는 조직별 |
| B-3 | **중앙 리포트** | 이력 스키마에 장치 식별자 없이도 집계 가능한 요약 필드(`result`, `freedBytes`) 유지 | 조직 동의(계약) 범위에서 세션 요약만 전송. 파일 경로·앱 목록은 보내지 않음(NFR-S2 원칙 유지, 조직 관리자 선택 시 앱 목록 허용 여부는 별도 결정) |
| B-4 | **관리되는 PC 판정과의 관계** | C8 잠금 판정을 `PolicyContext` 한곳에 모음 | 조직 정책이 있으면 '조직이 우리 제품을 정책 도구로 지정'한 것으로 보고 해당 범위만 잠금 해제 |
| B-5 | **기업 배포** | 설치 파일 무인 옵션(`/VERYSILENT /ALLUSERS`), 설정을 `HKLM\SOFTWARE\Policies\Nimbus`에서 우선 읽는 설정 계층 자리 | MSI 래핑(WiX), ADMX 템플릿, Intune Win32 앱 패키지 |
| B-6 | **통신 방식** | 클라우드 통신을 `ICloudClient` 인터페이스 뒤로 격리 | 서비스 → 콘솔 아웃바운드 HTTPS 폴링(인바운드 포트 없음), 장치 인증서 mTLS, 등록은 조직 등록 토큰 1회 |
| B-7 | **라이선스** | 라이선스 검증을 `ILicenseProvider`로 추상화. 골격: `Nimbus.Core/Licensing`의 `ILicenseProvider`·`LicenseStatus`(Edition·Source·ExpiresAt?)와 항상 Pro를 돌려주는 `LocalLicenseProvider`. **교체 지점**: `Nimbus.Ui/App.xaml.cs`에서 만드는 `LocalLicenseProvider` 한 곳(외부 배포 시 서버·좌석 구현으로 교체). 결제·활성화·서버 통신·장치 식별자는 만들지 않으며 `LicensingNoNetworkTests`가 네트워크 호출 부재를 검사 | 좌석 기반 조직 라이선스, 콘솔에서 할당·회수 |

---

## 10. 인수 조건 대응표

| 인수 조건 | 위치 |
|---|---|
| Mermaid 컴포넌트 다이어그램 | 2.1절 |
| Scan→Preview→Apply→Verify→Rollback 시퀀스 다이어그램 | 4.3절 (추가: 3.2.3절 IPC 인증 시퀀스, 4.2절 상태 다이어그램) |
| UI와 권한 엔진의 권한 분리, IPC 인증 방식 | 1.2절 P-1·P-2, 3.1절, 3.2절 |
| 변경 이력·백업 데이터의 저장 위치와 스키마 | 5.1절(위치·ACL), 5.2~5.3절(형식·스키마) |
| 시스템 복원 지점, 보호 목록, 자동 롤백 | 6.1절, 6.2절, 6.3절 |
| 솔루션 폴더 구조안(트리) | 8장 |
