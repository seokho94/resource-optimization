> **기준 시점: 2026-12 (작성일 2026-12-09). 일정은 3주 스프린트·소규모 팀을 가정한 가안이며, 0주차 PoC(tech-stack.md 8.4절) 결과와 M1 중간 속도(velocity)로 다시 잡는다. 기능 범위는 feature-spec.md 1장·5장, 기술 선택은 tech-stack.md와 이후 설계 문서를 따른다.**

# 개발 로드맵: Windows PC 최적화 서비스

- 작업: RO-12 (상위: RO-2 PC 최적화 서비스 시스템 설계)
- 입력 자료: [경쟁 제품 리서치(RO-3)](../research/competitors.md), [최적화 기법 조사(RO-4)](../research/optimization-techniques.md), [제품 정의서(RO-5)](./product-definition.md), [기능 명세서(RO-6)](./feature-spec.md), [기술 스택(RO-7)](../design/tech-stack.md), [시스템 아키텍처(RO-8)](../design/architecture.md), [최적화 모듈 설계(RO-9)](../design/modules.md), [UI/UX 설계(RO-10)](../design/ui-ux.md), [보안·배포·컴플라이언스(RO-11)](../design/security-and-release.md)
- 참조 표기: `F-xx`·`NFR-xx`·`C1`~`C12`는 feature-spec.md, `K1`~`K10`·`P1`~`P7`·`A1`~`A5`는 product-definition.md, `R1`~`R8`은 tech-stack.md 8.3절 리스크, `AD-n`은 architecture.md 1.3절, `S-xx`는 ui-ux.md 화면, `M-n`(대응)·`O-n`(남은 결정)은 security-and-release.md를 뜻한다. 이 문서의 ID는 `MS-n`(마일스톤), `E-nn`(에픽), `RK-n`(리스크), `Q-n`(미결정 사항)이다.

---

## 0. 요약

| 마일스톤 | 기간(가안) | 목표 | 포함 기능 | 대표 완료 기준 |
|---|---|---|---|---|
| **M0 기반 구축** | 0~5주 | 기술 선택 검증, 엔진·IPC·이력·CI·서명의 뼈대 | F-20·F-21·F-22 기반, F-06 수직 슬라이스 | 0주차 PoC 5개 항목 통과, 서명된 빌드가 CI에서 나옴 |
| **M1 MVP 기능 완성** | 6~20주 | Must 15개 + 차별화 Should(F-07·F-08) 구현, 사내 알파 | Must 15 + F-07, F-08 | Must 15개 인수 조건 자동화 테스트 통과 (2026-12-11: 구현·자동 테스트 완료, 앱 연결·사람 확인 남음 → [m1-report.md](../reports/m1-report.md)) |
| **M2 공개 베타** | 21~29주 | MVP 25개 완성, 베타 채널로 실사용 검증·평판 확보 | MVP 나머지 Should·Could 8개 | crash-free ≥ 99.0%, 백신 탐지 0건, 롤백 성공률 ≥ 99% |
| **M3 정식 출시(MVP 릴리스)** | 30~32주 | feature-spec 5.1절 출시 게이트 통과, 안정 채널·WinGet·결제 상용화 | MVP 25개(신규 없음) | 출시 게이트 + 베타 승격 기준 충족 |
| **M4 확장 v1.x** | 출시 후 6개월 | 고급·Pro 기능 점진 추가, Store 채널 | v1.x 10개 | 기능별 인수 조건 + 가드레일 KPI(K5·K6·K7) 유지 |
| **M5 확장 v2** | v1.x 이후 | 게이머 실측 기능, B2B 확장 판단 | v2 3개 | Q-1(B2B) 결정 후 별도 계획 |

> **용어 정렬**: feature-spec.md의 릴리스 값 'MVP'(= 첫 공개 출시 범위)는 이 로드맵에서 **M1~M2에 구현하고 M3에 정식 출시**하는 범위다. 'v1.x'는 M4, 'v2'는 M5에 대응한다.

---

## 1. 마일스톤 상세

### 1.1 M0 기반 구축 (0~5주)

**목표**: tech-stack.md의 선정안(WPF + .NET 10, Native AOT 상승 작업자, Named Pipe, Inno Setup)이 NFR을 만족하는지 PoC로 먼저 확인하고, 모든 모듈이 올라탈 공통 기반(엔진·트랜잭션·이력·정의 파일·IPC·CI·서명)을 만든다. 핵심 위험(R1·R2·R3·R6)을 이 단계에서 학습한다.

| 항목 | 내용 |
|---|---|
| 포함 기능 ID | **F-20**(트랜잭션 실행기·저널·이력 저장소 기반, 화면 제외), **F-21**(복원 지점 생성 API 래퍼), **F-22**(관리되는 PC·에디션 감지와 `PolicyContext`), **F-06**(PoC 수직 슬라이스: `StartupApproved` 변경 → 롤백 왕복만) |
| 산출물 | 0주차 PoC 보고서(tech-stack.md 8.4절 5개 항목 측정값), 솔루션 골격(architecture.md 8장 프로젝트 구조, 참조 규칙 분석기), `Nimbus.Core`·`Nimbus.Platform.Windows`·`Nimbus.Engine`·`Nimbus.Storage`·`Nimbus.Definitions`·`Nimbus.Ipc` 초기 구현, 로컬 빌드 스크립트 `build/build.ps1`(빌드·정적 분석·단위 테스트·publish·SBOM, 원안의 CI 대체), 신뢰 모델 결정(서명 없음, ADR-001), VM 구성 가이드(Win10·Win11 2대 또는 Sandbox), 결정 기록(NFR-P8 판정) |
| 완료 기준 | ① PoC 5개 항목 통과 또는 대안 결정 기록(R1 실패 시 WinUI 3 전환 여부 결정, tech-stack.md 갱신) ② 상승 작업자 왕복(UAC → 양방향 인증 파이프 → 변경 → 롤백)이 Win10 22H2·Win11 25H2 VM에서 통과 ③ 저널 장애 주입 테스트에서 기록 실패 시 적용되지 않음(C5) ④ ~~태그 빌드가 서명·`signtool verify` 통과~~ → 로컬 `build.ps1`이 publish 3종과 SHA-256 허용 목록을 만들어 통과(서명 없음, [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md)) ⑤ ~~서명된 PoC 빌드의 Defender·V3·알약 검사~~ → 서명 없는 빌드의 Defender 검사 탐지 0건 ⑥ O-1·O-2는 결정됨(서명 안 함·해시 허용 목록), O-3 확인 완료 |

### 1.2 M1 MVP 기능 완성 (6~20주, 스프린트 5회)

**목표**: 출시 게이트에 필요한 Must 15개와, 차별화 핵심이라 옮기려면 별도 결정이 필요한 F-08 및 그 화면을 공유하는 F-07까지 구현한다. 사내·지인 대상 클로즈드 알파로 핵심 흐름(S1·S2·S4·S7 시나리오)을 검증한다.

| 항목 | 내용 |
|---|---|
| 포함 기능 ID | Must 15: **F-01, F-02, F-03, F-04, F-05, F-06, F-10, F-12, F-16, F-18, F-20, F-21, F-22, F-28, F-29** / Should: **F-07, F-08** |
| 산출물 | 모듈: Cleanup(F-02~F-05)·Startup(F-06~F-08)·Privacy(F-10)·AppUpdate(F-12)·Health(F-16·F-22) / 화면: S-01~S-11, S-13 / 정의 파일 v1: `cleanup-rules`, 설명 DB(국내 금융·보안 상위 30개), 프라이버시 빌드 매핑 표 / 라이선스 SaaS 연동(테스트 모드) / ko·en 리소스 / 알파 빌드(베타 채널 매니페스트 구조) |
| 완료 기준 | ① Must 15개의 feature-spec.md 인수 조건이 자동화 테스트(단위·VM 통합)로 통과 ② F-01 스캔 전후 스냅숏 동일, NFR-P1(스캔 시간)·NFR-P3(시작 3초) 기준 PC A 측정 충족 ③ 롤백 왕복 테스트(F-06·F-07·F-10) 성공률 100% ④ 설명 DB 상위 30개 매칭률 100%(F-08) ⑤ 텔레메트리 미동의 상태 네트워크 캡처에서 전송 0건(F-28) ⑥ 알파 참가자의 데이터 손실 신고 0건 |

> **M1 진행 상태 (2026-12-11, RO-75): 기능 구현·자동 테스트 완료, M1 완료 전.** 17개 기능 모두 모듈과 근거 자동 테스트가 있고 `build/build.ps1`에서 788개가 통과했다. F-29는 골격(`LocalLicenseProvider`, 항상 Pro), F-12는 업데이트 안내 방식(앱은 업데이트를 실행하지 않음)으로 범위를 바꿨다. 남은 일: ① 스캔 흐름·정리·시작 프로그램·예약 작업·프라이버시 화면을 앱에서 실제 모듈에 연결(지금은 빈 구현), ② WinGet COM 읽기 전용 조회 구현, ③ [사람 확인 체크리스트](../testing/m1-manual-verification.md) 수행, ④ 기준 PC A에서 콜드 시작·스캔 시간 측정. 완료 기준 ①~⑥ 판정과 근거는 [m1-report.md](../reports/m1-report.md) 7장에 있다.

### 1.3 M2 공개 베타 (21~29주, 스프린트 3회)

**목표**: MVP 25개를 모두 갖추고 베타 채널로 공개해 실사용 지표(크래시·롤백율·문제 신고)를 모은다. 이 기간 다운로드로 SmartScreen 평판을 쌓고 백신사 사전 신고를 마친다.

| 항목 | 내용 |
|---|---|
| 포함 기능 ID | **F-14, F-17, F-19, F-23, F-24, F-25, F-26, F-27** (MVP 나머지 Should 7 + Could 1) |
| 산출물 | 모듈: Storage(F-14)·Performance(F-23~F-26)·Health 확장(F-17) / `Nimbus.Scheduled`(F-19) / 화면: S-12, S-14, S-15, S-16(S-13 설정 > 도움말 섹션에 통합) / 원격 구성(킬 스위치)·규칙 철회 경로 / 베타 채널 배포(웹 CDN) / 오탐 사전 신고 기록 / 개인정보처리방침 초안(O-6 자문 반영) / 접근성 자동 검사 리포트 |
| 완료 기준 | ① 베타 기간 crash-free 세션 ≥ 99.0%(NFR-R1 베타 기준) ② 롤백 성공률 ≥ 99%(NFR-R2) ③ 주요 백신 PUA/악성 탐지 0건(NFR-R6) ④ 예약 실행 시 상주 프로세스 0개, 작업 집합 ≤ 50MB(NFR-P6) ⑤ 킬 스위치·규칙 철회를 베타 채널에서 훈련 1회 이상(SEV1 2시간 목표 리허설) ⑥ NFR-A1~A7 자동·수동 검사 통과, ko/en 번역률 100% |

> **M2 진행 상태 (2026-12 진행 중, RO-80)**: 개인용 전제(ADR-001)로 범위·완료 기준·작업 순서를 다시 정했다 → [m2-plan.md](./m2-plan.md). 베타 CDN·원격 구성·백신 사전 신고·개인정보처리방침·crash-free 텔레메트리는 제외 또는 로컬 대체(계획서 2장).

> **M2 상태 (2026-12-21, RO-98)**: 구현·자동 테스트는 끝났으나(기능 8개·화면 4개·M1 잔여 3건·안전 스위치, 테스트 1136개 통과) 사람 확인 M2-C1~C9가 미실행이고 실제 앱 스캔의 F-02~F-04 오류(RO-99)·웜 시작 시간(RO-100)이 남아 **'완료 전'** → [m2-report.md](../reports/m2-report.md), [m2-manual-verification.md](../testing/m2-manual-verification.md)

> 일정 위험 시 feature-spec.md 5.1절에 따라 F-26 → F-27·F-25 순으로 v1.x로 옮길 수 있다. **F-08·F-19는 옮기려면 별도 결정**(Q-9)을 거친다.

### 1.4 M3 정식 출시 — MVP 릴리스 (30~32주)

**목표**: 베타에서 안정 채널로 승격하고 웹·WinGet으로 정식 배포한다. 결제를 상용 모드로 전환한다.

| 항목 | 내용 |
|---|---|
| 포함 기능 ID | MVP 25개 전체: F-01~F-08, F-10, F-12, F-14, F-16~F-29 (신규 기능 없음, F-29 결제 상용 전환) |
| 산출물 | 안정 채널 매니페스트(단계적 출시 10% → 50% → 100%), WinGet 매니페스트 PR, 웹 다운로드 페이지, 개인정보처리방침·이용약관·환불 정책 게시, `security.txt`·취약점 신고 창구, 운영 문서(장애 등급·당직·포스트모템 양식), 출시 노트 ko/en |
| 완료 기준 | ① feature-spec.md 5.1절 출시 게이트: Must 15개 인수 조건 통과 + NFR-R1·R2·R4·R6 충족 ② security-and-release.md 5.5절 안정 승격 기준(베타 7일 이상, crash-free ≥ 99.5%, 백신 탐지 0, `NeedsAttention` 증가 없음, 차단 버그 0) ③ 설치 파일 크기 NFR-P8(또는 M0에서 재협의한 값) 충족 ④ 깨끗한 VM 스모크(새 설치 → 업데이트 → 롤백 → 되돌리기 포함 제거) 통과 ⑤ 출시 전 외부 보안 점검 1회 완료(R6 대응), 중대 발견 0건 |

### 1.5 M4 확장 v1.x (출시 후 6개월)

**목표**: MVP 운영으로 롤백·복원 지점 기반과 빌드 매핑 체계가 검증된 뒤 위험도가 높거나 데이터가 필요한 기능을 얹는다. Microsoft Store 채널과 국내 간편결제를 검토한다.

| 항목 | 내용 |
|---|---|
| 포함 기능 ID | **F-09, F-11, F-13, F-15, F-30, F-31, F-32, F-33, F-34, F-35** |
| 산출물 | `Nimbus.Modules.Services`(F-09), 블로트웨어 화이트리스트 정의 파일(F-31), 기간별 리포트(F-35), Store 제출(O-5 결정 후), 일본어 검토(NFR-L5) |
| 완료 기준 | ① 기능별 feature-spec.md 인수 조건 통과 ② 위험도 '상'·'중' 기능(F-09, F-31, F-32, F-34)은 베타 채널 2주 이상 선행 후 승격 ③ 가드레일 KPI 유지: K4 롤백율 ≤ 5%(기능별), K5 crash ≤ 0.5%, K6 문제 신고율 ≤ 0.3%, K7 PUA 0건 ④ 출시 후 6개월 KPI(K1~K10) 1차 평가 보고 |

> 순서 권고: F-35·F-33(위험 하) → F-13·F-11 → F-15·F-30 → F-09·F-31·F-32·F-34(위험 중~상, 복원 지점 필수 흐름 재검증 후).

### 1.6 M5 확장 v2 (v1.x 이후)

| 항목 | 내용 |
|---|---|
| 목표 | 게이머 대상 실측 기반 기능(F-36·F-37)과 B2B 확장 여부 판단(F-38). .NET 12 LTS 이전(R8) |
| 포함 기능 ID | **F-36, F-37, F-38** |
| 산출물 | PresentMon 계열 ETW 측정 모듈, `Nimbus.ServiceHost`(F-38 진행 시, architecture.md 3.3절), MSI 패키지·ADMX(B2B 진행 시), .NET 12 이전 계획 |
| 완료 기준 | ① F-37 측정값으로 F-36 안내의 근거를 제시할 수 있음(N14 준수) ② Q-1 결정 문서화, B2B 진행 시 별도 PRD·보안 설계(서비스 상주 모델 위협 모델링) 승인 ③ .NET 10 지원 종료(2028-11) 전 이전 완료 |

---

## 2. 기능 ↔ 마일스톤 배치표

| 마일스톤 | 기능 ID (feature-spec.md 1장) | 개수 |
|---|---|---|
| M0 (기반, 부분 구현) | F-20, F-21, F-22 기반 · F-06 수직 슬라이스 | — |
| M1 | F-01, F-02, F-03, F-04, F-05, F-06, F-07, F-08, F-10, F-12, F-16, F-18, F-20, F-21, F-22, F-28, F-29 | 17 |
| M2 | F-14, F-17, F-19, F-23, F-24, F-25, F-26, F-27 | 8 |
| M3 | (MVP 25개 출시, 신규 없음) | 25 누적 |
| M4 | F-09, F-11, F-13, F-15, F-30, F-31, F-32, F-33, F-34, F-35 | 10 |
| M5 | F-36, F-37, F-38 | 3 |

합계 38개(feature-spec.md 1장과 일치). 영구 제외 항목(feature-spec.md 5.3절)은 어느 마일스톤에도 넣지 않는다.

---

## 3. 구현 단계 에픽·스토리 초안

- 에픽은 구현 백로그로 옮길 때의 묶음이고, 스토리는 1~2스프린트 안에 끝낼 크기를 목표로 한 초안이다. 인수 조건은 관련 문서의 해당 절을 그대로 쓴다.
- '관련 설계 문서'의 절 번호는 각 문서 안의 절이다.

### 3.1 에픽 목록

| ID | 에픽 | 마일스톤 | 기능 ID | 관련 설계 문서 |
|---|---|---|---|---|
| E-01 | 0주차 PoC와 기술 검증 | M0 | F-06(슬라이스) | [tech-stack.md](../design/tech-stack.md) 8.4절, [security-and-release.md](../design/security-and-release.md) 7장 |
| E-02 | 솔루션 골격·CI·코드 서명 | M0 | — | [architecture.md](../design/architecture.md) 8장, [security-and-release.md](../design/security-and-release.md) 3.1·5.2·5.3절, [tech-stack.md](../design/tech-stack.md) 5.3·6장 |
| E-03 | 엔진·트랜잭션·변경 이력 | M0~M1 | F-20 | [architecture.md](../design/architecture.md) 4·5·6.3절, [modules.md](../design/modules.md) 1·2장 |
| E-04 | 권한 분리·IPC 인증 | M0 | — | [architecture.md](../design/architecture.md) 3장, [security-and-release.md](../design/security-and-release.md) 2.2·2.3절, [tech-stack.md](../design/tech-stack.md) 4장 |
| E-05 | 안전 장치: 복원 지점·보호 목록·관리되는 PC | M0~M1 | F-21, F-22 | [architecture.md](../design/architecture.md) 6장, [modules.md](../design/modules.md) 3.7절, [security-and-release.md](../design/security-and-release.md) 2.6절 |
| E-06 | 정의 파일·업데이트 배포 구조 | M0~M1 | F-08, F-10 데이터 | [architecture.md](../design/architecture.md) 7장, [modules.md](../design/modules.md) 4장, [security-and-release.md](../design/security-and-release.md) 2.4절 |
| E-07 | UI 셸·온보딩·원클릭·효과 리포트 | M1 | F-01, F-16, F-18, F-28 | [ui-ux.md](../design/ui-ux.md) 2장·S-01~S-06, [feature-spec.md](./feature-spec.md) 2.1·2.8절 |
| E-08 | 정크 파일 정리 모듈 | M1 | F-02, F-03, F-04, F-05 | [modules.md](../design/modules.md) 3.1절, [ui-ux.md](../design/ui-ux.md) S-07 |
| E-09 | 시작 프로그램·예약 작업·설명 DB | M1 | F-06, F-07, F-08 | [modules.md](../design/modules.md) 3.2절, [ui-ux.md](../design/ui-ux.md) S-08 |
| E-10 | 프라이버시 '권장' 등급 | M1 | F-10 | [modules.md](../design/modules.md) 3.4절, [ui-ux.md](../design/ui-ux.md) S-09 |
| E-11 | 앱 업데이트(WinGet) | M1 | F-12 | [modules.md](../design/modules.md) 3.5절, [ui-ux.md](../design/ui-ux.md) S-10 |
| E-12 | 변경 이력·롤백 화면 | M1 | F-20, F-21 | [ui-ux.md](../design/ui-ux.md) S-11, [architecture.md](../design/architecture.md) 4.3·6.3절 |
| E-13 | 라이선스·결제·해지 | M1~M3 | F-29 | [tech-stack.md](../design/tech-stack.md) 7장, [ui-ux.md](../design/ui-ux.md) S-12·S-13, [security-and-release.md](../design/security-and-release.md) 4.2절 |
| E-14 | 개인정보·텔레메트리·크래시 보고 | M1~M2 | F-28 | [security-and-release.md](../design/security-and-release.md) 4장·6.1절, [ui-ux.md](../design/ui-ux.md) S-01·S-13 |
| E-15 | 대시보드 확장·Win10 점검·대용량 파일 | M2 | F-14, F-17 | [modules.md](../design/modules.md) 3.6·3.7절, [ui-ux.md](../design/ui-ux.md) S-02·S-15 |
| E-16 | 성능 설정 | M2 | F-23, F-24, F-25, F-26 | [modules.md](../design/modules.md) 3.8절, [ui-ux.md](../design/ui-ux.md) S-14 |
| E-17 | 예약 자동 실행 | M2 | F-19 | [architecture.md](../design/architecture.md) 2.2절, [modules.md](../design/modules.md) 0.2·3.1절, [ui-ux.md](../design/ui-ux.md) S-12·5장 |
| E-18 | '하지 않는 이유'·도움말 콘텐츠 | M2 | F-27 | [ui-ux.md](../design/ui-ux.md) S-16, [optimization-techniques.md](../research/optimization-techniques.md) 5.3절 |
| E-19 | 접근성·다국어 | M1~M2 | (전 기능, NFR-A·NFR-L) | [ui-ux.md](../design/ui-ux.md) 6.4·7장, [feature-spec.md](./feature-spec.md) 4.3·4.4절 |
| E-20 | 테스트 인프라(VM 행렬·회귀) | M0~M3 | (전 기능, NFR-R7) | [modules.md](../design/modules.md) 5장, [tech-stack.md](../design/tech-stack.md) 6장 |
| E-21 | 배포 파이프라인·오탐 대응·출시 | M2~M3 | — | [security-and-release.md](../design/security-and-release.md) 3·5장 |
| E-22 | 운영·장애 대응(킬 스위치·규칙 철회) | M2~M3 | — | [security-and-release.md](../design/security-and-release.md) 6장 |
| E-23 | 서비스 최적화 프리셋 | M4 | F-09 | [modules.md](../design/modules.md) 3.3절, [feature-spec.md](./feature-spec.md) 2.4절 |
| E-24 | v1.x 고급·Pro 기능 묶음 | M4 | F-11, F-13, F-15, F-30~F-35 | [feature-spec.md](./feature-spec.md) 1장·5.2절, [optimization-techniques.md](../research/optimization-techniques.md) 5.2절 |
| E-25 | v2 게이머 실측·B2B 확장 | M5 | F-36, F-37, F-38 | [architecture.md](../design/architecture.md) 3.3·9장, [product-definition.md](./product-definition.md) 6.4절 |

### 3.2 스토리 초안

**E-01 0주차 PoC와 기술 검증** — [tech-stack.md](../design/tech-stack.md) 8.4절
- E-01-1 WPF 셸 + Fluent 테마 + ko/en 실시간 전환 + 내레이터 읽기 확인
- E-01-2 x64·ARM64 자체 포함 설치 파일 크기·콜드 스타트·대시보드 메모리 측정(R1, NFR-P3·P5·P8)
- E-01-3 Native AOT 상승 작업자 + Named Pipe 인증 + `StartupApproved` 변경·롤백 왕복(R3·R5)
- E-01-4 예약 정리기 작업 집합 측정(NFR-P6), 서명 없는 PoC 빌드의 Defender 검사(R2)
- E-01-5 ~~Trusted Signing 가입 가능 여부 확인~~(O-1·O-2는 서명 안 함으로 결정, ADR-001), `/DEPENDENTLOADFLAG` AOT 링커 전달 확인(O-3, 미확인)

**E-02 솔루션 골격·로컬 빌드(원안: CI·코드 서명)** — [architecture.md](../design/architecture.md) 8장, [security-and-release.md](../design/security-and-release.md) 5.3절
- E-02-1 `Nimbus.slnx`·`global.json`·중앙 패키지 버전·잠금 파일, 프로젝트 참조 규칙 분석기
- E-02-2 로컬 `build/build.ps1`(원안은 GitHub Actions): 빌드 → 정적 분석(금지 API·비밀 검사·취약 패키지) → 단위 테스트 → publish → SBOM
- E-02-3 ~~`release` Environment 서명 단계, `signtool verify` 누락 검사~~ → 서명 없음. `trust-manifest.json` 생성·개발 모드 문자열 검사로 대체(ADR-001). 서명 단계는 [향후 배포 시]

**E-03 엔진·트랜잭션·변경 이력** — [architecture.md](../design/architecture.md) 4·5장, [modules.md](../design/modules.md) 1·2장
- E-03-1 `IOptimizationModule`·`ModuleDescriptor`·단계별 컨텍스트(Scan 단계 쓰기 객체 없음, P-4)
- E-03-2 항목 상태 머신과 `SessionRunner`: 캡처 → 저널 flush → 적용 → 검증 → 보상 롤백(P-3)
- E-03-3 세션 JSON + JSONL 저널 저장소, 사용자·시스템 범위 분리와 ACL(AD-3·AD-4), 보존 1년/500세션
- E-03-4 중단 세션 감지·복구 플래그(NFR-R5), 외부 변경 감지(`ReadStateAsync`)

**E-04 권한 분리·IPC 인증** — [architecture.md](../design/architecture.md) 3장, [security-and-release.md](../design/security-and-release.md) 2.2절
- E-04-1 `ElevationLauncher`: 작업자 서명 확인 후 `runas` 실행, 세션당 UAC 1회(C6)
- E-04-2 양방향 인증 파이프(ACL·PID·세션·서명자 지문·토큰 해시, AD-5), 열거형 명령 화이트리스트
- E-04-3 IPC 위장·재생 공격 테스트(`Nimbus.Ipc.Tests`)

**E-05 안전 장치** — [architecture.md](../design/architecture.md) 6장
- E-05-1 복원 지점 정책(24시간 빈도 제한, 시스템 보호 꺼짐 처리, F-09는 '계속' 없음)
- E-05-2 보호 목록 L1~L4와 허용 루트, 핸들 기반 삭제·재분석 지점 차단(M-5)
- E-05-3 관리되는 PC·에디션 감지와 C8 잠금(`PolicyContext`), 감지 실패 시 관리되는 PC로 간주

**E-06 정의 파일·업데이트 배포 구조** — [architecture.md](../design/architecture.md) 7장, [modules.md](../design/modules.md) 4장
- E-06-1 `cleanup-rules` JSON Schema·L2 의미 검사 로더, 버전 최고 기록
- E-06-2 ECDSA P-256 분리 서명 검증, 매니페스트 재생 방지(M-3), 실패 시 이전 버전·내장본
- E-06-3 자체 업데이터: 매니페스트 확인(하루 1회 이하) → 동의 → 다운로드·검증 → 무인 설치

**E-07 UI 셸·온보딩·원클릭·효과 리포트** — [ui-ux.md](../design/ui-ux.md) S-01~S-06
- E-07-1 내비게이션·공통 레이아웃·고정 인포바(관리되는 PC), 금지 표현 검수 규칙(1.1절)
- E-07-2 온보딩(S-01): 텔레메트리 opt-in 원문 표시, 관리되는 PC 안내
- E-07-3 홈(S-02) 상태 목록 행 3초 표시, 느린 데이터 지연 채움(NFR-P3)
- E-07-4 스캔 진행·결과·미리보기·적용 결과(S-03~S-06), 효과 리포트(K1·K2 계산식)

**E-08 정크 파일 정리 모듈** — [modules.md](../design/modules.md) 3.1절
- E-08-1 사용자 범위(F-02 사용자 TEMP·WER, F-04, F-05) 스캔·적용
- E-08-2 시스템 범위(F-02 시스템 TEMP, F-03 서비스 중지·재시작, DO 캐시, DISM `/StartComponentCleanup`) — `/ResetBase` 금지 검사
- E-08-3 재부팅 대기 감지, 브라우저 실행 중 건너뜀, 여유 공간 전후 계산

**E-09 시작 프로그램·예약 작업·설명 DB** — [modules.md](../design/modules.md) 3.2절
- E-09-1 수집(Run·시작 폴더·StartupTask)과 `StartupApproved` 변경·롤백
- E-09-2 예약 작업(`\Microsoft\` 차단, XML 보관, `put_Enabled`), 업데이터 경고
- E-09-3 설명 DB 매칭(서명자+파일명+제품명), 국내 금융·보안 상위 30개 콘텐츠 ko/en
- E-09-4 부팅 시간 기준값 저장과 3회 부팅 후 비교 카드

**E-10 프라이버시 '권장' 등급** — [modules.md](../design/modules.md) 3.4절
- E-10-1 빌드별 레지스트리 매핑 표(Win10 22H2·Win11 24H2·25H2)와 매핑 없는 빌드 숨김
- E-10-2 정책 고정 감지, 적용 후 재확인, '값 없음' 롤백

**E-11 앱 업데이트(WinGet)** — [modules.md](../design/modules.md) 3.5절
- E-11-1 WinGet COM 가용성 확인, 없을 때 Store 안내
- E-11-2 업데이트 목록·선택 업데이트(기본 선택 없음), 실행 중 앱 대기, 결과 코드 문구 매핑
- E-11-3 국내 주요 앱 매니페스트 매칭 검증 목록, 오매칭 차단

**E-12 변경 이력·롤백 화면** — [ui-ux.md](../design/ui-ux.md) S-11
- E-12-1 세션 목록·상세·필터, 복원 지점 연결 표시와 `rstrui.exe` 열기
- E-12-2 항목별·세션·전체 롤백, 충돌 확인, 외부 변경 알림(자동 재적용 없음)
- E-12-3 제거 시 '설정 되돌린 뒤 제거'(F-20 상세 8번, Inno Setup 스크립트)

**E-13 라이선스·결제·해지** — [tech-stack.md](../design/tech-stack.md) 7장
- E-13-1 `ILicenseProvider`와 라이선스 SaaS 연동(3PC 활성화, 오프라인 유예 30일)
- E-13-2 MoR 결제 연동, 갱신 7일 전 고지, 앱 안 2클릭 해지, 14일 환불 안내
- E-13-3 라이선스 만료 시 Pro 기능 비활성화(F-19 예약 작업 '비활성화', 삭제 아님)

**E-14 개인정보·텔레메트리·크래시 보고** — [security-and-release.md](../design/security-and-release.md) 4장
- E-14-1 동의 상태 저장·철회, 수집 항목 원문 표시, 전송 데이터 정제(M-7)
- E-14-2 Sentry는 동의 후에만 초기화, 미동의 시 로컬 저장·다음 실행 때 매번 확인 전송
- E-14-3 네트워크 캡처 테스트(미동의 시 전송 0건, NFR-S2)

**E-15 대시보드 확장·Win10 점검·대용량 파일** — [modules.md](../design/modules.md) 3.6·3.7절
- E-15-1 Win11 요건 점검(TPM·보안 부팅·UEFI·CPU 목록), 위험 설정 원상 복구(F-17)
- E-15-2 대용량 파일 트리맵 + 표 보기, 휴지통으로만 이동, 온라인 전용 파일 제외(F-14)

**E-16 성능 설정** — [modules.md](../design/modules.md) 3.8절
- E-16-1 디스크 최적화 점검·`defrag /O`·`ScheduledDefrag` 켜기 롤백(F-23)
- E-16-2 전원 모드·구성표(Modern Standby는 오버레이만)(F-24), 시각 효과 프리셋(F-25), 게임 모드 토글(F-26)

**E-17 예약 자동 실행** — [architecture.md](../design/architecture.md) 2.2절
- E-17-1 `Nimbus.Scheduled` 호스트: 조건·라이선스·서명·원격 구성 캐시 확인 후 위험도 '하' 정리만
- E-17-2 작업 스케줄러 등록(사용자/최상위 권한), 예약 설정 화면(S-12), 결과 토스트 1건
- E-17-3 원격 구성 캐시 만료 시 실행하지 않음(security-and-release.md 6.3절)

**E-18 '하지 않는 이유'·도움말 콘텐츠** — [ui-ux.md](../design/ui-ux.md) S-16(S-13 설정 > 도움말 섹션의 Expander 4행)
- E-18-1 4개 항목(레지스트리·메모리 정리, Prefetch·SysMain, TCP 트윅) ko/en 설명과 대체 기능 링크

**E-19 접근성·다국어** — [ui-ux.md](../design/ui-ux.md) 6.4·7장
- E-19-1 UIA 속성 100%, 고대비·배율 225%·텍스트 200% 검사(FlaUI, Accessibility Insights)
- E-19-2 `.resx` 키 규칙·하드코딩 검사 Roslyn 분석기, 용어 대응표 확정

**E-20 테스트 인프라** — [modules.md](../design/modules.md) 5장
- E-20-1 파일 시스템·레지스트리 추상화 목, 모듈 왕복 테스트 템플릿
- E-20-2 Hyper-V 체크포인트 VM 행렬(Win10 22H2, Win11 24H2·25H2, ARM64) 자동화, 월간 누적 업데이트 후 2주 안 재검증
- E-20-3 인수 조건 ↔ 테스트 추적표 유지(modules.md 5.4절)

**E-21 배포 파이프라인·오탐 대응·출시** — [security-and-release.md](../design/security-and-release.md) 3·5장
- E-21-1 Inno Setup EXE(x64·ARM64, 이중 범위), 설치·업데이트·제거 스모크 게이트
- E-21-2 CI 백신 게이트(Defender·V3·알약·VirusTotal), 오탐 대응 24시간 절차, 출시 전 사전 신고
- E-21-3 베타/안정 채널 매니페스트, 단계적 출시, WinGet 매니페스트 PR

**E-22 운영·장애 대응** — [security-and-release.md](../design/security-and-release.md) 6장
- E-22-1 서명된 원격 구성(끄는 방향만), `sequence`·`expiresAt` 검증
- E-22-2 규칙 단위 철회와 진행 중 세션 반영, 크래시 루프 시 안전 모드
- E-22-3 장애 등급·당직·포스트모템 운영 문서, `security.txt`

**E-23 서비스 최적화 프리셋(v1.x)** — [modules.md](../design/modules.md) 3.3절
- E-23-1 비 Microsoft 서명 Win32 서비스 열거·의존 관계, 보수적 프리셋('수동'만)
- E-23-2 복원 지점 필수(실패 시 미진행), 시작 유형·지연 시작 롤백

**E-24 v1.x 고급·Pro 기능 묶음** — [feature-spec.md](./feature-spec.md) 5.2절
- E-24-1 F-11 프라이버시 '주의' 등급(HKLM 정책, 에디션 유효성)
- E-24-2 F-13 일괄·앱별 자동 업데이트(앱별 허용 방식, N12 준수)
- E-24-3 F-31 블로트웨어 화이트리스트 제거, F-32 Windows.old 삭제(결과 고지·별도 확인)
- E-24-4 F-15 중복 파일, F-30 게임/작업 세션 모드, F-33 드라이버 조회, F-34 네트워크 마법사, F-35 기간별 리포트

**E-25 v2 게이머 실측·B2B 확장** — [architecture.md](../design/architecture.md) 9장
- E-25-1 F-37 프레임타임 측정(ETW, 관리자 권한) → F-36 HAGS 안내
- E-25-2 F-38 진행 시 `Nimbus.ServiceHost`·MSI·정책 템플릿(B-1~B-7)

---

## 4. 주요 리스크와 대응

| ID | 분류 | 리스크 | 영향 | 가능성 | 대응 | 관련 |
|---|---|---|---|---|---|---|
| RK-1 | 기술 | WPF 자체 포함 배포로 설치 파일이 60MB(NFR-P8)를 넘음 | 중 | 중 | M0 PoC에서 실측. 초과 시 언어 리소스 제거 → NFR-P8 재협의 → 뷰 계층만 WinUI 3 전환 | R1, E-01 |
| RK-2 | 기술 | Windows 누적·기능 업데이트로 레지스트리 경로·API·WinGet COM 동작 변경 | 중 | 상 | 빌드 매핑 표를 정의 파일로 분리, Release Preview VM 사전 검증, 월간 회귀(NFR-R7), 실패 시 기능만 비활성화 | R4, E-20 |
| RK-3 | 기술 | Native AOT 제약으로 작업자에서 라이브러리 사용 불가 | 중 | 중 | `IsAotCompatible`·트리밍 분석기 경고를 오류로, 의존성 최소화 | R5 |
| RK-4 | 기술·보안 | 상승 작업자·IPC·삭제 경로를 통한 권한 상승·임의 파일 삭제(T-1·T-6) | 상 | 중 | 보호 폴더 배치, 양방향 인증, 핸들 기반 삭제, 외부 보안 점검 1회 | R3, M-1·M-4·M-5 |
| RK-5 | 일정 | 팀의 Windows 데스크톱(.NET·Win32·UAC·COM) 경험 부족 | 중 | 상 | M0 수직 슬라이스로 먼저 학습, Win32·보안 코드 2인 리뷰 | R6, E-01 |
| RK-6 | 일정 | MVP 25개 범위가 일정 대비 큼 | 중 | 중 | M2에 Should·Could 배치, 밀리면 F-26 → F-27·F-25 순으로 v1.x 이동(F-08·F-19는 별도 결정) | feature-spec 5.1절 |
| RK-7 | 일정 | SmartScreen 평판 축적·백신사 화이트리스트·Store 심사 기간이 출시를 늦춤 | 중 | 중 | M2 베타를 최소 7일 이상 운영해 평판 축적, 사전 신고는 M2 시작 시 제출, Store는 v1.x로 분리 | security-and-release 3.2·5.4절 |
| RK-8 | 법·정책 | [향후 배포 시에만 해당: 서명 없음 결정, ADR-001] 코드 서명 정책 변화(인증서 유효 기간 단축, HSM 의무), Trusted Signing 국내 법인 가입 불가 | 중 | 중 | 클라우드 HSM 서명 CI 통합, 복수 지문 허용 목록, O-1 대안(EV/OV + HSM) | R7, O-1 |
| RK-9 | 법·정책 | 개인정보 법령(국내법·GDPR) 고지·국외 이전·유출 신고 요건 미충족 | 상 | 하 | 기본 수집 0건, 출시 전 법률 자문(O-6), 처리방침 4.4절 항목 반영 | security-and-release 4장 |
| RK-10 | 법·정책 | 구독 자동 갱신·해지·환불 관련 소비자 보호 규정, 제품명 상표 충돌 | 중 | 중 | 갱신 7일 전 고지·2클릭 해지·14일 환불, MoR로 세금 처리, 제품명 상표·도메인 조사(Q-5) | product-definition 6.2절 |
| RK-11 | 오탐 | 백신·SmartScreen이 설치 파일을 PUA/악성으로 탐지(파일 삭제·작업 등록·상승 실행 조합) | 상 | 중 | EV/Trusted Signing, 패커 금지, PowerShell 호출 최소화, CI 백신 게이트, 탐지 시 배포 중단·24시간 대응 | R2, NFR-R6, K7 |
| RK-12 | 오탐(정리 규칙) | 정리 규칙 오류로 사용자 데이터 삭제 또는 잘못된 '정리 가능' 판정 | 상 | 하 | 규칙 시뮬레이션(VM diff)·2인 리뷰·베타 48시간 선행, 규칙 단위 긴급 철회(SEV1 2시간), 기본 선택은 위험도 '하'만 | security-and-release 5.2·6.3절, NFR-R4 |
| RK-13 | 제품 | 효과가 기대보다 작아(정리 용량·부팅 개선) 재사용·전환이 낮음 | 중 | 중 | 실측값 그대로 표시(부풀리지 않음), K1·K2·K3·K8을 베타에서 측정해 기본값·온보딩 보정 | K1~K3, K8 |

---

## 5. 미결정 사항

| ID | 항목 | 현재 상태·가정 | 선택지 | 결정 시점 | 근거 문서 |
|---|---|---|---|---|---|
| Q-1 | **B2C / B2B 범위** | 가정 A1(B2C 1차), A2(B2B 확장 옵션). F-38은 v2 Won't | B2C 유지 / 가족 PC(3PC) 중심 / 소규모 사업장·학교 B2B 진입 | M4 KPI 1차 평가 후 | product-definition.md 0장·6.4절, architecture.md 9장 |
| Q-2 | **수익 모델·가격** | 권고안: Freemium + Pro 연 구독(약 19,900원/년) + 평생(약 49,000원), 학생 30% | 권고안 확정 / 구독 단일 / 평생 단일, 가격대 조정 | M2 베타 중 사용자 인터뷰·설문 후, M3 전 | product-definition.md 6장 |
| Q-3 | **배포 채널** | 웹(CDN)·WinGet MVP, Store v1.x | Store 시점 앞당김 여부, Store에서 자체 업데이터 허용 범위(O-5) | v1.x Store 제출 전 | security-and-release.md 5.4절, tech-stack.md 5.1절 |
| Q-4 | **결제·라이선스 공급자** | MoR(Paddle 등) + 라이선스 SaaS(Keygen 등), 국내 간편결제는 v1.x 검토 | 공급자 선정, 국내 PG 도입 시점, 직접 구현 전환(ASP.NET Core 또는 Spring Boot) | M1 중반 | tech-stack.md 7장 |
| Q-5 | **제품명** | ✅ **결정됨(2026-12): Nimbus** — 사용자 확정. 프로젝트·파이프·경로에 반영(architecture.md 8장). 상표·도메인 조사는 외부 배포 시에만 필요 | (완료) | 완료 | product-definition.md 1.3절, [architecture.md](../design/architecture.md) 8장 |
| Q-6 | **코드 서명 방식** | ✅ **결정됨(2026-12): 서명 안 함**(개인용). 신뢰는 경로 + 관리자 ACL + SHA-256 허용 목록 + PID·세션·토큰. O-1(가입 주체)·O-2(서명자 신원)는 해소 불필요·대체로 닫음. 외부 배포 시 재개 | (완료) | 완료 | [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md), security-and-release.md 3.1절·7장 |
| Q-7 | **설치 파일 크기 목표** | NFR-P8 60MB | PoC 결과로 유지 / 재협의 / WinUI 3 전환 | M0 PoC 직후 | tech-stack.md 8.3절 R1 |
| Q-8 | **크래시 보고 '항상 보내기' 선택지** | 매번 동의(F-28) | 제공 / 미제공 | M1 | security-and-release.md 7장 O-7 |
| Q-9 | **F-08·F-19의 MVP 유지** | 차별화·수익 검증에 필요해 MVP 유지 | 일정 위험 시 v1.x 이동 여부 | M2 중반 일정 점검 | feature-spec.md 5.1절 |
| Q-10 | **Windows 11 23H2 지원 수준** | 제한 지원(최선 노력) | 제한 지원 유지 / 미지원 전환 | M3 전 | feature-spec.md 4.5절 |
| Q-11 | **개인정보 법률 검토 범위** | EU 대리인 필요 여부·국외 이전 고지 미정 | 영어권 출시 시점에 맞춰 범위 결정 | M3 전 | security-and-release.md 7장 O-6 |
| Q-12 | **추가 언어** | MVP ko/en, v1.x 일본어 검토 | 일본어 추가 / 보류 | M4 | feature-spec.md 4.4절 |
| O-1 | **서명 가입 주체·예산**(security-and-release.md 7장) | ✅ **결정됨(2026-12)**: 개인 사용이라 서명을 하지 않으므로 해소 불필요 | (완료) | 완료 | [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md) 1·2장 |
| O-2 | **서명자 신원 확정** | ✅ **결정됨(2026-12)**: 서명자 신원 대신 SHA-256 허용 목록(`IBinaryTrustVerifier`)으로 대체 | (완료) | 완료 | ADR-001 3.4절 |
| O-3 | **`/DEPENDENTLOADFLAG` AOT 링커 전달** | ✅ **결정됨(2026-12): 서명과 무관하게 유지**. 단 실제 적용 여부는 **미확인**이라 M1 초반에 확인한다(M0 보고서 위험 4번) | M1 초반 | 확인 대기 | ADR-001 1장, [m0-poc-report.md](../reports/m0-poc-report.md) |
