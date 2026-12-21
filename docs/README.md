> **기준 시점: 2026-12 (색인 작성일 2026-12-09). 모든 문서는 2026-12 시점의 공개 정보와 모델 지식을 기준으로 작성됐다. 가격·버전·지원 일정·정책·법령은 착수 전과 출시 전에 공식 자료로 다시 확인한다.**

# 문서 색인: Windows PC 최적화 서비스

이 폴더는 Windows PC 최적화 서비스의 리서치·기획·설계 문서를 모은 곳이다. 처음 읽는 사람은 [2. 권장 읽기 순서](#2-권장-읽기-순서)를 따르고, 문서끼리 내용이 다르면 [4. 기준 문서와 우선순위](#4-기준-문서와-우선순위)를 따른다.

---

## 1. 문서 목록

| 분류 | 문서 | 작업 | 한 줄 요약 |
|---|---|---|---|
| 리서치 | [research/competitors.md](./research/competitors.md) | RO-3 | 국내외 PC 최적화 제품 14종의 기능·가격·수익 모델 비교와 시장 시사점(과장 경고·번들·데이터 논란 등 신뢰 문제) |
| 리서치 | [research/optimization-techniques.md](./research/optimization-techniques.md) | RO-4 | Windows 최적화 기법별 동작·효과·위험도 조사, Win10/11 차이, MVP 포함·조건부·제외 권고 |
| 리서치 | [research/ux-benchmark-optimizers.md](./research/ux-benchmark-optimizers.md) | RO-14 | PC 정리·최적화 제품 12종의 UI/UX 웹 조사(첫 화면·CTA·스캔→결과→적용 흐름·결과 표현·다크 패턴), 비교표, 가져올 패턴 10개·피할 패턴 12개 |
| 리서치 | [research/ux-benchmark-monitors.md](./research/ux-benchmark-monitors.md) | RO-15 | 시스템 리소스 모니터 12종(작업 관리자·Process Explorer·HWiNFO·iStat Menus·활동 모니터·Grafana 등)의 수치·추이·목록·이상 강조 방식 조사, 비교표, 데이터별 권장 시각화, 화면별 적용 시사점 12개 |
| 리서치 | [research/ux-benchmark-disk-and-native.md](./research/ux-benchmark-disk-and-native.md) | RO-16 | 디스크 분석 도구 6종(WizTree·WinDirStat·TreeSize·DaisyDisk 등)의 뷰 조합·삭제 확인·색 범례 조사, Windows 1st-party 앱 7종의 레이아웃 수치, Microsoft Learn 가이드의 WPF Fluent 구현 가능성 판정, S-07·S-15 시사점 16개 |
| 리서치 | [research/ux-benchmark-synthesis.md](./research/ux-benchmark-synthesis.md) | RO-17 | UX 벤치마크 3건의 종합: 시장 공통 패턴, 현재 ui-ux.md의 'AI스러운' 신호 10가지 진단과 유지할 강점, 디자인 원칙 D1~D5·시각 언어·화면 S-01~S-16별 유지/수정/통합 방침, 결정 필요 사항 |
| 기획 | [planning/product-definition.md](./planning/product-definition.md) | RO-5 | 비전, 문제 정의, 페르소나 4명·시나리오 S1~S7, 제품 원칙 P1~P7, 차별화 D1~D7, 수익 모델 권고, KPI K1~K10, 범위 밖 N1~N14 |
| 기획 | [planning/feature-spec.md](./planning/feature-spec.md) | RO-6 | 기능 38개(F-01~F-38)의 MoSCoW·릴리스·위험도, 공통 규칙 C1~C12, 기능별 상세·인수 조건, 비기능 요구사항(NFR), MVP 25개 범위 |
| 기획 | [planning/roadmap.md](./planning/roadmap.md) | RO-12 | 마일스톤 M0~M5별 목표·포함 기능·완료 기준, 에픽·스토리 초안, 리스크, 미결정 사항 |
| 설계 | [design/tech-stack.md](./design/tech-stack.md) | RO-7 | 기술 스택 비교·선정: C#/.NET 10, WPF, Native AOT 상승 작업자, Named Pipe IPC, Inno Setup, 자체 업데이터, 서명, 최소 서버 |
| 설계 | [design/architecture.md](./design/architecture.md) | RO-8 | 컴포넌트 구성, 권한 분리·IPC 인증, 모듈 생명주기(Scan→Preview→Apply→Verify→Rollback), 이력 저장 스키마, 안전 장치, 정의 파일 배포, 폴더 구조 |
| 설계 | [design/modules.md](./design/modules.md) | RO-9 | 최적화 모듈 공통 인터페이스·데이터 모델, 모듈별 상세(정크·시작 프로그램·서비스·프라이버시·WinGet·대용량·상태·성능), 정리 규칙 JSON Schema, 테스트 전략 |
| 설계 | [design/ui-ux.md](./design/ui-ux.md) | RO-10, 재구성 RO-18·RO-19 | UX 원칙·디자인 원칙 D1~D5·금지 표현, IA·내비게이션, 시각 언어(아이콘·색·타이포·간격·데이터 시각화), 화면 16개(S-01~S-16) 와이어프레임과 화면별 참고 사례, 상태 처리, 알림·디자인 시스템·접근성·다국어 방침 |
| 설계 | [design/design-system.md](./design/design-system.md) | — | 디자인 시스템 구현: `src/Nimbus.Ui/Themes/` 리소스 사전 5개(토큰·글자·면·컨트롤), 라이트/다크 층 구조(창 배경→콘텐츠 레이어→카드), 버튼·간격·아이콘 사용 규칙, `UiStaticCheckTests` 자동 검사 |
| 설계 | [design/security-and-release.md](./design/security-and-release.md) | RO-11 | STRIDE 위협 12개와 대응, 코드 서명·오탐 대응, 개인정보 옵트인, CI→서명→패키징→배포 파이프라인, 킬 스위치·규칙 철회 |
| 설계 | [design/decisions/adr-001-unsigned-trust-model.md](./design/decisions/adr-001-unsigned-trust-model.md) | RO-23 | 코드 서명 없는 개인용 배포의 신뢰 모델(O-1~O-3 대체): 작업자 실행 전 확인·파이프 인증 검사표, IBinaryTrustVerifier(해시 허용 목록, 나중에 Authenticode), 개발 모드·정의 키 분실 절차, SmartScreen 동작, 남는 위험, 서명 전환 방법 |
| 개발 | [development/getting-started.md](./development/getting-started.md) | RO-46 | 개발 시작 가이드: 필요 도구, 빌드·테스트, 정의 파일 키 생성, 개발 모드 상승 테스트, 프로젝트 구조, 새 모듈 추가 절차 |
| 기획 | [planning/m2-plan.md](./planning/m2-plan.md) | RO-80 | M2 계획서(개인용 전제): 기능 8개·화면 4개·M1 잔여 3건, ADR-001로 바뀌는 항목 표(유지/대체/제외), 완료 기준 재정의와 확인 방법, 기능별 설계 결정·가정, 작업 순서·의존 관계, 사람 확인 항목 |
| 보고서 | [reports/m0-poc-report.md](./reports/m0-poc-report.md) | RO-45 | M0 PoC 5개 항목 결과 표(PoC 4만 실측 통과, 나머지 미측정), M0 완료 기준 ①~⑥ 판정(④⑤⑥은 서명 없음 결정으로 대체), R1 잠정 판정, 남은 위험과 M1 착수 전 할 일 |
| 보고서 | [reports/m1-report.md](./reports/m1-report.md) | RO-75 | M1 범위(F-29 골격, F-12 업데이트 안내 방식), 기능 17개 상태·근거 테스트 추적표, 빌드·테스트 실행 기록(788개 통과), `scripts/measure-m1.ps1` 측정값(시작·메모리·스캔 대리 값), 남은 위험(UI 모듈 미연결 등)과 M1 완료 기준 판정 |
| 보고서 | [reports/m2-report.md](./reports/m2-report.md) | RO-98 | M2 범위(기능 8개·화면 4개·M1 잔여 3건·안전 장치), 기능별 인수 조건 추적표(근거 테스트 클래스·개수, M1 '앱 미연결' 11개 상태 갱신), `build/build.ps1` 실행 기록(1136개 통과), `scripts/measure-m2.ps1` 측정값(NFR-P1·P2·P3·P5·P6), 남은 위험(실제 앱 스캔 F-02~F-04 오류, 웜 시작 시간 등)과 m2-plan.md 3절 완료 기준 판정 |
| 테스트 | [testing/m1-manual-verification.md](./testing/m1-manual-verification.md) | RO-75 | M1 이후 사람이 한꺼번에 확인할 체크리스트: M0 5.2절 5개(내레이터·UAC·설치 파일·VM 왕복·Defender)와 M1 4개(원클릭 정리·복원 지점·제거 시 되돌리기·업데이트 안내 명령)의 절차·기대 결과·기록 칸 |
| 테스트 | [testing/m2-manual-verification.md](./testing/m2-manual-verification.md) | RO-98 | M2 사람 확인 체크리스트 M2-C1~C9(Win10 VM·작업 스케줄러 실등록·defrag·전원·시각 효과·게임 모드·대용량 실측·안전 스위치 훈련·Defender·내레이터/고대비/배율·휴지통/OneDrive·WinGet COM)의 절차·기대 결과·기록 칸, M1 체크리스트와 겹치는 항목은 링크 |

---

## 2. 권장 읽기 순서

| 순서 | 문서 | 이 단계에서 얻는 것 | 필요한 사람 |
|---|---|---|---|
| 1 | [product-definition.md](./planning/product-definition.md) | 왜 만드는지, 누구를 위한지, 지켜야 할 원칙(P1~P7) | 전원 |
| 2 | [feature-spec.md](./planning/feature-spec.md) 1장·2.0절·5장 | 무엇을 만드는지(F-xx), 공통 규칙, MVP 범위 | 전원 |
| 3 | [roadmap.md](./planning/roadmap.md) | 언제 어떤 순서로 만드는지, 남은 결정 | 전원 |
| 4 | [tech-stack.md](./design/tech-stack.md) 0장·8장 | 무엇으로 만드는지와 그 이유 | 개발 |
| 5 | [architecture.md](./design/architecture.md) | 전체 구조, 권한 모델, 데이터 저장 | 개발 |
| 6 | [modules.md](./design/modules.md) | 담당 모듈의 계약·규칙·테스트 | 모듈 개발자 |
| 7 | [ui-ux.md](./design/ui-ux.md) | 화면·문구·상태 처리 | UI 개발·디자인·QA |
| 8 | [security-and-release.md](./design/security-and-release.md) | 보안 대응, 배포·운영 절차 | 개발·릴리스 담당 |
| 9 | [competitors.md](./research/competitors.md), [optimization-techniques.md](./research/optimization-techniques.md), [ux-benchmark-optimizers.md](./research/ux-benchmark-optimizers.md), [ux-benchmark-monitors.md](./research/ux-benchmark-monitors.md), [ux-benchmark-disk-and-native.md](./research/ux-benchmark-disk-and-native.md), [ux-benchmark-synthesis.md](./research/ux-benchmark-synthesis.md) | 결정의 근거(필요할 때 찾아 읽기) | 기획·모듈 개발자·디자인 |

- 빠르게 훑을 때는 각 문서의 0장(요약)이나 1장만 읽고, 상세는 담당 영역만 본다.
- 리서치 문서는 작성 순서로는 가장 앞이지만, 결론이 기획 문서에 반영돼 있으므로 근거 확인용으로 나중에 읽어도 된다. 모듈을 구현할 때는 optimization-techniques.md의 해당 절(예: `T-2.6`)을 함께 본다.

---

## 3. 문서 간 의존 관계

```mermaid
flowchart LR
    C["competitors.md<br/>RO-3"]
    T["optimization-techniques.md<br/>RO-4"]
    PD["product-definition.md<br/>RO-5"]
    FS["feature-spec.md<br/>RO-6"]
    TS["tech-stack.md<br/>RO-7"]
    AR["architecture.md<br/>RO-8"]
    MO["modules.md<br/>RO-9"]
    UX["ui-ux.md<br/>RO-10"]
    SR["security-and-release.md<br/>RO-11"]
    UB["ux-benchmark-*.md<br/>RO-14~RO-17"]
    RM["roadmap.md<br/>RO-12"]

    C --> T
    C --> PD
    T --> PD
    PD --> FS
    T --> FS
    C --> FS
    FS --> TS
    T --> TS
    PD --> TS
    FS --> AR
    TS --> AR
    T --> AR
    AR --> MO
    FS --> MO
    T --> MO
    FS --> UX
    PD --> UX
    TS --> UX
    AR --> UX
    UB --> UX
    AR --> SR
    TS --> SR
    FS --> SR
    MO --> SR
    FS --> RM
    AR --> RM
    MO --> RM
    UX --> RM
    SR --> RM
```

화살표는 '앞 문서를 입력 자료로 썼다'는 뜻이다(각 문서 머리말의 '입력 자료' 기준). 앞 문서를 고치면 화살표를 따라 뒤 문서의 영향을 확인한다.

---

## 4. 기준 문서와 우선순위

문서끼리 내용이 다르면 아래 기준 문서를 따른다. 뒤에 쓰인 설계 문서가 앞 문서를 **명시적으로** 구체화하거나 바꾼 경우(문서 안에 '바뀐 점'·'보완'으로 적힌 경우)는 뒤 문서가 우선한다.

| 주제 | 기준 문서 | 비고 |
|---|---|---|
| 제품 원칙·페르소나·KPI·범위 밖 항목 | product-definition.md | 원칙끼리 충돌하면 번호가 앞선 원칙 우선(P1 > P2 > …) |
| 기능 ID·이름·MoSCoW·릴리스·인수 조건·NFR | feature-spec.md | optimization-techniques.md 5장 권고보다 우선(아래 5.2 참조) |
| 마일스톤·일정·미결정 사항 | roadmap.md | feature-spec의 릴리스 값 MVP/v1.x/v2를 M1~M3/M4/M5로 배치 |
| 언어·프레임워크·IPC·설치·업데이트 방식 | tech-stack.md | 코드 서명 방식은 security-and-release.md 3.1절이 구체화 |
| 프로세스·권한 모델, 이력 저장, 정의 파일 배포, 프로젝트 구조 | architecture.md | IPC 토큰 전달은 architecture.md AD-5가 tech-stack.md 4.2절을 보완 |
| 모듈 인터페이스·데이터 모델 이름 | modules.md | architecture.md 4.1절의 타입 이름은 modules.md 0.3절 대응표로 읽는다 |
| 화면·문구·알림 | ui-ux.md | — |
| 위협 대응·서명·배포 채널·장애 대응 | security-and-release.md | — |

### 4.1 ID 표기 주의

여러 문서가 짧은 접두어를 각자 쓰므로 **어느 문서의 ID인지** 함께 읽는다.

| 표기 | 뜻 | 정의 문서 |
|---|---|---|
| `F-01`~`F-38`, `C1`~`C12`, `NFR-*` | 기능, 공통 규칙, 비기능 요구사항 | feature-spec.md |
| `P1`~`P7`, `S1`~`S7`, `K1`~`K10`, `N1`~`N14`, `D1`~`D7`, `A1`~`A5` | 제품 원칙, 시나리오, KPI, 범위 밖, 차별화, 가정 | product-definition.md |
| `T-2.6`처럼 **점이 있는** `T-` | 기법 조사의 절 번호 | optimization-techniques.md |
| `T-1`~`T-12`처럼 **점이 없는** `T-` | STRIDE 위협 | security-and-release.md |
| `K1`~`K7` (tech-stack.md 안에서만) | 기술 선정 기준 | tech-stack.md (KPI `K1`~`K10`과 다름) |
| `R1`~`R8` | 기술 리스크 | tech-stack.md 8.3절 |
| `P-1`~`P-7`(하이픈 있음), `AD-n`, `B-n` | 설계 원칙, 아키텍처 결정, B2B 연동 포인트 | architecture.md |
| `S-01`~`S-16`(하이픈 있음) | 화면 | ui-ux.md (시나리오 `S1`~`S7`과 다름) |
| `M-n`, `O-n`, `PR-n` | 위협 대응, 남은 결정, 개인정보 원칙 | security-and-release.md |
| `MS-n`, `E-nn`, `RK-n`, `Q-n` | 마일스톤, 에픽, 리스크, 미결정 사항 | roadmap.md |

---

## 5. 기준 시점과 재확인

| 문서 | 기준 시점(문서 첫 줄) | 재확인 대상 |
|---|---|---|
| competitors.md | 2026-12, 모델 지식 기준 | 경쟁 제품 가격·기능 |
| optimization-techniques.md | 2026-12, 모델 지식 기준 | Windows 빌드별 동작·지원 일정 |
| product-definition.md | 2026-12, 리서치 문서 기준 | 가격·수치 목표(MVP 검증 후 보정) |
| feature-spec.md | 2026-12, 제품 정의서·기법 조사 기준 | 수치 목표(MVP 실측 후 보정) |
| tech-stack.md | 2026-12-09 작성 | 버전·지원 기간·가격·정책, 크기·메모리 추정치(0주차 PoC로 보정) |
| architecture.md | 2026-12-09 작성 | Windows API 동작·제약(0주차 PoC) |
| modules.md | 2026-12-09 작성 | 레지스트리 경로·API 동작(PoC·VM 테스트) |
| ux-benchmark-optimizers·monitors·disk-and-native·synthesis.md | 2026-12-10 작성 | 경쟁 제품 UI 변경(웹 조사 확인일 2026-12-10), 정적 목업(T7) 확인 후 시각 수치 |
| ui-ux.md | 2026-12-09 작성, 2026-12-10 재구성 | 화면 구성(사용성 테스트·PoC), 간격·크기 수치(정적 목업 확인) |
| security-and-release.md | 2026-12-09 작성 | 인증서 요건·SmartScreen·스토어/WinGet 정책·개인정보 법령 |
| roadmap.md | 2026-12-09 작성 | 일정(PoC 결과·M1 속도로 재조정) |

- `[가정]`은 결정 근거가 아직 없는 항목, `[확인 필요]`는 기준 시점 이후 바뀌었을 수 있는 항목이다(architecture.md, modules.md, security-and-release.md에서 사용).
- 문서를 고치면 첫 줄의 기준 시점과 아래 변경 내역을 함께 갱신한다.

---

## 6. 문서 정합성 점검과 변경 내역

RO-12에서 모든 문서를 교차 점검했다. 바로잡은 내용과 의도된 차이를 아래에 남긴다.

### 6.1 바로잡은 내용 (2026-12-09, RO-12)

| # | 문서·위치 | 어긋난 내용 | 바로잡은 내용 | 기준 |
|---|---|---|---|---|
| CH-1 | [modules.md](./design/modules.md) 4.5절 5번 | 정의 파일 베타 선행 기간 '3일' | '48시간'으로 수정 | security-and-release.md 5.2·5.5·6.3절(48시간) |
| CH-2 | [ui-ux.md](./design/ui-ux.md) 2.3절 내비게이션 맵 | 외부 변경 감지를 '토스트 알림'에서 S-11로 이동하는 것으로 그림 | '앱 실행 시 인포바(A3)'로 수정 | 같은 문서 5.2절(A3는 인포바, 토스트는 A1뿐), feature-spec.md F-20 상세 5번 |
| CH-3 | [product-definition.md](./planning/product-definition.md) 6.2절 Pro 목록 | '서드파티 서비스·예약 작업 관리'를 Pro로 표기 | '서드파티 서비스 관리(서비스 프리셋)'로 수정. 예약 작업 관리(F-07)는 Free | feature-spec.md 1장 F-07(Free), F-09(Pro) |
| CH-4 | [feature-spec.md](./planning/feature-spec.md) 4.2절 NFR-R8 | 'EV 코드 서명'으로 고정 | 'Trusted Signing 1순위, 불가 시 EV + 클라우드 HSM'으로 수정 | security-and-release.md 3.1절 결정 |
| CH-5 | [tech-stack.md](./design/tech-stack.md) 8.1절 배치 표 | `App.Scheduled` 사용자 범위 작업을 '설치 폴더'(사용자 범위 설치 시 사용자 쓰기 가능 폴더)에서 실행 | 예약 작업 실행 파일은 사용자·시스템 범위 모두 `%ProgramFiles%` 아래로 수정 | security-and-release.md M-4.4, tech-stack.md R3 |
| CH-6 | [security-and-release.md](./design/security-and-release.md) 5.1절 | Inno Setup 행의 시점 'MVP'에 Store가 함께 적혀 Store 채널도 MVP로 읽힘 | 'Store 채널은 v1.x(5.4절)' 명시 | 같은 문서 0장·5.4절, tech-stack.md 5.1절 |
| CH-7 | [architecture.md](./design/architecture.md) 8장 폴더 구조 | `docs/design/` 주석에 tech-stack.md·architecture.md만 있음 | 현재 설계 문서 5개와 색인(README) 위치로 갱신 | 실제 파일 목록 |

- **서명자 지문 검증 표기**: tech-stack.md 4.2·5.2절과 architecture.md 3.2·7.3절(`signerThumbprints`)은 '서명자 지문' 확인으로 적혀 있다. Trusted Signing을 쓰면 지문이 자주 바뀌므로 security-and-release.md 3.1절에 따라 **`ISignerPolicy`로 추상화한 서명자 신원 검증**(EV/OV면 지문 허용 목록)으로 읽는다. 해당 문장은 고치지 않고 이 규칙으로 통일한다.

### 6.1.1 UI/UX 재구성(벤치마크 반영) (2026-12-10, RO-13: RO-14~RO-19)

시중 제품 UI/UX 조사(RO-14~RO-16)와 종합(RO-17)을 근거로 [ui-ux.md](./design/ui-ux.md)를 같은 파일에서 고쳐 썼다(RO-18: 1~2장·시각 언어·S-01~S-06, RO-19: S-07~S-16·4~7장·부록). 제품 원칙 P1~P7, 공통 규칙 C1~C12, 금지 표현, WCAG 2.2 AA, UI 기술 전제는 바꾸지 않았다.

| # | 위치 | 바꾼 내용 | 기준 |
|---|---|---|---|
| CH-8 | ui-ux.md 1장·2.5절 | 디자인 원칙 D1~D5와 시각 언어(단색 글리프, 색 3층, 타이포 위계, 간격 위계, 시각화 4곳, 문구 밀도) 추가. UX-1~8은 내용 유지, 중복 서술만 축소 | [ux-benchmark-synthesis.md](./research/ux-benchmark-synthesis.md) 4장 |
| CH-9 | ui-ux.md 3장 | 화면을 4유형으로 구분. S-02 타일 격자 → 상태 목록 + 상세, S-04·S-05·S-08·S-14 표 중심, S-07 범주 Expander, S-15 표 우선 + 트리맵 보조 + 담기·검토, 모든 화면에 '참고 사례' | 같은 문서 4.3절 |
| CH-10 | ui-ux.md S-16 | 독립 화면에서 S-13 설정 > 도움말 섹션의 Expander 4행으로 통합. 화면 ID·F-27 추적·홈 링크는 유지 | synthesis 5장 결정 6 |
| CH-11 | ui-ux.md 4~7장·부록 | 이모지·기호 아이콘 제거(Segoe Fluent 글리프 이름 표기), 타일 → 상태 목록 행, 5.3 금지 표현을 1.1로 통합, 6장 시각 언어 중복 제거와 컴포넌트 목록(용량 막대·막대 비교·트리맵·정리 목록 등) 갱신, 7.4 용어 추가, 부록 A·B 갱신 | 같은 문서 |
| CH-12 | roadmap.md | 화면 참조를 새 구조에 맞춤(S-16은 S-13 도움말 섹션 통합, 홈 '타일' → 상태 목록). 없어진 화면 ID는 없음 | ui-ux.md 3.0절 |

- **확인이 필요한 가정**(synthesis 5장): F-16 '타일 7개'를 상태 목록 7행으로 읽는 해석, C4 '되돌릴 수 없음' 표시 단위(범주·작업), F-27 '도움말 화면'을 S-13 도움말 섹션으로 읽는 해석, C2의 S-15 정리 목록 해석. feature-spec.md 본문은 이번에 고치지 않았다.
- 간격·크기 수치는 정적 목업(T7, 우선순위 LOW) 확인 전의 초안이다.

### 6.1.2 M0 반영(2026-12) (2026-12-11, RO-46: RO-21 M0 기반 구축의 문서 정합성)

M0 구현 결과와 사용자 결정(제품명 Nimbus, 개인용·코드 서명 없음, 원격 CI 없이 로컬 빌드)을 설계 문서에 반영했다. 근거는 [ADR-001](./design/decisions/adr-001-unsigned-trust-model.md)과 [m0-poc-report.md](./reports/m0-poc-report.md)다. 서명·CI·CDN 전제의 설계는 삭제하지 않고 **[향후 배포 시]** 로 표시해 남겼다.

| # | 문서·위치 | 바꾼 내용 | 기준 |
|---|---|---|---|
| CH-13 | architecture.md·modules.md·security-and-release.md·feature-spec.md | 제품명 자리 표기를 Nimbus로 교체(경로·파이프 `\.\pipe\Nimbus.*`·`%ProgramData%\Nimbus` 등). 1장 제품명 문구 갱신 | roadmap.md Q-5 |
| CH-14 | architecture.md 8장 외 설계·기획 문서 전반 | `App.*` → `Nimbus.*`. 8장 폴더 구조를 실제 저장소(`src/`·`tests/`·`tools/`·`build/`)에 맞추고 `ResourceOptimizer.slnx` → `Nimbus.slnx`, `.github/workflows`·`sign.ps1` → 로컬 `build/build.ps1` | 실제 저장소 구조 |
| CH-15 | architecture.md 3.1·3.2절, 7장 머리말 | 작업자 실행 전 '서명자 지문 확인' → `IBinaryTrustVerifier`(경로·ACL·SHA-256 허용 목록). 사용자 범위 설치 미지원. 7장(CDN·업데이터·Authenticode)은 '향후 배포 시'로 표시 | ADR-001 3장 |
| CH-16 | tech-stack.md 0장·5.3절·R2·R3 | 서명 행·5.3절을 '서명 안 함'으로 바꾸고 원안은 5.3.1 '향후 배포 시'로 이동. 자동 업데이트는 향후 배포 시 | ADR-001 2장 |
| CH-17 | security-and-release.md 0장·2.2(M-1.3)·2.3(M-2.1)·3.1·7장 | 3.1절을 '서명하지 않는다' 결정으로 바꾸고 기존 비교표는 3.1.1 '향후 배포 시'로 이동. O-1·O-2를 결정됨으로, O-3은 '미확인'으로 표시 | ADR-001 1·6장 |
| CH-18 | roadmap.md M0 산출물·완료 기준, E-01-4·5, E-02, RK-8, 5장 | Q-5(Nimbus)·Q-6(서명 안 함)을 결정됨으로 표시, O-1~O-3 행 추가, 완료 기준 ④⑤⑥을 서명 없는 기준으로 바꿈 | ADR-001, m0-poc-report.md |
| CH-19 | [development/getting-started.md](./development/getting-started.md) 신설 | 필요 도구, 빌드·테스트, 정의 파일 키 생성, 개발 모드 상승 테스트, 프로젝트 구조, 새 모듈 추가 절차 | — |

- **고치지 않은 것**: ui-ux.md·feature-spec.md·product-definition.md의 코드 서명·EV 언급(NFR-R8 등)은 요구사항 원문이라 그대로 두었다. 현재 유효한 기준은 ADR-001이며 6.2절 '코드 서명 방식' 행을 같이 본다. 위 6.1·6.1.1절과 6.2절의 `App.*` 표기는 당시 변경 내역의 역사적 인용이다.
- **남은 확인**: O-3(`/DEPENDENTLOADFLAG`)은 확인 기록이 없다. 서명 전제로 쓴 feature-spec.md NFR-R8·product-definition.md의 서명 문구는 외부 배포를 시작할 때 다시 본다.

### 6.2 의도된 차이 (수정하지 않음)

| 주제 | 앞 문서 | 뒤 문서 | 정리 |
|---|---|---|---|
| MVP 범위 | optimization-techniques.md 5.1절은 예약 작업을 '조건부', 게임/작업 모드 일시 전환을 'MVP'로 권고 | feature-spec.md는 F-07(예약 작업)을 MVP Should, F-30(게임/작업 세션 모드)을 v1.x로 결정 | 리서치는 권고, **feature-spec.md 결정이 기준** |
| 코드 서명 방식 (2026-12 갱신: 서명 안 함으로 결정, 6.1.2절·ADR-001. 아래는 원안 비교) | tech-stack.md 0장·5.3절: EV + 클라우드 HSM, Trusted Signing은 병행 검토 | security-and-release.md 0장·3.1절: Trusted Signing 1순위, 불가 시 EV/OV + 클라우드 HSM | 뒤 문서가 구체화. 최종 결정은 roadmap.md Q-6(O-1) |
| IPC 토큰 전달 | tech-stack.md 4.2절: 토큰은 파이프로만 전달 | architecture.md AD-5: 토큰 해시를 명령줄로 넘기고 양방향 인증 | architecture.md가 명시적으로 보완 |
| 모듈 타입 이름 | architecture.md 4.1절 `ChangePlan`·`PlanItem`·동기 `Preview` | modules.md `ChangeSet`·`PlannedChange`·`PreviewAsync` | modules.md 0.3절 대응표가 기준 |
| 모듈 프로젝트 | architecture.md 8장에 `App.Modules.Services`·`App.Modules.Storage` 없음 | modules.md 0.1절에서 추가 | modules.md가 명시적으로 추가 |
| 릴리스 이름 | feature-spec.md 릴리스 'MVP'(= 첫 공개 출시) | roadmap.md M1(구현)·M2(베타)·M3(정식 출시) | MVP 범위는 같고 출시까지의 단계를 나눈 것 |
| 오프라인 예약 정리 | feature-spec.md F-29: Pro 오프라인 유예 30일 | security-and-release.md 6.3절: 원격 구성 캐시가 만료(`expiresAt`, M-3.3 기준 최대 14일)되면 예약 정리기는 실행하지 않음 | 모순은 아니다(예약 정리는 4.5절 오프라인 핵심 기능이 아님). 오프라인 Pro 사용자는 라이선스 유예 안이라도 원격 구성 만료 뒤 예약 정리가 멈추고 수동 정리는 계속된다 |
| 크래시 보고 | feature-spec.md F-28: 매번 동의 | security-and-release.md 4.2절: '항상 보내기' 선택지 `[가정]` | 결정 전까지 feature-spec.md(매번 동의)가 기준. roadmap.md Q-8(O-7) |
| `F-20-8` 표기 | — | tech-stack.md, security-and-release.md | feature-spec.md 2.10절 F-20 상세 동작 8번(제거 시 '설정 되돌리기')을 뜻한다. 별도 기능 ID가 아니다 |
| 이름이 비슷한 프로젝트 | architecture.md `App.Storage`(이력·설정 저장소) | modules.md `App.Modules.Storage`(F-14 대용량 파일 탐색) | 서로 다른 프로젝트다. 구현 착수 시 F-14 프로젝트 이름 변경(예: `App.Modules.DiskUsage`)을 검토 |
| 입력 자료 목록 | ui-ux.md는 modules.md를, security-and-release.md는 본문에서 쓰는 ui-ux.md를 입력 자료에 적지 않음 | — | 내용 충돌은 없음. 3장 의존 관계 그림은 머리말 입력 자료 기준 |
