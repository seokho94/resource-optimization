> **기준일: 2026-12-10 (웹 조사 수행일)**

# PC 정리·최적화 제품 UI/UX 벤치마크

- 작업: RO-14 (상위: RO-13 시중 서비스 UI/UX 벤치마크 기반 UI/UX 설계 재구성)
- 작성 방식: 웹 조사(WebSearch·WebFetch). 공식 제품 페이지·도움말, Microsoft Support/Learn, 리뷰 기사, 오픈소스 저장소의 소스 코드
- 관련 문서: 기능·가격 비교는 [competitors.md](./competitors.md)에 있다. 이 문서는 화면 구성·흐름·시각 언어·문구 같은 **UI/UX 관점만** 다룬다. 결과는 [../design/ui-ux.md](../design/ui-ux.md) 재구성(RO-13)의 근거로 쓴다.

---

## 1. 조사 개요

### 1.1 목적
- 시중 PC 정리·최적화 제품이 **첫 화면, 주 동작(CTA), 스캔 → 결과 → 적용 흐름, 결과 표현, 시각 언어, 문구**를 어떻게 설계하는지 확인한다.
- 우리 설계(ui-ux.md)가 'AI가 만든 것 같은' 인상을 주는 원인을 찾기 위해, 실제 제품이 쓰는 구체적인 레이아웃·라벨·숫자 표현을 수집한다.
- 신뢰를 해치는 패턴(과장 경고, 유료 기능 잠금 배지, 번들 설치 등)을 사례로 정리해 피할 기준을 만든다.

### 1.2 방법
- 대상: 12개 제품. 해외 상용 7개(Microsoft PC Manager, CCleaner, CleanMyMac, Advanced SystemCare, Wise Care 365, Glary Utilities, Ashampoo WinOptimizer), 게이밍 1개(Razer Cortex), 오픈소스 1개(BleachBit), OS 내장 1개(Windows 11 설정 > 저장소), 국내 2개(알약, V3 Lite).
- 분석 항목(10개): 첫 화면 구성, 주 동작(CTA) 배치와 개수, 스캔 → 결과 → 적용 흐름, 결과 표현 방식, 정보 밀도, 내비게이션 구조, 아이콘·색·타이포 특징, 문구 톤, 다크 패턴 여부, 잘한 점/피할 점.
- 근거 표기: 각 사실 뒤에 근거 수준을 붙인다.
  - **[확인]** 페이지를 직접 열어 본문에서 확인한 내용
  - **[검색]** 페이지를 열지 못해 검색 결과 요약으로만 확인한 내용
  - **[추정]** 출처가 없는 조사자의 추론. 설계 결정의 단독 근거로 쓰지 않는다.

### 1.3 기준일
- 모든 출처는 **2026-12-10**에 확인했다. 제품 UI는 버전마다 바뀌므로 설계 확정 전에 실물을 설치해 다시 확인한다.

### 1.4 한계
- **스크린샷을 직접 보지 못했다.** 텍스트 기사·도움말·소스 코드로 UI를 재구성했기 때문에 정확한 색상값, 서체, 픽셀 크기는 대부분 확인하지 못했다. 시각 특징 항목은 [추정] 비율이 높다.
- 많은 사이트가 자동 접근을 막았다(403 또는 DNS 실패: ccleaner.com 지원 센터, iobit.com, macstories.net, ghacks.net, softpedia.com, razer.com 등). 이 경우 검색 요약이나 다른 기사로 대신했다.
- WebFetch는 요약 모델을 거쳐 본문을 돌려주므로, [확인] 인용도 원문과 표현이 조금 다를 수 있다.
- **국내 제품(알약, V3 Lite)은 근거가 약하다.** 공식 매뉴얼이 PDF라 본문을 추출하지 못했고, 블로그 글이 내려간 경우가 많았다. 2장의 해당 절에 확인된 것과 확인되지 않은 것을 나눠 적었다.
- 경쟁 제품 스크린샷은 저작권 문제로 저장소에 넣지 않는다. 출처 URL과 텍스트 설명만 남긴다.

---

## 2. 제품별 분석

### 2.1 Microsoft PC Manager

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 홈에 메모리 사용률·저장 공간·실행 중 프로세스 수·시작 앱 정보를 요약하고, 그 옆에 Boost 버튼을 둔다 [확인]. 홈에서 상태 점검(Health check)·프로세스·심층 정리·시작 앱으로 가는 바로가기를 제공한다 [검색]. 창 크기를 바꿀 수 없어 모바일 앱 같다는 평이 있다 [검색] |
| 주 동작(CTA) | **Boost** 1개가 주 버튼. 상태 점검(Health check)이 두 번째 진입점이다 [확인]. Boost는 미리 정한 동작(임시 파일 삭제·메모리 정리)을 **검토 단계 없이 바로 실행**한다 [확인]. 메모리가 급증하거나 임시 파일이 1GB를 넘으면 자동으로 실행되는 Smart Boost가 있다 [검색] |
| 스캔 → 결과 → 적용 | 상태 점검: 'Health check' 실행 → 정리·비활성화할 항목 선택 → **'Proceed'**. 적용 전에 항목을 체크 해제할 수 있다 [확인]. 결과는 큰 파일, 사용 흔적, 시작 앱 등으로 묶인다 [검색] |
| 결과 표현 | 점수·등급 없이 **메모리 %, GB 같은 실제 수치**로 보여 준다 [확인]. 실행 후 수치가 바로 줄어드는 것이 보인다 [검색] |
| 정보 밀도 | 낮음~중간. 홈은 카드 몇 개, 하위 화면은 목록과 토글 [추정] |
| 내비게이션 | 왼쪽 사이드바 5개: **Home, Protection, Storage, Apps, Toolbox**. 아래쪽에 설정·피드백 [검색]. Storage 아래에 심층 정리·큰 파일 관리·앱 관리·저장소 센스, Apps 아래에 프로세스 관리('End' 버튼)·시작 앱(토글)이 있다 [확인] |
| 아이콘·색·타이포 | Windows 11 Fluent 스타일(둥근 카드, 라이트/다크 테마)로 보인다 [추정]. 주 버튼은 파란색 [검색] |
| 문구 톤 | 차분하고 단정하다. "Safeguard your PC in a quiet and reliable way", "Give your PC a spring cleaning and manage large files.", "Reduce Ads and app pop-up interruptions." [확인] |
| 다크 패턴 | 유료 업셀은 없다(무료 앱). 다만 '복구' 기능이 Edge 기본 브라우저 설정처럼 Microsoft에 유리한 설정으로 되돌린다는 비판이 있다 [검색]. Boost 버튼이 '즉시 빨라짐'을 약속하는 것처럼 보이지만 실제 효과는 작다는 평이 여럿 있다 [검색] |
| 잘한 점 | 주 버튼 1개, 상태 점검의 검토 단계, 결과를 실제 수치로 표시, 담백한 문구 |
| 피할 점 | 검토 없이 바로 실행하는 Boost, 기능 일부가 Windows 설정으로 넘기는 링크에 불과함("they only open the native settings app" [확인]) |

출처(확인일 2026-12-10)
- https://pcmanager.microsoft.com [확인]
- https://www.nextofwindows.com/microsoft-pc-manager-review [확인]
- https://learn.microsoft.com/en-us/answers/questions/5604201/how-to-use-pc-manager [확인]
- https://www.windowscentral.com/software-apps/windows-11/what-is-pc-manager-and-how-to-get-started-using-it-on-windows-11 [검색]
- https://windowsforum.com/windows-news.4/microsoft-pc-manager-review-boost-button-and-health-check-on-windows.405380/ [검색]
- https://windowsreport.com/microsoft-pc-manager-review/ [검색]

### 2.2 Windows 11 설정 > 시스템 > 저장소 (저장소 센스·정리 권장 사항)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 위쪽에 드라이브 사용량을 **범주별(설치된 앱, 임시 파일, 시스템 및 예약됨 등)**로 나누어 보여 주고 '더 많은 범주 표시'로 펼친다. 아래에 '저장소 관리' 묶음(저장소 센스, 정리 권장 사항, 고급 저장소 설정)이 있다 [확인] |
| 주 동작(CTA) | 화면 전체를 대표하는 주 버튼이 **없다**. 정리 권장 사항의 섹션마다 **'정리(Clean up)'** 버튼이 따로 있고, 버튼에 정리될 용량이 표시된다 [확인]. 저장소 센스에는 '지금 저장소 센스 실행' 버튼이 있다 [확인] |
| 스캔 → 결과 → 적용 | 정리 권장 사항은 4개 섹션(**임시 파일, 크거나 사용하지 않는 파일, 클라우드에 동기화된 파일, 사용하지 않는 앱**)으로 나뉜다. 섹션을 펼쳐 항목을 체크하고 섹션별로 정리한다 [확인]. 임시 파일은 체크박스 목록('이전 Windows 설치' 등)과 '파일 제거' 버튼으로 구성된다 [확인] |
| 결과 표현 | 범주별 가로 막대와 용량 숫자. 점수·등급·일러스트 없음 [확인/추정] |
| 정보 밀도 | 중간. 설정 앱의 표준 목록형 행 구성 [추정] |
| 내비게이션 | 설정 앱의 계층 구조(시스템 > 저장소 > 하위 페이지). 고급 저장소 설정 아래에 다른 드라이브 사용량, 새 콘텐츠 저장 위치, 저장소 공간, 디스크 및 볼륨, 드라이브 최적화가 있다 [확인] |
| 아이콘·색·타이포 | Windows 11 설정 앱 표준(Fluent, Segoe UI Variable, Mica 배경) [추정] |
| 문구 톤 | 행정적이고 중립적. 자동화 규칙을 구체적인 조건으로 적는다: "휴지통에 다음 기간 이상 있었던 파일 삭제", "다운로드 폴더에서 다음 기간 이상 열지 않은 파일 삭제", 실행 주기(디스크 공간이 부족할 때/매일/매주/매월) [확인] |
| 다크 패턴 | 없음. 클라우드 섹션이 OneDrive 사용을 자연스럽게 유도하는 정도 [추정] |
| 잘한 점 | 정리 버튼에 용량 표시, 섹션별 검토와 체크, 자동화 규칙을 일수·조건으로 명시 |
| 피할 점 | 요약·주 버튼이 없어 하위 페이지를 오가야 함. 한 번에 전체 상태를 보기 어렵다 |

출처(확인일 2026-12-10)
- https://support.microsoft.com/help/4027321/ (Windows의 저장소 설정) [확인]
- https://support.microsoft.com/help/12425 (정리 권장 사항) [확인]
- https://support.microsoft.com/en-us/help/5000679 (저장소 센스로 드라이브 공간 관리) [확인]
- https://learn.microsoft.com/windows/configuration/storage/storage-sense [검색]

### 2.3 CCleaner (Windows 6.x → 7, 7은 2025-10 출시)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 첫 화면이 **Health Check**이고 가운데에 'Scan' 버튼 하나가 있다 [확인] |
| 주 동작(CTA) | 처음에는 'Scan' 1개, 결과 화면에서는 적용 버튼 **'Make it better'** 1개 [검색] |
| 스캔 → 결과 → 적용 | Health Check: 스캔 → 4개 영역(**Privacy, Space, Speed, Security**) 결과 → 'Make it better'. Speed·Security는 Pro 전용 [검색]. 정리 대상은 **묶음 단위로만** 고를 수 있다(휴지통, 임시 앱 파일 등) [확인]. "무엇을 지울지 고를 수 없다", "자세한 정보가 부족하다"는 평이 있다 [검색]. 고급 사용자용 Custom Clean은 Windows/Applications 두 탭의 체크박스 목록 → 'Analyze' → 'Run Cleaner' → 확인 대화상자 'Continue' 순서다 [확인] |
| 결과 표현 | 개수와 용량. 예: "7,371 trackers, 792MB of junk and a single app to update" [확인]. 추적기 수처럼 큰 숫자가 앞에 나온다 |
| 정보 밀도 | Health Check는 낮음, Custom Clean은 매우 높음(수십 개 체크박스) [확인/추정] |
| 내비게이션 | 왼쪽 사이드바: Health Check, Custom Clean, (6.x까지) Registry, Tools, Performance Optimizer, Driver Updater, Software Updater, Options [확인]. 7에서 레지스트리가 Custom Clean에 합쳐졌고, 설정까지 가는 클릭 수가 늘었다는 불만이 있다 [확인] |
| 아이콘·색·타이포 | 이전 버전은 짙은 회색 사이드바 + 밝은 회색 본문 [확인]. 7은 새 디자인과 **라이트/다크/자동** 테마 [확인] |
| 문구 톤 | 친근한 마케팅 톤('Make it better'). 레지스트리 정리에는 "운영체제를 손상할 위험이 얻는 이익보다 훨씬 크다"는 리뷰 경고가 붙었다 [확인] |
| 다크 패턴 | **조사 대상 중 가장 많다.** 잠긴 Pro 영역에 '문제 발견'을 뜻하는 **빨간 점**을 표시 [확인], 'Update' 클릭 시 업그레이드 팝업 [검색], 5.44 이후 광고 팝업 [검색], 설치 프로그램의 미리 체크된 제휴 프로그램 제안 [검색], 일부 설치본이 Microsoft Defender에 PUA로 탐지 [검색]. 7 업그레이드 때 사용자의 쿠키 보호 목록이 사라졌다는 사례 [확인] |
| 잘한 점 | 초보자용 Health Check와 전문가용 Custom Clean의 2단 구조, 분석(Analyze)과 실행(Run)을 분리 |
| 피할 점 | 잠긴 기능에 경고색 배지, 묶음 단위로만 고르는 정리, 미리 체크된 번들, 업그레이드 때 사용자 설정 유실 |

출처(확인일 2026-12-10)
- https://www.pcworld.com/article/2909300/how-to-use-ccleaner-to-free-up-pc-storage-and-boost-performance.html [확인]
- https://www.pcworld.com/article/2065602/ccleaner-professional-review-2.html [확인]
- https://www.pcwelt.de/article/2936011/ccleaner-7-neues-design-dark-mode-reinigungstools-windows.html [확인]
- https://community.ccleaner.com/t/feedback-on-version-7-and-why-i-uninstalled/156663 [확인]
- https://support.ccleaner.com/articles/en_US/Master_Article/what-does-health-check-do [검색]
- https://www.ghacks.net/2018/06/28/ccleaner-5-54-comes-with-advertising-popups/ [검색]

### 2.4 CleanMyMac (MacPaw, 2024-10 개편판)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 앱을 열면 **Smart Care** 화면과 큰 'Scan' 버튼이 보인다 [확인]. MacPaw는 개편을 "지난 6년 동안 가장 큰 변화"라고 했고, 3D 애니메이션 일러스트를 쓴다 [확인] |
| 주 동작(CTA) | 처음에는 'Scan' 1개, 결과 화면에서는 **'Run'** 1개 [확인] |
| 스캔 → 결과 → 적용 | 스캔 → 결과가 **타일**로 나온다. 타일마다 숫자가 있다("안전하게 제거할 수 있는 데이터 총량", "발견된 위협 수", "유지 관리 작업 수", "업데이트 가능한 앱", "중복 파일 수") → 타일 왼쪽 위 체크 표시로 그 타일을 건너뛸 수 있고, 해제한 타일은 흐리게 표시된다('Enable'로 다시 켬) → 타일의 **'Review'**로 상세 목록 → 'Run'으로 한 번에 실행 [확인] |
| 결과 표현 | 타일별 숫자 + 일러스트. 별도의 'Mac Health' 리포트(디스크, 위협, 부하, 하드웨어)와 메뉴 막대 앱의 health score [확인]. Space Lens는 디스크 사용을 **거품(bubble) 크기**로 보여 준다 [확인/검색] |
| 정보 밀도 | 낮음. 요약 우선, 상세는 Review로 숨김 [확인] |
| 내비게이션 | 왼쪽 사이드바 6개 모듈: **Smart Care, Cleanup, Protection, Performance, Applications, My Clutter**. 왼쪽 아래에 Assistant [확인]. 메뉴 막대 앱이 CPU·메모리·배터리를 보여 준다 [확인] |
| 아이콘·색·타이포 | 3D 일러스트와 어두운 그라데이션 배경, 큰 원형 버튼 [추정, 제조사 블로그의 3D 언급만 확인] |
| 문구 톤 | 다정하고 안심시키는 톤. "사용자가 선택하지 않으면 사용자 파일이나 앱 데이터를 삭제하지 않습니다"라는 안내가 Smart Care 설명에 있다 [확인]. "care for their Macs effortlessly" [확인] |
| 다크 패턴 | 구독형($39.95/년)과 7일 체험 [확인]. 체험판에서 스캔은 되지만 실행 단계에서 구매로 넘어가는지는 확인하지 못했다 [추정]. 하나의 health score와 '위협 수'가 불안을 키울 수 있다 [추정] |
| 잘한 점 | 요약 → 상세의 구조가 가장 잘 정리됨(스캔 1회 → 숫자 타일 → 타일별 끄기·검토 → 한 번에 실행). 사용자 파일을 지우지 않는다는 안심 문구 |
| 피할 점 | 하나의 점수로 상태를 단순화, 장식(3D)이 정보를 대신함, 스캔 후 실행 단계에서 결제 벽 [추정] |

출처(확인일 2026-12-10)
- https://macpaw.com/support/cleanmymac/knowledgebase/smart-care [확인]
- https://9to5mac.com/2024/10/16/macpaw-releases-major-update-to-cleanmymac-with-fresh-design-and-new-features [확인]
- https://www.macrumors.com/2024/10/16/macpaw-releases-redesigned-cleanmymac/ [확인]
- https://cleanmymac.com/blog/cleanmymac-review [확인, 제조사 블로그]
- https://www.macstories.net/reviews/macpaw-updates-cleanmymac-with-a-fresh-design-and-new-tools/ [검색]

### 2.5 IObit Advanced SystemCare (v17/v18)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 가운데에 **큰 원형 'Scan' 버튼**, 그 아래에 **AI Mode / Manual Mode** 선택 [검색]. v14 리뷰는 Care 패널과 큰 Scan 버튼, AI Mode 기본값을 설명한다 [확인] |
| 주 동작(CTA) | 'Scan' 1개 → 결과 화면에서 'Fix' 1개 [검색] |
| 스캔 → 결과 → 적용 | AI Mode는 PC 상태에 맞춰 검사 항목을 고르고, Manual Mode는 16개 모듈을 직접 고른다 [검색]. 'Fix'는 **선택된 문제를 모두 고치는데 기본값이 전체 선택**이다. 수정 전에 구성 요소를 눌러 내용을 볼 수 있다 [검색]. "어떤 정크를 지울지 사실상 고를 수 없다"는 평 [확인]. 반면 "무엇이 문제이고 해결책이 무엇을 하는지 명확히 알려 준다"는 평도 있다 [확인] |
| 결과 표현 | 큰 개수 숫자. 예: "1.3GB in junk files and 1,713 registry entries to fix" [확인]. 보안·성능·안정성 영역별 평가 [검색] |
| 정보 밀도 | 홈은 낮음, Toolbox는 높음(약 30개 도구) [확인] |
| 내비게이션 | 홈 위쪽 탭: Care, Speed Up, Protect, Toolbox, Action Center [검색]. Toolbox는 보안·복구 / 시스템 최적화 / 시스템 정리 세 묶음 [검색]. Toolbox의 도구들이 **각기 다른 UI로 별도 창에서 열려** 덧붙인 느낌이라는 평 [확인] |
| 아이콘·색·타이포 | 스킨, 창 투명도, 사용자 배경, 사내용 'Readable' 스킨 [확인]. 바탕화면에 RAM·CPU 위젯 [확인]. 어두운 배경과 파랑·청록 강조 [추정] |
| 문구 톤 | 'AI', 'Turbo Boost' 같은 마케팅 용어 중심 [검색/추정] |
| 다크 패턴 | 설치 중 제3자 소프트웨어(Opera 등) 설치 팝업 [확인], PRO 업그레이드 제안과 다른 IObit 제품 설치 버튼이 계속 보임 [확인], 무료 기능마다 PRO 전용 'Deep' 버전 [검색], Action Center 절반이 자사 제품 설치 권유 [검색] |
| 잘한 점 | 진입점이 하나로 분명함, 자동/수동 모드를 첫 단계에서 고르게 함 |
| 피할 점 | 기본 전체 선택, 항목 단위 선택 불가, 기능 영역에 광고 섞기, 도구마다 다른 UI, 레지스트리 항목 수로 문제를 부풀림 |

출처(확인일 2026-12-10)
- https://www.techradar.com/reviews/iobit-advanced-systemcare-free [확인]
- https://www.techadvisor.com/article/722596/iobit-advanced-systemcare-14-pro-review.html [확인]
- https://sourceforge.net/app/advanced-systemcare/ [확인]
- https://betanews.com/2023/10/17/iobit-advanced-systemcare-17/ [검색]

### 2.6 Wise Care 365 (WiseCleaner, v8)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 가운데에 **초록색 'Checkup' 버튼** [확인]. "깔끔하고 어수선하지 않은 인터페이스" [확인] |
| 주 동작(CTA) | 'Checkup' 1개 → 결과 화면에서 'Fix' [확인] |
| 스캔 → 결과 → 적용 | 검사 → 개인정보 위험, 보안 항목, 불필요한 파일, 잘못된 레지스트리 항목 등 결과 → 항목 제목을 눌러 검토, **'Ignore'**로 제외 → 'Fix' [확인]. 'Fix now' 전에 **복원 지점 또는 레지스트리 백업**을 제안한다 [검색]. 설정에서 검사 범주 6개(Privacy Traces, Useless Files, Registry Entries, System Tuneup, Computer Traces, Security Projects)를 고를 수 있고, 예약 실행은 매일/매주/매월/유휴 시/로그인 시 5가지 [확인] |
| 결과 표현 | 검사 후 **'Health Index' 점수**를 매긴다 [검색]. 점수 척도는 확인하지 못했다. 경쟁사 블로그는 "모든 PC를 아파 보이게 만드는 점수와 수백 개의 '문제'"라고 비판한다 [확인, 경쟁사 출처라 편향 가능] |
| 정보 밀도 | 중간. 메뉴 5개에 모든 기능을 담는다 [확인] |
| 내비게이션 | 위쪽 탭 5개: PC Checkup, System Cleaner, System Tuneup, Privacy Protector, Utilities [검색] |
| 아이콘·색·타이포 | 새 'Wise XUI'로 다크 모드 지원, 화면 배율 100~200% [확인]. 초록색 주 버튼 [확인] |
| 문구 톤 | 마케팅 문구: "all-in-one Windows PC cleaner & system optimizer", "over 200 million downloads", "60-day money-back guarantee" [확인] |
| 다크 패턴 | 앱 안에 다른 소프트웨어 광고가 들어가고 "밀어붙이는 느낌"이라는 평 [확인]. 단일 점수 + 부풀린 문제 수 [검색/확인] |
| 잘한 점 | 'Ignore' 제외 기능, 적용 전 백업 제안, 검사 범주 선택, 화면 배율·다크 모드 |
| 피할 점 | 첫 화면의 단일 건강 점수, 앱 안 타사 제품 광고 |

출처(확인일 2026-12-10)
- https://wisecleaner.com/wise-care-365-user-guide.html [확인]
- https://www.wisecleaner.com/wise-care-365.html [확인]
- https://www.techradar.com/reviews/wise-care-365 [확인]
- https://eclean.gg/blog/pc-health-scores-are-a-sales-tactic/ [확인, 경쟁사 블로그]

### 2.7 Glary Utilities (v6)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 3개 영역: **Overview, 1-Click Maintenance, Advanced Tools** [검색]. Overview는 버전, DB 날짜, 마지막 업데이트, 라이선스 종류를 보여 준다 [검색] |
| 주 동작(CTA) | 1-Click Maintenance의 **큰 초록색 'Scan for Issues'** 1개 → 'Repair Problems' [검색/확인] |
| 스캔 → 결과 → 적용 | **검사 전에** 왼쪽 체크박스 열에서 할 일을 고르고 → 'Scan for Issues' → 결과 목록을 훑어보고 → 'Repair Problems' [검색/확인]. 레지스트리 정리는 문제를 묶음으로 나누고 **항목마다 왜 표시되었는지 설명**한다 [검색] |
| 결과 표현 | 범주별 목록. 점수나 게이지는 출처에 없다. TechRadar는 "무언가 대단한 일을 하는 것처럼 보이려는 쓸모없는 위젯"을 피했다고 칭찬한다 [확인] |
| 정보 밀도 | Advanced Tools는 높음(20~30개 도구) [검색/확인] |
| 내비게이션 | 위쪽 탭 3개 + Advanced Tools 아래 범주별 도구 목록 [검색] |
| 아이콘·색·타이포 | 기본 스킨(색·배경 선택), "항상 전문적으로 보인다"는 평과 함께 "다소 낡은 인터페이스"가 단점으로 꼽힌다 [확인] |
| 문구 톤 | "the number-one free and all-in-one utility", "A Swiss army knife for the PC owner" [확인] |
| 다크 패턴 | IObit·Wise보다 가벼움. 설치 프로그램의 번들 제안(해제 필요) [검색, 출처 신뢰도 낮음], 라벨 없는 Pro 전용 기능(Auto Care 등) [검색]. 무료판에 "잔소리(nagware)가 없다"는 평 [검색] |
| 잘한 점 | 검사 범위를 검사 전에 고르게 함, 항목마다 이유 설명, 점수 연출 없음 |
| 피할 점 | 낡아 보이는 시각 디자인, 라벨 없는 Pro 잠금, 설치 번들 |

출처(확인일 2026-12-10)
- https://www.techradar.com/reviews/glary-utilities [확인]
- https://glarysoft.com/glary-utilities/ [확인]
- https://sourceforge.net/app/glary-utilities/ [확인]
- https://www.softpedia.com/reviews/windows/Glary-Utilities-Review-402592.shtml [검색]

### 2.8 Ashampoo WinOptimizer (27, 현재 공식 사이트는 Pro 29)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 27: 시작 화면에 문제 분석이 들어간 '대화형 시작 화면'과 '동적 대시보드', 추가 정리 옵션을 담은 새 'Advanced' 타일 [확인]. CPU 속도계와 하드웨어 정보 [검색]. 이전 v19는 스캔 결과를 큰 타일로 보여 주는 대시보드형이었다 [확인] |
| 주 동작(CTA) | **One Click Optimizer**(드라이브 정리 + 인터넷 정리 + 레지스트리 최적화) 1개 → 짧은 분석 → 'Optimize' [확인/검색] |
| 스캔 → 결과 → 적용 | 결과 타일의 버튼을 누르면 무엇이 발견되었고 어떻게 고칠지 상세 보고서가 열린다 [확인]. 즉 타일을 파고들어 검토할 수 있다. 원클릭 결과(약 1GB)가 전용 검사(1.8GB)보다 적게 나와 **원클릭 결과가 일부만 보여 준다**는 지적 [확인] |
| 결과 표현 | 큰 타일 + 게이지(CPU 속도계) [확인/검색] |
| 정보 밀도 | 홈은 중간, 'All Modules'는 높음(30개 이상 모듈) [확인] |
| 내비게이션 | 메인 개요, Boot Center, Auto-Clean, Live-Tuner, Game-Booster, All Modules [확인] |
| 아이콘·색·타이포 | **다크/라이트 두 스킨** [확인]. Clean 영역이 메인 다크 테마와 맞지 않는 불일치 [확인, v19]. "현대적이고 장난스러운" 스타일 [검색]. 27에서 선택·확인 대화상자와 가독성을 개선 [확인] |
| 문구 톤 | "Fast. Clean. Safe.", "Discover the next generation of system optimization!", "almost like a fresh installation" [확인] |
| 다크 패턴 | 조사한 출처에서는 비교적 약함. 예전 버전의 키 발급용 이메일 등록 [검색], 기능이 크게 제한된 무료판 [확인]. 설치 번들은 확인하지 못함 |
| 잘한 점 | 결과 타일에서 상세로 파고드는 구조, 다크/라이트 전환, 실시간 하드웨어 표시 |
| 피할 점 | 모듈마다 다른 테마, 작업 중 화면 이동이 막힘(실수로 Clean을 누르면 20~30초 기다려야 빠져나옴 [확인]), 결과를 일부만 보여 주는 '원클릭' |

출처(확인일 2026-12-10)
- https://ashampoo.com/en-us/winoptimizer-27/detail [확인]
- https://ashampoo.com/winoptimizer [확인]
- https://www.techradar.com/reviews/ashampoo-winoptimizer [확인]
- https://www.techadvisor.com/article/722587/ashampoo-winoptimizer-19-review.html [확인]

### 2.9 BleachBit (오픈소스, 5.x)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 왼쪽에 정리 대상('cleaner')과 옵션의 **체크박스 트리**, 오른쪽에 설명과 결과를 보여 주는 텍스트 영역, 위쪽에 도구 막대 [확인/추정]. 대시보드·점수·차트가 없다 |
| 주 동작(CTA) | **'Preview'와 'Delete'** 2개. 공식 안내: "옵션을 선택하고 Preview를 누른다. 파일을 검토하고 옵션을 조정한 뒤 Delete를 누른다" [검색] |
| 스캔 → 결과 → 적용 | Preview는 "삭제되거나 변경될 파일마다 크기와 함께" 나열한다 [확인]. 요약 문구(소스 코드 Worker.py): 미리보기 "Disk space to be recovered: %s", "Files to be deleted: %d" / 정리 후 "Disk space recovered", "Files deleted", "Special operations", "Errors" [확인]. 확인 대화상자 'Delete confirmation': "선택한 작업에 따라 파일을 영구 삭제하시겠습니까? 실제 삭제될 파일은 미리보기 이후 바뀌었을 수 있습니다." [확인] |
| 결과 표현 | **텍스트 목록과 합계 수치만** 있다. 크기순 정렬 요청이 버그 트래커에 있을 정도로 훑어보기 어렵다 [검색] |
| 정보 밀도 | 높음(개발자 도구 같은 목록) [확인/추정] |
| 내비게이션 | 단일 창 + 환경설정 대화상자 [추정] |
| 아이콘·색·타이포 | GTK 표준 위젯. 5.1에서 위험 옵션에 경고 아이콘, 사용자 지정·보존 목록 항목을 "아이콘, 텍스트, 색"으로 구분 [확인]. 다크 모드 스크린샷 존재 [확인] |
| 문구 톤 | 문자 그대로, 기술적이고 정직함. 'permanently delete'라고 분명히 쓴다. 5.1에서 'Whitelist'를 'keep list'로, 'Free space'를 'wipe empty space'로 바꿔 뜻을 명확히 했다 [확인] |
| 다크 패턴 | 없음(GPLv3, 광고·업셀 없음) [추정, 반대 근거 없음] |
| 잘한 점 | 모든 항목을 삭제 전에 검토, 확인 문구가 결과를 구체적으로 말함. 5.1의 **Expert mode**: 위험 옵션은 환경설정에서 Expert mode를 켜야 실행되고, 모달 대화상자 대신 **정보 표시줄(info bar)**로 알린다("This option is protected. To bypass protection, enable expert mode.") [확인/검색] |
| 피할 점 | 개발자 도구 같은 밀도, 크기순 정렬·시각 요약 없음 |

출처(확인일 2026-12-10)
- https://www.bleachbit.org/screenshots [확인]
- https://www.bleachbit.org/news/bleachbit-510-beta [확인]
- https://raw.githubusercontent.com/bleachbit/bleachbit/master/bleachbit/GuiBasic.py [확인]
- https://raw.githubusercontent.com/bleachbit/bleachbit/master/bleachbit/Worker.py [확인]
- https://docs.bleachbit.org/doc/expert-mode.html [검색]

### 2.10 Razer Cortex (v11)

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 첫 창에서 Game Booster와 System Booster로 바로 갈 수 있고, 이 둘은 위쪽에 항상 보인다 [확인]. 게임 라이브러리(Steam, Epic 등에서 가져옴), 게임 할인(Deals), 애드온 영역 [확인] |
| 주 동작(CTA) | **큰 초록색 'Boost Now'** 1개 [검색]. 게임을 실행하면 자동으로 부스트하고 끝나면 원래대로 돌린다 [검색] |
| 스캔 → 결과 → 적용 | SYSTEM BOOSTER > SYSTEM CLEAN에서 'SCAN' → 'View Scan Results'에서 정리할 파일 선택 → 정리 [검색]. 매주 월요일 0시 예약 정리 토글 [검색]. "스캔 결과에 세부 정보가 부족하다"는 것이 TechRadar의 주 불만 [확인] |
| 결과 표현 | 큰 숫자 하나(예: 정크 "4.8 GBs" 정리), Boost로 확보한 메모리를 시각적으로 표시 [확인] |
| 정보 밀도 | 중간. 게임 라이브러리·할인 콘텐츠가 유틸리티 화면과 섞인다 [확인/추정] |
| 내비게이션 | 위쪽 탭(Game Booster, System Booster, Booster Prime, Game Deals 등). System Booster 아래 Clean, Speed Up, Defrag, My Rig 하위 탭 [확인/검색] |
| 아이콘·색·타이포 | 어두운 배경 + Razer 초록 강조, 대문자 라벨 [검색/추정] |
| 문구 톤 | 게이머·마케팅 용어('Boost', FPS 향상) [추정] |
| 다크 패턴 | Razer ID 또는 이메일 계정 필요, 설치 후 마케팅 메일 수신 해제 필요 [확인], 광고 지원 라이선스로 분류 [확인]. 반대로 "광고나 업그레이드 압박이 없다"는 리뷰도 있다 [확인]. 게임 중 홍보 팝업 불만 [검색], Razer Synapse 설치 때 함께 제안 [검색] |
| 잘한 점 | 주 동작이 분명함, 게임 시작 시 자동 적용과 자동 복원 |
| 피할 점 | 결과 세부 정보 부족, 계정·마케팅 메일 요구, 유틸리티 안의 할인·홍보 콘텐츠, 다른 앱 설치에 끼워 넣기 |

출처(확인일 2026-12-10)
- https://www.techradar.com/reviews/razer-cortex [확인]
- https://www.earlygame.com/reviews/gaming/razer-cortex-review [확인]
- https://www.majorgeeks.com/files/details/razer_cortex.html [확인]
- https://mysupport.razer.com/app/answers/detail/a_id/14919 [검색]

### 2.11 알약 (이스트시큐리티) — 근거 약함

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 확인하지 못함 |
| 주 동작(CTA) | 확인하지 못함 |
| 스캔 → 결과 → 적용 | 무료판에 불필요한 파일 정리, 시작 프로그램 관리, 시스템 상태 점검 같은 PC 최적화 기능이 있다 [검색]. 적용 전 검토 여부는 확인하지 못함 |
| 결과 표현 | 확인하지 못함 |
| 정보 밀도 | 확인하지 못함 |
| 내비게이션 | 환경설정 > '업데이트 설정', '기타'에서 업데이트 완료·실패 알림, 보안 알림, 인터넷 연결 알림을 끌 수 있다 [확인] |
| 아이콘·색·타이포 | 확인하지 못함 |
| 문구 톤 | 부팅 때 ALNotify 프로세스가 "무료 PC 백신 알약" 설치 안내를 띄운다. 블로그는 이것이 '바이러스 발견' 경고가 아니라 설치 권유라고 강조한다. 즉 **보안 경고처럼 보일 수 있는** 문구·형식이다 [확인] |
| 다크 패턴 | 앱 안 광고, 광고 제거는 유료 구독(알툴즈 AD-ZERO, 월 1,000원 안팎), 기본 설치에서 알집·알PDF가 함께 설치되어 '사용자 지정 설치'로 해제해야 함, 별도 업데이트 프로그램의 반복 광고 팝업 [확인] |
| 잘한 점 | 알림 종류별로 끌 수 있음 |
| 피할 점 | 유료 광고 제거, 기본 체크된 번들, 보안 경고와 헷갈리는 설치 권유 팝업 |

확인하지 못한 것: PC최적화 메뉴의 정확한 이름, 메인 화면 배치, 버튼 라벨, 결과 표현. 공식 매뉴얼 PDF(58쪽)에 있으나 본문을 추출하지 못했다. 실물 설치 확인이 필요하다.

출처(확인일 2026-12-10)
- https://funissu.com/alyac-ads-remove/ [확인, 블로그]
- https://yellowit.co.kr (ALNotify 관련 글) [확인, 블로그]
- https://cdn1.estsecurity.com/manual/alyacfree3/alyacfree3.0-manual.pdf [접속했으나 본문 추출 실패]

### 2.12 V3 Lite (안랩) — 근거 약함, 주로 오래된 자료

| 항목 | 내용 |
|---|---|
| 첫 화면 구성 | 2013년 개편에서 메인 화면을 PC 검사, PC 최적화 같은 핵심 기능의 **타일**로 바꿨다 [확인, 2013 보도자료]. 현재 버전 배치는 확인하지 못함 |
| 주 동작(CTA) | 메인 화면에서 바로 문제를 처리하는 **'해결하기'** [확인, 2013] |
| 스캔 → 결과 → 적용 | 검사 경로: [PC 보안] → [전체 검사] → [검사 시작] [확인, 2026 삼성전자서비스 안내]. PC최적화 결과 화면과 검토 단계는 확인하지 못함 |
| 결과 표현 | 첫 화면이 상태를 **색으로 표시**: 초록(안전), 노랑(주의), 주황(위험) [확인, 2013] |
| 정보 밀도 | 확인하지 못함 |
| 내비게이션 | 위쪽 메뉴에 'PC 보안'이 있다 [확인]. PC최적화(인터넷 속도 최적화, 불필요한 데이터·프로그램 삭제), PC 관리(설치 프로그램, ActiveX, 툴바, 보안 패치 확인) [검색] |
| 아이콘·색·타이포 | 신호등 3색 상태 표시 [확인, 2013] |
| 문구 톤 | 확인하지 못함 |
| 다크 패턴 | 출처가 엇갈린다. 2008년경 기사는 광고 창이 없다고 했고 [검색], 2016년 안내글은 옵션 > 사용 환경 > 알림 설정의 '광고 팝업 숨기기'를 설명한다 [확인]. 즉 이후 버전에 끌 수 있는 광고 팝업이 생겼다 |
| 잘한 점 | 3단계 색 상태와 '해결하기' 하나로 첫 화면을 단순화 |
| 피할 점 | 광고 팝업(옵션에서 꺼야 함) |

출처(확인일 2026-12-10)
- https://www.newswire.co.kr/newsRead.php?no=698541 [확인, 2013 보도자료]
- https://extrememanual.net/7992 [확인, 2016 안내글]
- https://www.samsungsvc.co.kr/solution/22091 [확인]

---

## 3. 비교표

근거 수준은 2장을 따른다. '?'는 확인하지 못한 칸이다. 국내 2개 제품은 근거가 약해 비교의 참고로만 쓴다.

### 3.1 첫 화면·주 동작·흐름

| 제품 | 첫 화면 구성 | 주 동작(CTA) 개수·라벨 | 적용 전 검토 | 검토 단위 |
|---|---|---|---|---|
| Microsoft PC Manager | 상태 요약 카드 + Boost | 1개 'Boost'(+Health check) | Boost는 없음 / Health check는 있음 | 항목 |
| Windows 저장소 | 범주별 사용량 막대 + 저장소 관리 목록 | 없음(섹션별 'Clean up') | 있음 | 항목(섹션별) |
| CCleaner | Health Check 'Scan' | 1개 'Scan' → 'Make it better' | 약함 | 묶음 |
| CleanMyMac | Smart Care 'Scan' + 일러스트 | 1개 'Scan' → 'Run' | 있음 | 타일 끄기 + Review 목록 |
| Advanced SystemCare | 원형 'Scan' + AI/Manual 선택 | 1개 'Scan' → 'Fix' | 약함(기본 전체 선택) | 구성 요소 |
| Wise Care 365 | 초록 'Checkup' | 1개 'Checkup' → 'Fix' | 있음('Ignore') + 백업 제안 | 항목 |
| Glary Utilities | 3탭, 체크박스 열 + 'Scan for Issues' | 1개 → 'Repair Problems' | 있음(검사 전 범위 선택 포함) | 범주 + 항목(이유 포함) |
| Ashampoo WinOptimizer | 대시보드 타일 + CPU 게이지 | 1개 One Click Optimizer | 있음(타일 상세) | 타일 |
| BleachBit | 체크박스 트리 + 텍스트 영역 | 2개 'Preview' / 'Delete' | 있음(필수에 가까움) | 파일 |
| Razer Cortex | 위쪽 탭 + 게임 라이브러리 | 1개 'Boost Now' | 있음(정리만) | 항목, 세부 정보 부족 |
| 알약 | ? | ? | ? | ? |
| V3 Lite | 기능 타일 + 색 상태(2013) | '해결하기'(2013) | ? | ? |

### 3.2 결과 표현·밀도·내비게이션·시각·문구·다크 패턴

| 제품 | 결과 표현 | 정보 밀도 | 내비게이션 | 시각 특징 | 문구 톤 | 다크 패턴 |
|---|---|---|---|---|---|---|
| Microsoft PC Manager | 실제 수치(%, GB) | 낮음 | 왼쪽 사이드바 5개 | Fluent, 파란 주 버튼 | 차분·단정 | 약함(자사 설정 유도) |
| Windows 저장소 | 범주 막대 + 용량, 버튼에 용량 | 중간 | 설정 앱 계층 | Fluent 표준 | 행정적·중립 | 없음 |
| CCleaner | 개수·용량(추적기 수 강조) | 낮음/매우 높음(2단) | 왼쪽 사이드바 7~8개 | 7부터 라이트/다크/자동 | 친근한 마케팅 | **강함**(잠금 기능에 빨간 점, 광고 팝업, 번들) |
| CleanMyMac | 숫자 타일 + 3D 일러스트 + health score | 낮음 | 왼쪽 사이드바 6개 + Assistant + 메뉴 막대 | 3D·그라데이션 | 다정·안심 | 중간(구독, 점수) |
| Advanced SystemCare | 큰 문제 개수(레지스트리 1,713건 등) | 홈 낮음 / Toolbox 높음 | 위쪽 탭 5개 | 스킨, 위젯 | 'AI'·'Turbo' 마케팅 | **강함**(설치 번들, 업셀, 자사 제품 권유) |
| Wise Care 365 | Health Index 점수 + 문제 목록 | 중간 | 위쪽 탭 5개 | 다크 모드, 배율 100~200% | 마케팅 | 강함(앱 안 광고, 점수) |
| Glary Utilities | 범주별 목록, 점수 없음 | 높음 | 위쪽 탭 3개 + 도구 목록 | 스킨, 낡은 인상 | 담백 | 약함~중간(번들, 라벨 없는 잠금) |
| Ashampoo WinOptimizer | 큰 타일 + 게이지 | 중간~높음 | 개요 + 모듈 목록(30개+) | 다크/라이트, 모듈 간 불일치 | 슬로건형 | 약함 |
| BleachBit | 텍스트 목록 + 합계 | 높음 | 단일 창 | GTK 표준, 경고 아이콘 | 기술적·정직 | 없음 |
| Razer Cortex | 큰 숫자 하나 | 중간(홍보 콘텐츠 섞임) | 위쪽 탭 + 하위 탭 | 다크 + 초록, 대문자 | 게이머 마케팅 | 중간(계정·마케팅 메일, 홍보) |
| 알약 | ? | ? | ? | ? | 보안 경고처럼 보이는 설치 권유 | 강함(유료 광고 제거, 번들) |
| V3 Lite | 신호등 3색(2013) | ? | 위쪽 메뉴(PC 보안 등) | 타일, 3색 | ? | 중간(끌 수 있는 광고 팝업) |

### 3.3 관찰
- **주 버튼 1개 + 결과 화면의 적용 버튼 1개**는 거의 모든 제품이 쓰는 업계 표준이다(10개 중 9개). Windows 저장소와 BleachBit만 다르다.
- 차이는 **검토 단위**와 **결과의 과장 정도**에서 난다. 신뢰를 받는 제품(Windows 저장소, BleachBit, Glary, CleanMyMac)은 항목 단위 검토와 실제 용량 수치를 쓰고, 비판받는 제품(ASC, Wise, CCleaner Health Check)은 기본 전체 선택, 묶음 단위 선택, 점수나 문제 개수를 쓴다.
- **단일 건강 점수**를 쓰는 제품(Wise, CleanMyMac 메뉴 막대, ASC 영역 평가)은 리뷰·경쟁사로부터 '불안을 파는 장치'라는 비판을 받는다.
- 시각 언어가 세련되었다는 평을 받는 제품(CleanMyMac, CCleaner 7)도 결국 **숫자 타일 + 상세 목록** 구조다. 장식보다 숫자의 배치가 인상을 좌우한다. 실제 제품의 화면은 '도구 이름 + 수치 + 버튼'으로 짧고 구체적이다.

---

## 4. 우리 제품에 가져올 패턴과 피할 패턴

### 4.1 가져올 패턴

| # | 패턴 | 설명 | 근거 제품 |
|---|---|---|---|
| G1 | **스캔 1개 → 결과 요약 타일 → 타일별 끄기·상세 검토 → 적용 1개** | 첫 화면 주 버튼은 하나만 둔다. 결과는 범주별 타일로 요약하고, 타일마다 포함/제외 토글과 '자세히 보기'를 둔다. 적용 버튼은 결과 화면 맨 끝에 하나 | CleanMyMac(Smart Care), Ashampoo WinOptimizer(결과 타일 상세), Microsoft PC Manager(Health check) |
| G2 | **적용 버튼에 실제 효과 수치를 넣는다** | '정리'가 아니라 '1.2GB 정리'처럼 버튼에 선택 항목 합계를 표시하고, 선택이 바뀌면 즉시 갱신한다 | Windows 저장소(정리 권장 사항의 'Clean up' 용량 표시), BleachBit('Disk space to be recovered') |
| G3 | **점수 대신 측정값으로 상태를 말한다** | 건강 점수·등급 대신 'C 드라이브 남은 공간 18GB', '시작 프로그램 14개'처럼 측정값을 쓴다 | Microsoft PC Manager(%, GB), Windows 저장소(범주 막대), Glary Utilities(점수 없는 목록) |
| G4 | **항목마다 '왜 대상인지'를 한 줄로 적는다** | 결과 항목 옆에 사유(예: '30일 넘게 열지 않음', 'Windows 업데이트 정리 후 남은 파일')를 표시 | Glary Utilities(레지스트리 항목별 사유), Windows 저장소 정리 권장 사항('크거나 사용하지 않는 파일') |
| G5 | **확인 문구는 결과를 구체적으로 말한다** | '영구 삭제됩니다', '미리보기 이후 파일이 바뀌었을 수 있습니다'처럼 무엇이 일어나는지 쓴다. '안전합니다' 같은 막연한 안심 문구 대신 '선택하지 않은 사용자 파일은 지우지 않습니다'처럼 조건을 적는다 | BleachBit(Delete confirmation), CleanMyMac(사용자 파일 비삭제 안내) |
| G6 | **위험 옵션은 숨기지 말고 잠그고, 모달 대신 정보 표시줄로 알린다** | 고위험 항목은 목록에 보이되 '고급 모드'를 켜야 선택된다. 알림은 대화상자가 아니라 화면 안 정보 표시줄(WPF InfoBar)로 띄운다 | BleachBit 5.1(Expert mode, info bar) |
| G7 | **자동화 규칙을 일수·조건으로 명시한다** | 예약 정리는 '휴지통에 30일 넘게 있던 파일', '디스크 공간이 부족할 때'처럼 사람이 읽는 규칙 문장과 드롭다운으로 설정 | Windows 저장소 센스, Wise Care 365(예약 5가지 조건) |
| G8 | **초보 흐름과 전문가 화면의 2단 구조** | 홈의 원클릭 흐름과 별도로, 범주별 체크박스 전체 목록 화면을 메뉴에 둔다 | CCleaner(Health Check / Custom Clean), Advanced SystemCare(AI / Manual Mode), Glary(1-Click / Advanced Tools) |
| G9 | **적용 전 백업(복원 지점) 제안** | 시스템 설정을 바꾸는 작업은 적용 직전에 복원 지점 생성을 기본 선택으로 제안 | Wise Care 365(복원 지점·레지스트리 백업) |
| G10 | **OS 표준 시각 언어(Fluent)를 그대로 쓴다** | 일러스트·그라데이션 대신 Windows 11 설정 앱과 같은 카드·목록 행·토글. 라이트/다크/시스템 테마를 처음부터 지원 | Microsoft PC Manager, Windows 저장소, CCleaner 7(라이트/다크/자동) |

### 4.2 피할 패턴

| # | 패턴 | 왜 피하는가 | 근거 제품 |
|---|---|---|---|
| A1 | **단일 건강 점수·등급을 첫 화면 중심에 두기** | 모든 PC를 '아픈 상태'로 보이게 만들고, 점수가 떨어질 때마다 업셀 근거로 쓰인다는 비판을 받는다 | Wise Care 365(Health Index), CleanMyMac(health score), Advanced SystemCare(영역별 평가) |
| A2 | **레지스트리 항목 수 같은 큰 개수로 문제를 부풀리기** | '1,713건', '7,371 trackers'처럼 체감 효과와 무관한 숫자가 불안을 키운다. 우리는 용량·시간처럼 의미 있는 단위만 쓴다 | Advanced SystemCare, CCleaner Health Check |
| A3 | **잠긴 유료 기능에 경고색·'문제 발견' 배지** | 결제하지 않으면 문제가 남는 것처럼 보이게 한다. 유료 기능은 중립색 'Pro' 라벨로만 표시한다 | CCleaner(잠긴 Speed·Security의 빨간 점) |
| A4 | **기본 전체 선택 + 묶음 단위로만 선택** | 사용자가 무엇이 지워지는지 모른 채 적용한다. 항목 단위 해제를 항상 허용한다 | Advanced SystemCare('Fix' 기본 전체), CCleaner Health Check(묶음 단위) |
| A5 | **검토 없이 바로 실행하는 원클릭 부스트** | 효과에 비해 기대를 키우고, 무엇을 했는지 남지 않는다 | Microsoft PC Manager(Boost), Razer Cortex('Boost Now') |
| A6 | **앱 안 광고·자사 제품 권유·설치 번들** | 유틸리티의 신뢰를 직접 깎는다. 설치 프로그램에 제3자 제안을 넣지 않고, 앱 안 홍보 영역을 두지 않는다 | Advanced SystemCare(Opera 설치 팝업, Action Center), Wise Care 365(앱 안 광고), 알약(기본 체크 번들, 유료 광고 제거), CCleaner(광고 팝업) |
| A7 | **보안 경고처럼 보이는 홍보·알림** | 설치 권유나 업셀이 위협 경고 형식을 빌리면 사용자가 속는다. 알림 형식은 실제 위험 알림에만 쓴다 | 알약(부팅 시 설치 권유 팝업), V3 Lite(광고 팝업) |
| A8 | **기능마다 다른 UI·테마** | 덧붙인 도구 모음처럼 보여 완성도가 떨어진다. 모든 화면이 같은 컴포넌트·테마를 쓴다 | Advanced SystemCare(Toolbox 도구별 별도 창), Ashampoo WinOptimizer(Clean 영역 테마 불일치) |
| A9 | **작업 중 화면 이동을 막기** | 실수로 들어간 화면에서 수십 초 갇힌다. 스캔은 백그라운드로 돌리고 언제든 취소·이동할 수 있게 한다 | Ashampoo WinOptimizer(Clean 진입 후 20~30초 대기) |
| A10 | **결과 세부 정보 부족 / 원클릭이 일부만 보여 주기** | 숫자 하나만 보여 주면 근거를 확인할 수 없다. 원클릭 결과도 전용 화면과 같은 범위와 수치를 보여 준다 | Razer Cortex(결과 세부 정보 부족), Ashampoo(원클릭 1GB vs 전용 1.8GB), CCleaner Health Check |
| A11 | **계정·이메일을 사용 조건으로 요구** | 로컬 유틸리티에 계정이 필요할 이유가 없다 | Razer Cortex(Razer ID, 마케팅 메일), Ashampoo(예전 이메일 등록) |
| A12 | **업그레이드 때 사용자 설정 유실** | 보존 목록(쿠키 등)을 잃으면 다음 정리에서 원치 않는 삭제가 일어난다 | CCleaner 7(쿠키 보호 목록 유실 사례) |

### 4.3 ui-ux.md 재구성(RO-13)에 넘길 메모
- 홈(S-02)은 점수·링 게이지 대신 **측정값 카드 + 주 버튼 1개**로 단순화한다(G1, G3, A1).
- 결과(S-04)는 **범주 타일(용량 + 포함 토글 + 자세히 보기)**, 미리보기(S-05)는 **항목별 사유 + 크기순 정렬 목록**으로 구성한다(G1, G4, A4, A10).
- 적용 버튼 라벨에 선택 합계를 넣는다(G2). 확인 대화상자 문구는 BleachBit 수준으로 구체적으로 쓴다(G5).
- 고위험 항목은 고급 모드 잠금 + InfoBar(G6). 예약 정리(S-12)는 저장소 센스식 규칙 문장(G7).
- 시각 언어는 일러스트·그라데이션을 빼고 Windows 11 설정 앱 문법(카드, 설정 행, 토글, InfoBar)에 맞춘다(G10, A8).
- 'Pro' 라벨은 중립색, 앱 안 홍보 영역 없음(A3, A6, A7).

---

## 5. 출처 목록

모두 2026-12-10에 확인했다. [확인]은 본문을 열어 본 페이지, [검색]은 검색 결과 요약만 본 페이지다.

| 제품 | URL | 종류 | 근거 수준 |
|---|---|---|---|
| Microsoft PC Manager | https://pcmanager.microsoft.com | 공식 | 확인 |
| Microsoft PC Manager | https://www.nextofwindows.com/microsoft-pc-manager-review | 리뷰 | 확인 |
| Microsoft PC Manager | https://learn.microsoft.com/en-us/answers/questions/5604201/how-to-use-pc-manager | Microsoft Learn Q&A | 확인 |
| Microsoft PC Manager | https://www.windowscentral.com/software-apps/windows-11/what-is-pc-manager-and-how-to-get-started-using-it-on-windows-11 | 리뷰 | 검색 |
| Microsoft PC Manager | https://windowsforum.com/windows-news.4/microsoft-pc-manager-review-boost-button-and-health-check-on-windows.405380/ | 리뷰 | 검색 |
| Microsoft PC Manager | https://windowsreport.com/microsoft-pc-manager-review/ | 리뷰 | 검색 |
| Windows 저장소 | https://support.microsoft.com/help/4027321/ | 공식 도움말 | 확인 |
| Windows 저장소 | https://support.microsoft.com/help/12425 | 공식 도움말 | 확인 |
| Windows 저장소 | https://support.microsoft.com/en-us/help/5000679 | 공식 도움말 | 확인 |
| Windows 저장소 | https://learn.microsoft.com/windows/configuration/storage/storage-sense | Microsoft Learn | 검색 |
| CCleaner | https://www.pcworld.com/article/2909300/how-to-use-ccleaner-to-free-up-pc-storage-and-boost-performance.html | 리뷰·사용법 | 확인 |
| CCleaner | https://www.pcworld.com/article/2065602/ccleaner-professional-review-2.html | 리뷰 | 확인 |
| CCleaner | https://www.pcwelt.de/article/2936011/ccleaner-7-neues-design-dark-mode-reinigungstools-windows.html | 리뷰 | 확인 |
| CCleaner | https://community.ccleaner.com/t/feedback-on-version-7-and-why-i-uninstalled/156663 | 공식 커뮤니티 | 확인 |
| CCleaner | https://support.ccleaner.com/articles/en_US/Master_Article/what-does-health-check-do | 공식 도움말 | 검색 |
| CCleaner | https://www.ghacks.net/2018/06/28/ccleaner-5-54-comes-with-advertising-popups/ | 기사 | 검색 |
| CleanMyMac | https://macpaw.com/support/cleanmymac/knowledgebase/smart-care | 공식 도움말 | 확인 |
| CleanMyMac | https://9to5mac.com/2024/10/16/macpaw-releases-major-update-to-cleanmymac-with-fresh-design-and-new-features | 기사 | 확인 |
| CleanMyMac | https://www.macrumors.com/2024/10/16/macpaw-releases-redesigned-cleanmymac/ | 기사 | 확인 |
| CleanMyMac | https://cleanmymac.com/blog/cleanmymac-review | 제조사 블로그 | 확인 |
| CleanMyMac | https://www.macstories.net/reviews/macpaw-updates-cleanmymac-with-a-fresh-design-and-new-tools/ | 리뷰 | 검색 |
| Advanced SystemCare | https://www.techradar.com/reviews/iobit-advanced-systemcare-free | 리뷰 | 확인 |
| Advanced SystemCare | https://www.techadvisor.com/article/722596/iobit-advanced-systemcare-14-pro-review.html | 리뷰 | 확인 |
| Advanced SystemCare | https://sourceforge.net/app/advanced-systemcare/ | 배포 페이지 | 확인 |
| Advanced SystemCare | https://betanews.com/2023/10/17/iobit-advanced-systemcare-17/ | 기사 | 검색 |
| Wise Care 365 | https://wisecleaner.com/wise-care-365-user-guide.html | 공식 사용 설명서 | 확인 |
| Wise Care 365 | https://www.wisecleaner.com/wise-care-365.html | 공식 | 확인 |
| Wise Care 365 | https://www.techradar.com/reviews/wise-care-365 | 리뷰 | 확인 |
| Wise Care 365 | https://eclean.gg/blog/pc-health-scores-are-a-sales-tactic/ | 경쟁사 블로그(편향 가능) | 확인 |
| Glary Utilities | https://www.techradar.com/reviews/glary-utilities | 리뷰 | 확인 |
| Glary Utilities | https://glarysoft.com/glary-utilities/ | 공식 | 확인 |
| Glary Utilities | https://sourceforge.net/app/glary-utilities/ | 배포 페이지 | 확인 |
| Glary Utilities | https://www.softpedia.com/reviews/windows/Glary-Utilities-Review-402592.shtml | 리뷰 | 검색 |
| Ashampoo WinOptimizer | https://ashampoo.com/en-us/winoptimizer-27/detail | 공식 | 확인 |
| Ashampoo WinOptimizer | https://ashampoo.com/winoptimizer | 공식 | 확인 |
| Ashampoo WinOptimizer | https://www.techradar.com/reviews/ashampoo-winoptimizer | 리뷰 | 확인 |
| Ashampoo WinOptimizer | https://www.techadvisor.com/article/722587/ashampoo-winoptimizer-19-review.html | 리뷰 | 확인 |
| BleachBit | https://www.bleachbit.org/screenshots | 공식 | 확인 |
| BleachBit | https://www.bleachbit.org/news/bleachbit-510-beta | 공식 릴리스 노트 | 확인 |
| BleachBit | https://raw.githubusercontent.com/bleachbit/bleachbit/master/bleachbit/GuiBasic.py | 소스 코드 | 확인 |
| BleachBit | https://raw.githubusercontent.com/bleachbit/bleachbit/master/bleachbit/Worker.py | 소스 코드 | 확인 |
| BleachBit | https://docs.bleachbit.org/doc/expert-mode.html | 공식 문서 | 검색 |
| Razer Cortex | https://www.techradar.com/reviews/razer-cortex | 리뷰 | 확인 |
| Razer Cortex | https://www.earlygame.com/reviews/gaming/razer-cortex-review | 리뷰 | 확인 |
| Razer Cortex | https://www.majorgeeks.com/files/details/razer_cortex.html | 배포 페이지 | 확인 |
| Razer Cortex | https://mysupport.razer.com/app/answers/detail/a_id/14919 | 공식 지원 | 검색 |
| 알약 | https://funissu.com/alyac-ads-remove/ | 블로그 | 확인 |
| 알약 | https://yellowit.co.kr (ALNotify 관련 글) | 블로그 | 확인 |
| 알약 | https://cdn1.estsecurity.com/manual/alyacfree3/alyacfree3.0-manual.pdf | 공식 매뉴얼 | 접속, 본문 추출 실패 |
| V3 Lite | https://www.newswire.co.kr/newsRead.php?no=698541 | 2013 보도자료 | 확인 |
| V3 Lite | https://extrememanual.net/7992 | 2016 안내글 | 확인 |
| V3 Lite | https://www.samsungsvc.co.kr/solution/22091 | 제조사 서비스 안내 | 확인 |
