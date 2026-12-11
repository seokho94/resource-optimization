> **기준 시점: 2026-12 (작성일 2026-12-09). 버전·지원 기간·가격·정책은 이 시점의 공개 정보 기준이며, 착수 전 공식 문서로 재확인한다. 크기·메모리 수치는 공개 사례 기반 추정치이며 0주차 PoC로 실측 보정한다.**

# 기술 스택 비교 및 선정: Windows PC 최적화 서비스

- 작업: RO-7 (상위: RO-2 PC 최적화 서비스 시스템 설계)
- 입력 자료: [기능 명세서(RO-6)](../planning/feature-spec.md), [Windows 최적화 기법 조사(RO-4)](../research/optimization-techniques.md), [제품 정의서(RO-5)](../planning/product-definition.md)
- 참조 표기: `NFR-P3`, `C6`, `F-19` 등은 feature-spec.md의 ID, `T-5.4-4`는 optimization-techniques.md 5.4절 4번, `K1`~`K7`은 이 문서의 선정 기준(1장), `R1`~`R8`은 리스크(8.3절)를 뜻한다.

---

## 0. 요약

| 영역 | 선정 | 한 줄 근거 |
|---|---|---|
| 언어·런타임 | **C# / .NET 10 (LTS, 2028-11 지원 종료)** | Java와 가장 가까운 언어, Win32·COM·WinRT 접근이 모두 1급, UI·상승 작업자·예약 정리기를 한 언어로 |
| UI | **WPF (.NET 10, Fluent 테마)** | 점수 1위(88점). 접근성(UIA)·런타임 언어 전환·생산성이 가장 성숙. 크기 위험은 PoC로 관리 |
| 상승 작업자 | **.NET 10 Native AOT 콘솔, 작업 단위 실행 후 종료** | NFR-S3(상주 서비스 금지) 충족, 단일 파일·런타임 불필요·작업 집합 수십 MB |
| 예약 정리기(F-19) | **.NET 10 Native AOT 콘솔** | NFR-P6(50MB 이하) 충족 |
| IPC | **Named Pipe + 길이 접두 JSON 메시지(System.Text.Json 소스 생성기)** | ACL·호출자 PID·서명 확인이 가능하고 AOT·크기 부담 없음 |
| 설치 | **Inno Setup 6 (컴퓨터 범위 기본 + 사용자 범위 선택) + WinGet 등록** | 제거 시 '설정 되돌리기' 선택지(F-20-8), 이중 범위 설치, ARM64 지원 |
| 자동 업데이트 | **[향후 배포 시]** 자체 경량 업데이터(서명된 매니페스트 + Authenticode 검증 + 무인 설치). 현재는 로컬 빌드·재설치로 갱신하고 업데이터를 만들지 않는다 | 데이터 업데이트(설명 DB·매핑 표)와 같은 검증 경로 공유 |
| 서명 | **코드 서명 없음(개인용, [ADR-001](./decisions/adr-001-unsigned-trust-model.md)) + 데이터 파일 ECDSA 분리 서명 유지.** 바이너리 신뢰는 경로·ACL·SHA-256 허용 목록. [향후 배포 시] 원안: EV 코드 서명(클라우드 HSM), 5.3절 | NFR-R8(대체), NFR-R6 |
| 서버(최소) | **정적 CDN + MoR 결제 + 라이선스 SaaS로 시작**, 직접 구현이 필요하면 ASP.NET Core 최소 API | 운영 인력 최소화, NFR-S1(로컬 처리) |

---

## 1. 선정 기준

feature-spec.md 4장 비기능 요구사항과 권한 요구(C6, NFR-S3, 4.5절 '권한')를 기준으로 7개 기준을 정한다. 작업 설명의 6개 기준에 **K7 접근성·다국어**를 더했다(NFR-A·NFR-L이 MVP 출시 요건이고 UI 프레임워크에 따라 난도가 크게 달라짐).

| ID | 기준 | 가중치 | 무엇을 보는가 | 연결 요구사항 |
|---|---|---|---|---|
| K1 | Windows API 접근성 | 20 | Win32(레지스트리, 서비스, `SRSetRestorePointW`, `NetGetJoinInformation`), COM(작업 스케줄러 `IRegisteredTask`, WinGet `Microsoft.Management.Deployment`, WSC), WinRT, WMI/CIM, 이벤트 로그를 추가 래퍼 없이 쓸 수 있는가 | F-06·F-07·F-12·F-16·F-21·F-22·F-23 |
| K2 | 관리자 권한 분리 | 15 | 일반 권한 UI + 작업 단위 상승 프로세스 구조를 같은 언어·코드베이스로 만들 수 있는가, 상승 프로세스가 가볍고 공격 표면이 작은가 | C6, NFR-S3, NFR-R8(IPC 호출자 확인), T-5.4-4 |
| K3 | 성능·상주 메모리·크기 | 20 | 콜드 스타트 3초, UI 메모리 150MB, 예약 정리기 50MB, 설치 파일 60MB(런타임 포함), 상주 0개 | NFR-P3·P4·P5·P6·P8, 4.5절 '런타임 포함' |
| K4 | 배포·서명 | 10 | 런타임 포함 단일 설치, 사용자 범위 설치, ARM64 네이티브, 모든 실행 파일 서명(→ 현재는 서명 없음, 5.3절), 백신 오탐 위험 | NFR-P8, NFR-R6, NFR-R8, 4.5절 아키텍처 |
| K5 | 개발 생산성 | 15 | 도구(디자이너·핫 리로드·디버거), 라이브러리 생태계, 자동화 테스트 용이성, 자료량 | 3주 단위 반복, NFR-R7 회귀 테스트 |
| K6 | 팀 역량 | 10 | 기존 Java 경험에서 옮겨 오기 쉬운가(정적 타입·GC·OOP·DI·빌드 도구 개념) | — |
| K7 | 접근성·다국어 | 10 | UI Automation 속성 지정, 고대비·배율 225%, 재시작 없는 ko/en 전환, 리소스 파일 분리 | NFR-A1~A7, NFR-L1~L5 |

**점수 방식**: 기준별 1~5점(5 = 요구를 여유 있게 충족, 3 = 대응책을 써야 충족, 1 = 사실상 불가) × 가중치 ÷ 5 → 100점 만점.

---

## 2. UI 프레임워크 후보 비교

### 2.1 후보별 장단점

| 후보 | 장점 | 단점 |
|---|---|---|
| **C# / .NET 10 + WinUI 3** (Windows App SDK, 비패키지·자체 포함) | Windows 11 기본 앱과 같은 Fluent 디자인(신뢰감), Native AOT 지원으로 시작이 빠르고 배포 크기가 작음, UIA 지원 양호, Win10 1809+ 동작 | 비주얼 디자이너 없음, 서드파티 컨트롤 적음, AOT 제약(리플렉션·직렬화), x:Uid 리소스는 로드 시점 고정이라 **재시작 없는 언어 전환은 직접 바인딩 구현 필요**, 비패키지 배포 시 Windows App SDK 런타임 동봉·초기화 관리 필요, 프레임워크 버그 수정 주기가 WPF보다 불안정했던 이력 |
| **C# / .NET 10 + WPF** | 20년 가까이 검증된 데스크톱 프레임워크, .NET 9부터 Fluent 테마(`ThemeMode`) 제공, UIA·고대비·배율 지원 성숙, 바인딩 기반으로 **재시작 없는 언어 전환이 쉬움**, 디자이너·핫 리로드·서드파티 컨트롤·자료가 가장 풍부, ARM64 지원 | Native AOT·공식 트리밍 미지원 → 자체 포함 배포 크기가 큼(설치 파일 60MB 근접), 기본 스타일은 Fluent 테마를 써도 Win11 기본 앱과 미세하게 다름, 신규 기능 투자는 WinUI보다 적음 |
| **Tauri 2 (Rust) + 웹 UI** | 설치 파일이 매우 작음(WebView2 사용, 수 MB~10MB대), 웹 UI 생산성·디자인 자유도, Rust 백엔드에서 Win32 접근(`windows` 크레이트) | **WebView2 다중 프로세스로 UI 메모리가 커지기 쉬움**(150MB 목표 빠듯), Rust는 Java 팀에 학습 곡선 큼, COM(작업 스케줄러·WinGet) 호출이 .NET보다 번거로움, UI(TS)·백엔드(Rust) 두 언어 유지, 일부 PC의 WebView2 손상·정책 차단 시 앱 전체가 안 뜸 |
| **Electron** | 웹 생태계 최대, 크로스 플랫폼, 채용 쉬움 | **설치 파일 80~120MB·UI 메모리 150~300MB로 NFR-P5·P8 미충족**, Chromium 보안 패치 주기 추종 부담, Win32/COM 접근은 네이티브 애드온(C++) 필요, '무거운 최적화 앱'이라는 제품 메시지 모순 |
| **C++ / Qt 6** | 최고 수준의 성능·메모리·크기, Win32 직접 호출, Qt Quick 접근성 지원 | 개발 생산성 최저(메모리 안전·빌드 복잡도), Java 팀에 가장 먼 언어, 상용 사용 시 LGPL 준수(동적 링크·재링크 고지) 또는 **상용 라이선스 비용**, COM 호출 보일러플레이트 많음, Windows 네이티브 룩 재현에 손이 감 |

### 2.2 점수 표 (동일 기준, 1~5점)

| 기준 (가중치) | WinUI 3 | **WPF** | Tauri 2 | Electron | C++/Qt 6 |
|---|---|---|---|---|---|
| K1 Windows API 접근성 (20) | 5 | 5 | 3 | 2 | 5 |
| K2 관리자 권한 분리 (15) | 5 | 5 | 4 | 2 | 4 |
| K3 성능·메모리·크기 (20) | 4 | 3 | 4 | 1 | 5 |
| K4 배포·서명 (10) | 4 | 4 | 4 | 3 | 3 |
| K5 개발 생산성 (15) | 3 | 5 | 3 | 4 | 2 |
| K6 팀 역량(Java) (10) | 4 | 4 | 2 | 3 | 1 |
| K7 접근성·다국어 (10) | 4 | 5 | 3 | 3 | 3 |
| **합계 (100점 만점)** | **84** | **88** | **67** | **48** | **72** |

검산 (가중치 순서 K1×20, K2×15, K3×20, K4×10, K5×15, K6×10, K7×10):
- WinUI 3 = (5×20 + 5×15 + 4×20 + 4×10 + 3×15 + 4×10 + 4×10) ÷ 5 = 420 ÷ 5 = 84
- WPF = (5×20 + 5×15 + 3×20 + 4×10 + 5×15 + 4×10 + 5×10) ÷ 5 = 440 ÷ 5 = 88
- Tauri 2 = (3×20 + 4×15 + 4×20 + 4×10 + 3×15 + 2×10 + 3×10) ÷ 5 = 335 ÷ 5 = 67
- Electron = (2×20 + 2×15 + 1×20 + 3×10 + 4×15 + 3×10 + 3×10) ÷ 5 = 240 ÷ 5 = 48
- C++/Qt 6 = (5×20 + 4×15 + 5×20 + 3×10 + 2×15 + 1×10 + 3×10) ÷ 5 = 360 ÷ 5 = 72

순위: WPF 88 > WinUI 3 84 > C++/Qt 6 72 > Tauri 2 67 > Electron 48.

**점수 근거 메모**
- K1: .NET은 P/Invoke 소스 생성(CsWin32), COM 상호 운용, CsWinRT로 필요한 API를 모두 직접 호출한다. Tauri는 Rust `windows` 크레이트로 가능하지만 COM 사용성이 떨어지고, Electron은 네이티브 애드온이 필수다.
- K2: .NET UI를 고르면 상승 작업자(3장)를 같은 언어·같은 도메인 라이브러리(`Nimbus.Core`)로 만든다. Electron은 상승 작업자를 별도 언어로 만들어야 한다.
- K3: WinUI 3은 Native AOT로 시작 시간·크기가 유리하다. WPF는 ReadyToRun으로 시작 3초는 충족 가능하지만 자체 포함 설치 파일이 아키텍처별 약 45~55MB로 추정돼 60MB 목표에 여유가 적다(→ 8.3절 리스크 R1).
- K5·K7: WPF와 WinUI 3의 점수 차이는 대부분 여기서 난다. NFR-L2(재시작 없는 언어 전환)와 NFR-A3(UIA 100%)를 WPF는 표준 바인딩·자동화 피어로 바로 충족하고, WinUI 3은 자체 바인딩 계층과 컨트롤별 검증이 더 필요하다.

- C++/Qt 6은 3위(72점)지만 대안으로 고르지 않는다. 점수가 K1·K3(성능·API)에 몰려 있고 K5 생산성(2)·K6 팀 역량(1)이 최하위라 Java 팀이 MVP 일정 안에 안전한(메모리 안전한) 상승 작업자까지 만들기 어렵다.

**결론**: **WPF 선정**, WinUI 3을 1순위 대안으로 둔다. 두 후보는 같은 .NET·MVVM 구조를 쓰므로 뷰모델·도메인 코드는 공유되고, 크기 PoC가 실패하면 뷰 계층만 WinUI 3으로 바꾼다(R1 대응).

---

## 3. 백엔드(권한 상승 엔진) 언어·런타임

### 3.1 실행 모델: 상주 서비스 vs 작업 단위 상승 프로세스

| 항목 | Windows Service (.NET Worker Service 등) | **작업 단위 상승 프로세스** |
|---|---|---|
| UAC 동작 | 설치 시 1회 상승, 이후 무프롬프트 | 적용 시점마다 1회 UAC (C6과 일치) |
| 상주 | 항상 실행(지연 시작이라도 상주) — **NFR-P4·NFR-S3 위반** | 작업 끝나면 종료, 상주 0개 |
| 공격 표면 | SYSTEM 권한 IPC 엔드포인트가 항상 열려 있음 → 권한 상승 취약점의 대표 경로 | 작업하는 동안만, 실행한 UI 하나만 연결 허용 |
| 사용자 범위 설치 | 서비스 등록에 관리자 권한 필요 | 가능(8.3절 R3 배치 규칙 적용) |
| 백신 평판 | '상주 서비스 + 시스템 변경'은 PUA 휴리스틱 요인 | 상대적으로 낮음 |
| 적합 시점 | v2 여러 PC 관리(F-38), 원격 정책 적용 | **MVP~v1.x** |

→ MVP는 **작업 단위 상승 프로세스**. Windows Service는 F-38(v2)에서 재검토한다. 같은 명령 처리 코드를 서비스 호스트로 옮길 수 있도록 명령 처리부를 호스트와 분리해 둔다.

### 3.2 언어·런타임 비교

| 항목 | **.NET 10 Native AOT 콘솔** | .NET 10 (JIT, 런타임 동봉) | C++ (MSVC, Win32) | Rust (`windows` 크레이트) |
|---|---|---|---|---|
| 실행 파일 | 단일 exe, 약 5~15MB | 런타임 공유 시 작음, 단독이면 큼 | 1MB 미만~수 MB | 1~5MB |
| 시작 시간 | 수십 ms | 수백 ms | 수십 ms | 수십 ms |
| 작업 집합 | 약 10~30MB | 약 30~60MB | 약 5MB | 약 5MB |
| Win32/COM 접근 | CsWin32 소스 생성 P/Invoke, `ComWrappers` 소스 생성(AOT 호환) | 동일 + 리플렉션 기반 COM | 직접 | 직접(COM 사용성 중) |
| 메모리 안전 | 관리 코드 | 관리 코드 | **수동, 상승 프로세스의 메모리 버그 = 권한 상승 취약점** | 보장 |
| UI와 코드 공유 | `Nimbus.Core`(정책·검증·변경 기록 모델) 공유 | 공유 | 불가(이중 구현) | 불가 |
| DLL 하이재킹 표면 | 단일 파일, 동반 DLL 없음 | 런타임 DLL 다수 | 작음 | 작음 |
| 팀 역량(Java) | 높음 | 높음 | 낮음 | 낮음 |
| 제약 | 리플렉션·동적 코드 금지 → 직렬화는 소스 생성기 사용 | — | — | — |

→ **.NET 10 Native AOT 콘솔** 선정. C++·Rust 대비 크기·메모리 손해는 NFR 목표 안이고, 정책 검사(`\Microsoft\` 차단, `/ResetBase` 금지, 경로 검사)를 UI와 **같은 코드로 이중 검증**할 수 있다는 점이 안전성에서 더 크다. 예약 정리기(F-19)도 같은 방식으로 만든다(NFR-P6 50MB 이하).

### 3.3 .NET 버전

- **.NET 10 (LTS, 2025-11 출시, 2028-11 지원 종료)**. 작업 설명의 '.NET 8+'에 해당하며, .NET 8(LTS)과 .NET 9(STS)는 기준 시점에 이미 지원이 끝났다(2026-11).
- .NET 12(LTS, 2027-11 예정)로의 이전은 v2 계획에 포함한다. STS 버전(.NET 11)은 쓰지 않는다.

---

## 4. IPC 방식 비교

### 4.1 비교 표

전제: UI(일반 권한) ↔ 상승 작업자(관리자, 작업 단위 실행), 같은 PC·같은 로그온 세션. 메시지는 '명령 1건 → 진행률 여러 건 → 결과 1건' 패턴.

| 항목 | **Named Pipe (직접)** | gRPC over Named Pipe | COM (Out-of-proc / Elevation Moniker) | localhost HTTP |
|---|---|---|---|---|
| 접근 제어 | 파이프 ACL(현재 사용자 SID만), `PIPE_REJECT_REMOTE_CLIENTS`, `FILE_FLAG_FIRST_PIPE_INSTANCE` | Named Pipe와 동일(Kestrel 파이프 전송) | COM 보안·`LaunchPermission` 레지스트리 설정 | **같은 PC의 모든 프로세스·사용자가 접속 가능**, 토큰 인증 직접 구현 |
| 호출자 확인 | `GetNamedPipeClientProcessId` → PID·세션·Authenticode 서명자 확인 가능 | 가능(연결 콜백에서) | `CoGetCallContext` + 클라이언트 토큰 | 소켓으로는 PID 확인이 어려움(`GetExtendedTcpTable` 우회) |
| 상승 모델 적합성 | UI가 `runas`로 작업자 실행 → 작업자가 파이프 서버 생성 | 동일, 단 작업자에 Kestrel 호스팅 필요 | Elevation Moniker는 **HKLM COM 등록 필요 → 사용자 범위 설치와 충돌** | 작업자가 포트 열기 → 방화벽·포트 충돌 |
| AOT·크기 | 추가 의존성 없음 | ASP.NET Core·gRPC 포함으로 작업자 크기·시작 시간 증가, AOT 지원은 제한적 | `ComWrappers` 소스 생성으로 가능하나 등록·프록시/스텁 복잡 | Kestrel 또는 `HttpListener` 필요 |
| 타입 계약 | 직접 정의(JSON 스키마 + 소스 생성기) | `.proto`로 강한 계약·스트리밍 | IDL/TLB | OpenAPI 등 직접 |
| 스트리밍(진행률) | 쉬움(메시지 연속 전송) | 서버 스트리밍 1급 | 콜백 인터페이스 필요 | SSE/WebSocket 추가 |
| 백신 오탐 위험 | 낮음 | 낮음 | 낮음 | **중**(로컬 포트 리슨은 백도어 휴리스틱 요인) |
| 구현 난도 | 낮음~중 | 중 | **높음** | 낮음(보안 고려 시 중) |
| 종합 | **선정** | 서비스 상주 모델(v2) 전환 시 재검토 | 제외 | 제외 |

### 4.2 선정안: Named Pipe 프로토콜 개요

1. UI가 무작위 파이프 이름(GUID)과 일회용 256비트 토큰을 만들고, 서명 확인을 마친 작업자를 `ShellExecuteEx`(`runas`)로 실행한다. 인수: 파이프 이름, UI PID.
2. 작업자는 파이프 서버를 **최대 인스턴스 1, 첫 인스턴스 전용, 원격 거부, 현재 대화형 사용자 SID만 허용** ACL로 만든다.
3. 연결 시 작업자는 `GetNamedPipeClientProcessId`로 클라이언트 PID가 인수의 UI PID와 같은지, 같은 세션인지, 그 프로세스 이미지가 **우리 인증서로 서명**됐는지(`WinVerifyTrust` + 서명자 지문) 확인한다. 이후 첫 메시지로 토큰을 받는다(토큰은 파이프로만 전달, 명령줄에 넣지 않음).
4. 메시지: 4바이트 길이 + UTF-8 JSON. `System.Text.Json` 소스 생성기로 직렬화(AOT 호환). 명령은 **열거형 화이트리스트**(예: `DeleteSystemTemp`, `SetStartupApproved`, `CreateRestorePoint`)이며 임의 경로·임의 명령 실행 명령은 없다. 경로·대상 검증은 작업자 쪽에서 `Nimbus.Core` 정책으로 다시 한다.
5. 작업자는 유휴 60초 또는 UI 연결 종료 시 스스로 종료한다. 서비스 중지 같은 위험 단계 전에는 복구 플래그를 디스크에 먼저 기록한다(NFR-R5).

---

## 5. 설치·배포 비교

### 5.1 설치 형식 비교

| 항목 | MSIX | WiX (MSI) | **Inno Setup 6** | Microsoft Store | WinGet 등록 |
|---|---|---|---|---|---|
| 성격 | 패키지 형식 | 설치 형식 | 설치 형식 | 배포 채널(MSIX 또는 Win32 EXE/MSI) | 배포 채널(기존 설치 파일 URL) |
| 사용자 범위 설치 | 가능(기본) | 가능(제약 많음) | **가능, 설치 시 범위 선택 대화 상자** | 형식에 따름 | 형식에 따름 |
| 컴퓨터 범위(Program Files) | 가능 | 가능 | 가능 | 형식에 따름 | — |
| 제거 시 사용자 정의 동작 | **불가**(F-20-8 '설정 되돌린 뒤 제거' 구현 불가) | 사용자 정의 동작으로 가능 | Pascal 스크립트로 UI 포함 가능 | 형식에 따름 | — |
| 시스템 변경 제약 | **HKCU·AppData 쓰기 가상화** → `StartupApproved`·프라이버시 값 변경이 실제로 반영되지 않을 위험, 작업 스케줄러 등록·상승 실행에 추가 제약 | 없음 | 없음 | 형식에 따름 | — |
| ARM64 | 지원 | 지원 | 지원(`ArchitecturesAllowed=arm64`) | 지원 | 아키텍처별 매니페스트 |
| 자동 업데이트 | App Installer 파일로 내장 | 없음(직접 구현) | 없음(직접 구현) | MSIX는 Store가 처리, Win32는 직접 구현 | `winget upgrade`로 사용자가 갱신 |
| 학습·유지 비용 | 중 | **높음**(WiX 문법·MSI 규칙) | 낮음 | 중(인증 심사·정책) | 낮음(매니페스트 PR) |
| 라이선스 | 무료 | 오픈소스, 기준 시점 상용 사용자 유지보수비(OSMF) 정책 확인 필요 | 기준 시점 상용 사용 조건 재확인 필요(유료 라이선스여도 비용 낮음) | 개발자 계정(기준 시점 개인 무료화 여부 확인) | 무료 |
| 기업 배포(GPO/Intune) | 지원 | **최적** | EXE 래핑 필요 | Intune Store 연동 | Intune 연동 |
| 판정 | 제외(가상화·제거 동작) | v2 B2B(F-38)용 보조 | **주 설치 형식** | v1.x 보조 채널 | **MVP 출시 시 등록** |

### 5.2 자동 업데이트 방식 비교

| 방식 | 장점 | 단점 | 판정 |
|---|---|---|---|
| MSIX + App Installer | OS가 백그라운드 갱신·차분 다운로드 | MSIX 제외로 해당 없음 | 제외 |
| Velopack (Squirrel 후속) | 차분 업데이트, .NET 친화, 서명·채널 지원 | **사용자 범위(`%LOCALAPPDATA%`) 전용** → 상승 작업자가 사용자 쓰기 가능 폴더에 놓임(R3), 제거 UI 사용자 정의 제한 | 대안 |
| WinSparkle / NetSparkle | 앱캐스트 표준, 서명 검증 | 설치는 외부 설치 파일 실행 위임, UI 커스터마이즈 제한 | 대안 |
| **자체 경량 업데이터** | 데이터 업데이트(설명 DB·매핑 표·화이트리스트)와 같은 매니페스트·서명 검증 코드 공유, Inno Setup 무인 설치(`/VERYSILENT`) 연계, UX를 P4 원칙(공포 유도 없음)에 맞게 통제 | 차분 업데이트 없음(전체 설치 파일 ≤60MB 다운로드), 구현·테스트 비용 | **선정** |
| WinGet 위임만 | 구현 0 | WinGet 없는 Win10 PC(4.5절) 미지원, 갱신 시점 통제 불가 | 보조 |

**업데이트 흐름(선정안)**: 앱 실행 시(하루 1회 이하) CDN의 `manifest.json`과 분리 서명(`manifest.json.sig`, ECDSA P-256, 공개키는 앱에 내장)을 받아 검증 → 새 버전이 있으면 알림(강제 설치 없음) → 사용자가 동의하면 설치 파일 다운로드 → SHA-256 + Authenticode 서명자 지문 확인 → 앱 종료 후 무인 설치. 데이터 파일은 앱 재시작 없이 교체한다. 롤백 채널(이전 버전 매니페스트)을 유지한다.

### 5.3 코드 서명 — 하지 않음 (2026-12 결정)

개인이 자기 PC에서 쓰고 실행 파일을 원격에 올리지 않으므로 Authenticode 서명을 하지 않는다(근거·대체 신뢰 모델: [ADR-001](./decisions/adr-001-unsigned-trust-model.md), roadmap.md Q-6). 상승 작업자·IPC 상대방은 `%ProgramFiles%\Nimbus\` 아래 관리자 전용 경로 + 빌드 시 생성한 SHA-256 허용 목록(`trust-manifest.json`) + PID·세션·토큰 검사로 확인한다. 데이터 파일 ECDSA P-256 분리 서명은 유지하고 개인 키는 로컬에서만 만든다. 시작 프로그램 게시자 표시용 `WinVerifyTrust` 조회는 구현한다.

#### 5.3.1 [향후 배포 시] 코드 서명 원안

> 불특정 다수에게 배포할 때만 쓴다. 전환 절차는 ADR-001 5장.

- 대상: UI, 상승 작업자, 예약 정리기, 설치·제거 프로그램, 업데이트 설치 파일 전부(NFR-R8).
- 인증서: EV 코드 서명. 2023-06 이후 개인키는 HSM 보관이 필수이므로 **클라우드 HSM 서명**(Azure Key Vault + AzureSignTool, 또는 CA의 원격 서명 서비스)을 CI에서 호출한다. Microsoft의 관리형 서명 서비스(Trusted Signing 계열)는 기준 시점 가입 가능 국가·법인 요건을 확인해 비용이 낮으면 병행한다.
- EV 인증서도 2024년 이후로는 SmartScreen 평판을 즉시 주지 않으므로, 베타 기간 다운로드로 평판을 쌓고 Microsoft·안랩·이스트시큐리티에 출시 전 오탐 사전 신고를 한다(NFR-R6).
- 데이터 파일은 Authenticode 대상이 아니므로 ECDSA P-256 분리 서명을 쓴다. 서명 키는 HSM에 두고 릴리스 파이프라인에서만 접근한다.

---

## 6. 기타 라이브러리

| 영역 | 선정 | 대안·비고 |
|---|---|---|
| 호스트·DI | `Microsoft.Extensions.Hosting` + `Microsoft.Extensions.DependencyInjection` | 생성자 주입이라 Spring DI 경험과 직접 대응. AOT 호환 |
| MVVM | CommunityToolkit.Mvvm (소스 생성기) | Prism(무겁고 라이선스 변경 이력) |
| 로깅 | `Microsoft.Extensions.Logging` 추상화 + Serilog 파일 싱크(롤링, 7일), 성능 마커는 `EventSource`(ETW, NFR-P3 측정) | 상승 작업자·예약 정리기는 의존성 최소화를 위해 자체 경량 파일 로거. 로그에 사용자 파일 경로는 남기되 텔레메트리로 보내지 않음(NFR-S2) |
| 직렬화 | `System.Text.Json` 소스 생성기 | 변경 기록 JSON·IPC·매니페스트 공통 |
| Win32 P/Invoke | **Microsoft.Windows.CsWin32** (소스 생성, AOT 호환) | 레지스트리 고급 기능, `SRSetRestorePointW`, `NetGetJoinInformation`, `WinVerifyTrust`, `GetNamedPipeClientProcessId`, WSC(`wscapi`), 전원(`PowerSetActiveScheme`), `SystemParametersInfo` |
| 작업 스케줄러 | Task Scheduler 2.0 COM(`ITaskService`, `IRegisteredTask::put_Enabled`)을 CsWin32/`ComWrappers`로 직접 호출 | 관리형 래퍼(TaskScheduler NuGet)는 UI 쪽에서만 허용(AOT 비호환 가능성) |
| 서비스 | `System.ServiceProcess.ServiceController` + `ChangeServiceConfig`(F-09, v1.x) | — |
| 시스템 정보: WMI/CIM | `Microsoft.Management.Infrastructure`(MI, CIM) — `MSFT_PhysicalDisk`, `Win32_Tpm` 등 꼭 필요한 곳만 | `System.Management`(WMI)는 느리고 AOT 비호환. 상승 작업자·예약 정리기는 WMI 대신 Win32 API 우선 |
| 시스템 정보: 성능 | 프로세스 메모리는 `GetProcessMemoryInfo`, 시스템 카운터는 PDH(CsWin32) | `System.Diagnostics.PerformanceCounter`는 초기화가 느리고(수백 ms~초) 지역화 이름 문제 → 대시보드 3초 목표(NFR-P3)에 불리 |
| 이벤트 로그 | `System.Diagnostics.Eventing.Reader.EventLogReader`(이벤트 ID 100 `BootTime`) | — |
| WinGet | **WinGet COM API** (`Microsoft.WindowsPackageManager.ComInterop` NuGet, `Microsoft.Management.Deployment`) — **일반 권한 UI에서 호출**, 컴퓨터 범위 설치 관리자의 UAC는 WinGet/설치 관리자가 띄움 | 상승된 프로세스에서의 COM 활성화는 제약이 있어 쓰지 않음. COM 활성화 실패 시 `winget.exe` 호출로 대체하지 않고 Store 안내(F-12 예외 규칙) |
| 알림(토스트) | CsWinRT `ToastNotificationManager` + 시작 메뉴 바로가기 AUMID | 예약 정리기에서 토스트 1건(F-19) |
| 다국어 | `.resx` + `ResourceManager`, 바인딩 가능한 로컬라이저(문화권 변경 시 `PropertyChanged`)로 재시작 없이 전환 | 하드코딩 문자열 빌드 검사는 Roslyn 분석기(NFR-L3) |
| 테스트: 단위 | **xUnit v3** + NSubstitute + Shouldly, 커버리지 coverlet | FluentAssertions는 v8부터 상용 라이선스 → 쓰지 않음. Moq는 과거 SponsorLink 이슈로 제외. JUnit/Mockito 경험과 개념이 대응 |
| 테스트: 시스템 | 스캔 전후 스냅숏 비교(F-01 인수 조건), 롤백 왕복 테스트를 **Hyper-V 체크포인트 VM 행렬**(Win10 22H2, Win11 24H2·25H2, ARM64)에서 실행 | Windows Sandbox는 빠른 로컬 검증용 |
| 테스트: UI·접근성 | FlaUI(UIA3) 자동화, Accessibility Insights for Windows 자동 검사 | NFR-A3, NFR-P9 |
| 크래시 보고 | Sentry .NET SDK, **동의 시에만 초기화·전송**(F-28), `BeforeSend`에서 경로·사용자명 제거 | 자체 수집 엔드포인트(서버 7장) |
| 빌드·CI | GitHub Actions(Windows x64·ARM64 러너), `dotnet publish`(x64/ARM64 각각), 서명, Inno Setup 컴파일 | 재현 가능 빌드, SBOM 생성(CycloneDX) |

---

## 7. (선택) 서버 측 최소 백엔드

원칙: 스캔·정리·변경 기록은 100% 로컬(NFR-S1). 서버는 **배포물 전달·라이선스·동의한 텔레메트리**만 맡는다.

| 기능 | 1안: 관리형 서비스 조합 (**선정**) | 2안: 직접 구현 |
|---|---|---|
| 앱·데이터 업데이트 배포 | 객체 저장소 + CDN(Azure Blob + Front Door, Cloudflare R2 등)에 서명된 정적 파일 | 동일(서버 코드 불필요) |
| 결제 | MoR(Merchant of Record: Paddle 등)로 해외 결제·세금 처리, 국내 간편결제는 v1.x에 국내 PG(포트원·토스페이먼츠) 검토 | 국내 PG 직접 연동 + 세금계산 |
| 라이선스 | 라이선스 SaaS(Keygen 등): 3PC 활성화, 오프라인 유예 30일용 서명 토큰(F-29) | ASP.NET Core 최소 API + PostgreSQL, 라이선스 토큰은 ECDSA 서명 |
| 텔레메트리·크래시 | Sentry(SaaS 또는 자체 호스팅), 동의 시에만 | OpenTelemetry 수집기 |
| 운영 부담 | 낮음(서버 코드 0) | 중(가용성·보안 패치·개인정보 처리) |

- 직접 구현이 필요해지면 **ASP.NET Core 최소 API**를 우선한다(라이선스 토큰 형식·서명 검증 코드를 클라이언트와 공유). 팀의 Java 경험을 살려 **Spring Boot**로 만드는 것도 허용 범위이며, 이 경우 토큰 형식을 JSON + ECDSA 표준(JWS)으로 고정해 언어 독립성을 확보한다.
- 라이선스 서버 장애 시에도 Free 기능과 유예 기간 내 Pro 기능은 동작해야 한다(F-29 예외).

---

## 8. 최종 선정안과 근거, 리스크

### 8.1 최종 구성

```mermaid
flowchart LR
    subgraph User["일반 권한 (Medium IL)"]
        UI["Nimbus.Ui<br/>WPF .NET 10 · 자체 포함 · ReadyToRun"]
        SCHU["Nimbus.Scheduled (사용자 범위)<br/>.NET 10 Native AOT"]
    end
    subgraph Admin["관리자 권한 (High IL, 작업 단위)"]
        EW["Nimbus.Elevated<br/>.NET 10 Native AOT · 작업 후 종료"]
        SCHA["Nimbus.Scheduled (시스템 범위)<br/>최상위 권한 예약 작업"]
    end
    CORE["Nimbus.Core<br/>정책·검증·변경 기록 모델 (AOT 호환 라이브러리)"]
    UI -- "runas 실행 + Named Pipe(ACL·PID·서명 확인)" --> EW
    UI -. "WinGet COM API" .-> WG["WinGet"]
    UI -. "HTTPS: 매니페스트·데이터·라이선스" .-> CDN["CDN / 라이선스 SaaS"]
    UI --- CORE
    EW --- CORE
    SCHU --- CORE
    SCHA --- CORE
    TS["작업 스케줄러"] --> SCHU
    TS --> SCHA
```

| 구성 요소 | 기술 | 배치 |
|---|---|---|
| Nimbus.Ui | WPF, .NET 10, CommunityToolkit.Mvvm, Generic Host | 설치 폴더 |
| Nimbus.Core | .NET 10 클래스 라이브러리(`IsAotCompatible=true`) | 각 실행 파일에 포함 |
| Nimbus.Elevated | .NET 10 Native AOT 단일 exe | **관리자 보호 폴더(`%ProgramFiles%`)**만 |
| Nimbus.Scheduled | .NET 10 Native AOT 단일 exe | 예약 작업에 등록하는 실행 파일 경로는 사용자·시스템 범위 모두 `%ProgramFiles%` 아래(security-and-release.md M-4.4로 갱신, RO-12) |
| 설치·업데이트 | Inno Setup 6 + 자체 업데이터, WinGet 매니페스트 | x64·ARM64 설치 파일 각각 |

### 8.2 선정 근거 (기준 연결)

| 결정 | K1 API | K2 권한 분리 | K3 성능·크기 | K4 배포·서명 | K5 생산성 | K6 팀 | K7 접근성·다국어 |
|---|---|---|---|---|---|---|---|
| C# / .NET 10 | Win32·COM·WinRT 1급 지원(CsWin32, ComWrappers, CsWinRT) | UI·작업자·예약 정리기 한 언어, 정책 코드 공유로 이중 검증 | AOT로 작업자·정리기 소형화 | x64·ARM64 동일 툴체인 | 성숙한 IDE·테스트 생태계 | Java와 문법·GC·DI 개념 거의 동일 | — |
| WPF | 위와 동일 | — | ReadyToRun으로 시작 3초 목표 | 런타임 포함 자체 포함 배포 | 디자이너·핫 리로드·컨트롤 생태계 최대 | 자료 최다 | UIA·고대비·배율 성숙, 바인딩 언어 전환 |
| Native AOT 작업 단위 상승 | — | **NFR-S3 직접 충족**, 상주 공격 표면 없음 | 상주 0MB(NFR-P4), 정리기 50MB 이하(NFR-P6) | 단일 파일 서명, DLL 하이재킹 표면 축소 | — | — | — |
| Named Pipe | — | ACL·PID·서명자 확인으로 NFR-R8 'IPC 호출자 확인' 충족 | 의존성 0 | 로컬 포트 없음 → 오탐 위험 낮음 | 구현 단순 | — | — |
| Inno Setup + 자체 업데이터 | — | 컴퓨터 범위 기본 설치로 상승 바이너리를 보호 폴더에 배치 | 설치 오버헤드 작음, LZMA2 압축 | 사용자 범위 선택(4.5절), ARM64, 제거 시 '되돌리기'(F-20-8), 데이터 서명 검증 공유 | 학습 비용 낮음 | — | 설치 UI ko/en |

### 8.3 리스크와 대응 방안

| # | 리스크 | 영향 | 가능성 | 대응 방안 |
|---|---|---|---|---|
| R1 | **WPF 자체 포함 배포로 설치 파일이 60MB(NFR-P8)를 넘음** — WPF는 공식 트리밍·AOT 미지원 | 중 | 중 | 0주차 PoC에서 x64·ARM64 설치 파일을 실제로 빌드해 측정(LZMA2 solid, 위성 어셈블리 ko/en만 포함, 불필요한 런타임 구성 요소 제외). 초과 시 순서대로 ① 아키텍처별 분리 유지 + 미사용 언어 리소스 제거 ② NFR-P8 목표 재협의 ③ 뷰 계층만 WinUI 3 + Native AOT로 전환(뷰모델·도메인 공유 구조라 전환 비용을 뷰로 제한) |
| R2 | **백신·SmartScreen 오탐(NFR-R6)** — 파일 삭제, 작업 스케줄러 등록, 상승 프로세스 실행 조합은 PUA 휴리스틱 대상 | 상 | 중 | (현재 서명 없음: 오탐 시 Microsoft 제출 + 로컬 Defender 검사, ADR-001 3.7절. 아래는 [향후 배포 시] 원안) EV 서명 + 클라우드 HSM, 실행 파일 압축기(UPX 등) 사용 금지, PowerShell 호출은 F-03 1건(고정 인수)으로 한정하고 대체 API 조사, 릴리스마다 Defender·V3·알약·VirusTotal 검사를 CI 게이트로 운영, 출시 전 각 백신사 화이트리스트 사전 신고, 베타 기간 평판 축적 |
| R3 | **사용자 범위 설치 시 상승 바이너리가 사용자 쓰기 가능 폴더에 놓여 권한 상승 경로가 됨**(악성 코드가 작업자를 바꿔치기·DLL 심기) | 상 | 중 | 기본 설치를 컴퓨터 범위(`%ProgramFiles%`)로 하고, 사용자 범위 설치에서는 **[향후 배포 시 사용자 범위 설치를 다시 열면] 첫 상승 시 확인을 거친 작업자를 `%ProgramFiles%\Nimbus\`에 배치한 뒤 이후에는 그곳에서만 실행**. 실행 직전 UI가 경로·ACL·SHA-256 허용 목록 확인(현재 결정, ADR-001. 서명자 지문 확인은 [향후 배포 시]), 작업자는 단일 파일 AOT + `SetDefaultDllDirectories(System32)`로 DLL 탐색 제한. 시스템 범위 예약 작업도 보호 폴더 경로만 등록 |
| R4 | **Windows 업데이트로 API·레지스트리 경로·WinGet COM 동작이 바뀜** | 중 | 상 | 빌드별 매핑 표를 데이터 업데이트로 분리(앱 재배포 없이 수정), Windows Insider(Release Preview) 채널 VM으로 사전 검증, NFR-R7 회귀 행렬 자동화, WinGet COM 활성화 실패 시 기능만 비활성화하고 Store 안내(F-12) |
| R5 | **Native AOT 제약**(리플렉션·동적 COM 불가)으로 일부 라이브러리를 작업자에서 못 씀 | 중 | 중 | `Nimbus.Core`에 `IsAotCompatible=true`와 트리밍 분석기를 켜 빌드 경고를 오류로 처리, 작업자 의존성은 CsWin32·System.Text.Json 소스 생성기로 한정, WMI 대신 Win32 API 우선 |
| R6 | **팀의 Windows 데스크톱(.NET·Win32) 경험 부족** — Java 경험은 언어 전환에는 유리하지만 UAC·COM·WPF 바인딩은 새 영역 | 중 | 상 | 0주차 PoC를 '상승 작업자 왕복(UAC → 파이프 → `StartupApproved` 변경 → 롤백)' 수직 슬라이스로 잡아 핵심 위험을 먼저 학습, Win32·보안 코드는 2인 리뷰 필수, 보안 민감 부분(IPC 인증, 경로 검증)은 외부 보안 점검 1회(출시 전) |
| R7 | **코드 서명·배포 정책 변화**(인증서 최대 유효 기간 단축, HSM 의무, Store·WinGet 정책) | 중 | 중 | 클라우드 HSM 서명을 CI에 통합해 인증서 교체를 자동화, 서명자 지문 검증은 **복수 지문 허용 목록**(신·구 인증서 중첩 기간)으로 구현, 매니페스트 서명 키는 코드 서명 인증서와 분리 |
| R8 | **.NET 10 지원 종료(2028-11)** | 하 | 확정 | v2 로드맵에 .NET 12 LTS 이전(2028 상반기) 포함, 프레임워크 의존 API 최소화 |

### 8.4 0주차 PoC 범위 (선정안 검증 게이트)

1. WPF 셸 + Fluent 테마 + ko/en 실시간 전환 + 내레이터 읽기 확인 → K7
2. x64·ARM64 자체 포함 설치 파일 크기, 기준 PC A 콜드 스타트 시간, 대시보드 메모리 측정 → R1, NFR-P3·P5·P8
3. Native AOT 상승 작업자 + Named Pipe 인증(PID·서명) + `StartupApproved` 변경·롤백 왕복 → K2, R3, R5
4. Native AOT 예약 정리기 작업 집합 측정 → NFR-P6
5. 서명된 PoC 빌드의 Defender·V3·알약 검사 → R2

PoC 결과 R1이 실패하면 2장 결론에 따라 WinUI 3 전환 여부를 결정하고, 이 문서를 갱신한다.
