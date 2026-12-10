> **기준일: 2026-12-10 (웹 조사 수행일)**

# 시스템 리소스 모니터링 제품 UI/UX 벤치마크

- 작업: RO-15 (상위: RO-13 시중 서비스 UI/UX 벤치마크 기반 UI/UX 설계 재구성)
- 작성 방식: 웹 조사(WebSearch·WebFetch). Microsoft·Apple 공식 문서, 제품 공식 페이지·릴리스 노트, 오픈소스 저장소, 리뷰·사용법 기사, 대시보드 도구(Grafana·Datadog) 공식 문서
- 관련 문서: 정리·최적화 제품의 UI/UX는 [ux-benchmark-optimizers.md](./ux-benchmark-optimizers.md)(RO-14)에, 기능·가격 비교는 [competitors.md](./competitors.md)에 있다. 이 문서는 **수치·추이·목록을 화면에 어떻게 보여 주는가**만 다룬다. 결과는 [../design/ui-ux.md](../design/ui-ux.md) 재구성(RO-13)의 근거로 쓴다.

---

## 1. 조사 개요

### 1.1 목적
- 시스템 모니터가 CPU·메모리·디스크 같은 수치를 **숫자·막대·선 그래프·색** 중 무엇으로, 어떤 밀도와 위계로 보여 주는지 확인한다.
- 우리 설계(ui-ux.md)의 홈 대시보드(S-02), 시작 프로그램(S-08), 성능 설정(S-14), 효과 리포트(S-06)가 '실제 도구'처럼 보이도록 구체적인 표현 방식을 수집한다.
- 이상 상태를 어떻게 강조하는지(색·아이콘·과장 여부)를 비교해 UX-2(과장 경고 금지)와 맞는 강조 기준을 만든다.

### 1.2 방법
- 대상: 12개 제품. Windows 내장 2개(작업 관리자, 리소스 모니터), Windows 전문가 도구 3개(Process Explorer, System Informer, HWiNFO), 게이밍 2개(MSI Afterburner + RivaTuner, NZXT CAM), macOS 3개(iStat Menus, Stats, 활동 모니터), 참고용 웹 대시보드 2개(Grafana, Datadog).
- 분석 항목(8개): ① 실시간 수치 표현, ② 시간 축 추이, ③ 정보 밀도와 위계(요약 → 상세), ④ 목록·표 설계, ⑤ 이상 상태 강조, ⑥ 트레이·메뉴바 상주 UI, ⑦ 다크/라이트, ⑧ 전문가·초보자 모드 구분. 제품마다 잘한 점과 피할 점을 덧붙였다.
- 근거 표기(RO-14와 같다):
  - **[확인]** 페이지를 직접 열어 본문에서 확인한 내용
  - **[검색]** 페이지를 열지 못해 검색 결과 요약으로만 확인한 내용
  - **[추정]** 출처가 없는 조사자의 추론. 설계 결정의 단독 근거로 쓰지 않는다.

### 1.3 기준일
- 모든 출처는 **2026-12-10**에 확인했다. 제품 UI는 버전마다 바뀌므로 설계 확정 전에 실물을 설치해 다시 확인한다.

### 1.4 한계
- **스크린샷을 직접 보지 못했다.** 색상값·서체·간격은 대부분 확인하지 못했고, 시각 특징은 [추정] 비율이 높다.
- 자동 접근이 막힌 사이트가 많았다(DNS 실패 또는 403: howtogeek.com, techcommunity.microsoft.com, digitalcitizen.life, documentation.help, softpedia.com, hwinfo.com, msi.com, bjango.com, mjtsai.com, neowin.net). 이 경우 검색 요약이나 다른 기사로 대신했고 [검색]으로 표시했다.
- **HWiNFO와 MSI Afterburner는 공식 페이지를 열지 못해** 대부분 [검색] 또는 제3자 기사 근거다.
- 작업 관리자의 히트맵·요약 보기 설명은 Windows 8 시절 Microsoft 공식 블로그(2013)에 근거한다. Windows 11에서도 같은 동작이 유지되는지는 [추정]이다.
- NZXT CAM 릴리스 노트와 Datadog 블로그 일부는 페이지가 길어 가져오기 도구가 요약한 내용을 받았다. 원문 표현과 다를 수 있다.
- 경쟁 제품 스크린샷은 저작권 문제로 저장소에 넣지 않는다.

---

## 2. 제품별 분석

### 2.1 Windows 11 작업 관리자 (22H2 이후 재디자인)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 성능 탭 왼쪽 목록에 자원별(CPU·메모리·디스크·GPU·네트워크) **작은 실시간 그래프 + 현재 수치**를 두고, 오른쪽에 선택한 자원의 큰 그래프와 하단 상세 수치 영역을 둔다 [확인]. 프로세스 탭은 열마다 숫자(%·MB·MB/s)를 표시한다 [확인] |
| 시간 축 | 성능 그래프는 최근 **60초**를 보여 준다 [검색]. 그래프 범위는 **현재 사용량에 맞춰 동적으로 바뀐다**(네트워크 예: 100 kbps → 500 Mbps → 다시 100 kbps) [확인]. CPU 그래프는 '전체 / NUMA 노드 / 논리 프로세서'로 바꿀 수 있고 '커널 시간 표시'를 켜면 선이 두 색으로 나뉜다 [확인]. 앱 기록 탭은 **30일 누적** 사용량을 표로 보여 준다 [확인] |
| 밀도·위계 | 첫 실행은 앱 목록만 있는 **간단히 보기(condensed view)**, '자세히'를 누르면 전체 탭이 열린다 [확인]. 프로세스는 **앱 → 백그라운드 프로세스 → Windows 프로세스**로 묶어 앱을 위에 둔다 [확인]. 성능 탭은 그래프를 더블클릭하면 그래프만 남는 요약 보기가 되고, 왼쪽 목록을 오른쪽 클릭하면 '그래프 요약 보기'로 전체를 압축한다 [확인] |
| 목록·표 | 열 머리글로 정렬, 오른쪽 클릭으로 열 추가. 시작 앱 탭은 '시작 시 영향'으로 정렬하면 높음·중간이 위로 모인다. 숨은 열: 시작 유형, 시작 시 디스크 I/O, 시작 시 CPU, 현재 실행 중, 사용 안 함으로 설정한 시각, 명령줄 [확인]. 메모리·디스크·네트워크 열은 오른쪽 클릭으로 값↔% 전환 [확인] |
| 이상 상태 강조 | 프로세스 탭 수치 열을 **히트맵**으로 칠한다. 낮으면 옅은 노랑, 높을수록 진한 노랑·주황, **임계 수준에서만 빨간 배경**이 되고 그 열 머리글도 빨갛게 바뀐다 [확인]. 목적은 '정렬하지 않고도 여러 자원의 이상을 한눈에 보기'다 [확인]. 효율 모드 프로세스에는 나뭇잎 아이콘, 일시 중단 프로세스에는 일시 중지 아이콘 [검색] |
| 트레이 | 실행 중에는 알림 영역에 CPU 사용률 아이콘이 뜬다 [추정]. 설정에 '항상 위', '사용 시 최소화', 기본 시작 페이지, **실시간 업데이트 속도(일시 중지 포함)**가 있다 [검색] |
| 다크/라이트 | 22H2부터 **시스템 테마와 강조 색을 따른다**. 상단 메뉴 막대를 없애고 왼쪽 탐색 창(햄버거)으로 바꿨다 [검색] |
| 전문가/초보자 | '간단히/자세히' 2단계. 자세히 안에서도 세부 정보 탭(전문가용)과 프로세스 탭(일반용)을 나눈다 [확인]. 시작 앱 탭에 '마지막 BIOS 시간'을 따로 표시해 펌웨어 시간과 Windows 시작 시간을 구분한다 [검색] |
| 잘한 점 | 왼쪽 작은 그래프 목록 + 오른쪽 상세의 2단 위계, 평소에는 색이 옅고 임계에서만 빨강, '시작 시 영향'을 측정 기준(CPU 시간·디스크 I/O)으로 정의 |
| 피할 점 | 동적 축은 숫자 라벨을 보지 않으면 작은 값도 크게 보인다. 히트맵 색 단계가 설명 없이 바뀐다 |

'시작 시 영향' 기준(Microsoft 공식 블로그) [확인]
- 높음: 시작 중 CPU 시간 1초 초과 또는 디스크 I/O 3MB 초과
- 중간: CPU 300ms~1,000ms 또는 디스크 I/O 300KB~3MB
- 낮음: CPU 300ms 미만이고 디스크 I/O 300KB 미만
- 측정 안 됨: 마지막 재부팅 이후 추가된 항목. 다음 부팅 후 분류한다

출처(확인일 2026-12-10)
- https://blogs.windows.com/windowsexperience/2013/06/06/windows-8-task-manager-in-depth/ [확인]
- https://learn.microsoft.com/en-us/troubleshoot/windows-server/support-tools/support-tools-task-manager [확인]
- https://learn.microsoft.com/en-us/archive/blogs/tip_of_the_day/tip-of-the-day-startup-itemsagain [확인]
- https://www.ninjaone.com/blog/how-to-graph-summary-view-in-task-manager/ [확인]
- https://www.windowscentral.com/whats-new-task-manager-windows-11-version-22h2 [검색]
- https://www.ghacks.net/2022/01/21/windows-11-has-a-new-task-manager-with-a-fluent-design-heres-how-you-can-try-it-in-the-insider-program/ [검색]
- https://www.windowscentral.com/software-apps/windows-11/how-to-change-the-task-manager-default-startup-page-on-windows-11 [검색]
- https://www.howtogeek.com/265623/what-is-last-bios-time-in-the-windows-task-manager/ [검색]

### 2.2 Windows 리소스 모니터 (resmon)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 탭 머리글 줄에 자원별 핵심 수치를 글자로 적는다(예: 'CPU 사용률 n%', '최대 주파수 n%') [검색]. 오른쪽 세로 그래프 열에 자원별 그래프를 쌓는다 [검색] |
| 시간 축 | 오른쪽 그래프는 **60초** 구간 [검색]. 한 그래프에 **두 선(초록 = 현재 사용량, 파랑 = 보조 지표)**을 겹친다. CPU는 사용률(초록)과 최대 주파수(파랑), 디스크는 I/O(초록)와 최고 활성 시간 %(파랑), 메모리는 하드 폴트/초(초록)와 사용 중 물리 메모리 %(파랑) [검색]. CPU는 코어별, 네트워크는 어댑터별로 그래프가 따로 있다 [확인] |
| 밀도·위계 | 매우 높음. 탭 5개(개요·CPU·메모리·디스크·네트워크), 각 탭은 접을 수 있는 표 구역 여러 개(예: CPU 탭 = 프로세스·서비스·연결된 핸들·연결된 모듈)로 이루어진다 [확인]. 개요 탭이 나머지 탭의 요약이다 [검색]. 작업 관리자 성능 탭의 '리소스 모니터 열기' 링크로 들어간다 [확인] |
| 목록·표 | 모든 구역이 정렬 가능한 표. 프로세스 행의 체크박스로 다른 구역과 그래프를 그 프로세스로 거른다 [추정] |
| 이상 상태 강조 | 색 강조가 거의 없다. 그래프 선 색만 있다 [추정] |
| 트레이 | 없음 [추정] |
| 다크/라이트 | 구형 Win32 화면. 다크 모드 미지원 [추정] |
| 전문가/초보자 | 전문가 전용. 초보자 배려 없음 |
| 잘한 점 | 개요 → 자원별 탭의 드릴다운, '이 프로세스만 보기' 같은 교차 필터, 디스크 탭의 저장소 구역(드라이브별 여유 공간) |
| 피할 점 | 한 그래프에 단위가 다른 두 선을 겹쳐 읽기 어렵다(초록은 MB/s, 파랑은 %) |

출처(확인일 2026-12-10)
- https://en.wikipedia.org/wiki/Resource_Monitor [확인]
- https://technet.microsoft.com/en-us/library/cc749226(v=ws.10) [검색]
- https://www.digitalcitizen.life/how-use-resource-monitor-windows-7/ [검색]
- https://www.thewindowsclub.com/use-resource-monitor-windows-10 [검색]

### 2.3 Sysinternals Process Explorer

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 상단 도구 모음에 CPU 사용 기록 그래프가 있고, 위에 마우스를 올리면 그 시점 사용률과 **그때 CPU를 가장 많이 쓴 프로그램**이 나온다 [검색]. '시스템 정보' 창에서 CPU·커밋 메모리·I/O 기록 그래프를 본다 [검색] |
| 시간 축 | 기록 길이는 고정이 아니다(사용자 보고 5분~35분) [검색] |
| 밀도·위계 | 창을 위아래 두 칸으로 나눈다. 위는 프로세스 목록(소유 계정 포함), 아래는 선택한 프로세스의 핸들 또는 DLL [확인]. 아래 칸은 '보기 > 아래 창 표시'로 켠다 [확인] |
| 목록·표 | 프로세스 열 머리글 클릭이 **가나다순 → 역순 → 부모·자식 트리** 3단계로 순환 [확인]. '보기 > 열 선택'으로 열을 고른다 [확인]. svchost.exe 위에 마우스를 올리면 그 안의 서비스 목록 툴팁 [확인] |
| 이상 상태 강조 | 행 배경색으로 프로세스 종류·상태를 구분한다. 보라 = 패킹 의심, 빨강 = 종료 중, 초록 = 방금 시작, 하늘색 = 내 계정, 분홍 = 서비스, 회색 = 일시 중단 [확인]. 색 뜻은 '옵션 > 색 구성'에서 본다 [검색]. 색이 많아 익숙해질 때까지 범례를 자주 봐야 한다는 평 [검색] |
| 트레이 | 기본 아이콘이 **최근 CPU 사용 기록 그래프**다(왼쪽으로 흐르는 산 모양). 툴팁에 현재 CPU %와 가장 많이 쓰는 프로세스 [검색] |
| 다크/라이트 | 이번 조사에서 확인하지 못함 |
| 전문가/초보자 | 전문가 전용 |
| 잘한 점 | 그래프 툴팁이 '그 시점의 원인 프로세스'까지 알려 준다. 열 선택으로 밀도를 사용자가 정한다 |
| 피할 점 | 색 7종 이상을 뜻 설명 없이 행 배경에 쓴다. 초보자에게 빨강(종료 중)이 '위험'으로 읽힌다 |

출처(확인일 2026-12-10)
- https://learn.microsoft.com/en-us/sysinternals/downloads/process-explorer [확인]
- https://www.threatdown.com/blog/process-explorer-part-two/ [확인]
- https://www.computerworld.com/article/1346034/installing-and-tweaking-process-explorer-part-2.html [검색]
- https://documentation.help/procexp/System_Information.htm [검색]
- https://www.addictivetips.com/windows-tips/process-explorer [검색]

### 2.4 System Informer (구 Process Hacker)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 프로세스별 열 수치 + 시스템 정보 창(Ctrl+I)의 CPU·메모리·I/O·디스크·네트워크·GPU 실시간 그래프 [확인] |
| 시간 축 | 그래프 위에 마우스를 올리면 **그 시점 데이터 툴팁**, 더블클릭하면 **그 시점의 원인 프로세스**(이미 종료된 프로세스 포함)를 보여 준다 [확인] |
| 밀도·위계 | 매우 높음. '열을 더 추가해 더 많은 활동을 보라'는 설계 [확인]. 디스크·네트워크 상세 통계는 기본으로 꺼져 있고 사용자가 켠다 [확인] |
| 목록·표 | 트리 목록, 열 추가·정렬. 서비스 목록은 드라이버를 포함하고 '드라이버 서비스 숨기기'로 줄인다 [확인] |
| 이상 상태 강조 | 기본으로 **프로세스 강조(highlighting)**가 켜져 있다 [확인]. 위험 동작(핸들 닫기)에는 '최후 수단으로만, 데이터 손실 가능' 경고 [확인] |
| 트레이 | CPU·I/O·메모리·GPU·네트워크·디스크 기록을 **작은 그래프 아이콘 여러 개**로 동시에 띄울 수 있다. 아이콘 위에 마우스를 올리면 가장 활발한 프로세스를 보여 주는 팝업 [검색] |
| 다크/라이트 | **라이트·다크 테마 지원**, '모던 아이콘' 옵션 [확인] |
| 전문가/초보자 | 전문가 전용. 설치 없이 실행되는 포터블 형태도 있다 [확인] |
| 잘한 점 | 그래프 → 원인 프로세스로 바로 가는 연결, 상세 통계 기본 꺼짐(성능 부담을 사용자가 선택), 위험 동작의 구체적 경고 문구 |
| 피할 점 | 정보량이 많아 첫 화면에서 무엇을 봐야 할지 알려 주지 않는다 |

출처(확인일 2026-12-10)
- https://system-informer.com [확인]
- https://github.com/winsiderss/systeminformer [확인]
- https://github.com/processhacker/processhacker/releases [검색]
- https://www.neowin.net/software/system-informer-307578/ [검색]

### 2.5 HWiNFO

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 센서 창이 **긴 표 하나**다. 열: 현재 / 최소 / 최대 / 평균 [검색]. 행은 CPU 모델, 코어별 클럭, 메인보드 센서 칩, GPU, 드라이브 같은 **굵은 그룹 머리글**로 묶는다 [검색] |
| 시간 축 | 센서 행을 골라 그래프 창을 띄운다(색 지정, 초기화 가능) [검색]. OSD 그래프 오른쪽 축에 전체 최소·최대를 표시한다 [검색] |
| 밀도·위계 | 매우 높음. 시작 시 '센서만' 모드를 고르면 요약 창 없이 센서 표만 띄운다 [검색]. 그룹을 접고 열 너비를 조절한다 [검색] |
| 목록·표 | 표시할 열 선택, 센서 이름 바꾸기, 하단 버튼(최소·최대 초기화 시계 아이콘, 기록 시작·중지, 설정) [검색] |
| 이상 상태 강조 | 센서마다 **사용자가 경보 임계값을 정하고**, 넘으면 소리·기록·프로그램 실행·풍선 알림 중 하나를 고른다 [검색]. 정상 = 흰색, 높음 = 노랑, 임계 초과 = 빨강으로 표시한다는 설명이 있다 [검색, 2차 자료] |
| 트레이 | 센서 행 오른쪽 클릭 > '트레이에 추가'. 센서 하나가 숫자 아이콘 하나가 된다. 아이콘마다 배경·글자색·글꼴 지정 [검색]. 경보 시 아이콘 색이 바뀌어 읽기 어렵다는 포럼 글이 있다 [검색] |
| 다크/라이트 | 이번 조사에서 확인하지 못함 |
| 전문가/초보자 | 전문가 전용. 요약 창(하드웨어 개요)과 센서 창이 사실상 2단계 [추정] |
| 잘한 점 | **현재·최소·최대·평균**을 나란히 두는 표. 순간값만 보여 주지 않아 '잠깐 튄 값'과 '계속 높은 값'을 구분할 수 있다. 경보 임계값을 사용자가 정한다 |
| 피할 점 | 수백 행 표가 첫 화면. 센서 이름이 하드웨어 용어 그대로다 |

출처(확인일 2026-12-10)
- https://www.techspot.com/downloads/5245-hwinfo64.html [검색]
- https://www.softpedia.com/reviews/windows/HWiNFO64-Review-462713.shtml [검색]
- https://www.hwinfo.com/forum/threads/hard-to-read-alert-threshold-colored-systray-icon.2556 [검색]
- https://www.hwinfo.com/forum/threads/only-sensors-on-the-system-tray.4348/ [검색]
- https://hackingpc.pages.dev/pc-optimization/hwinfo64-sensor-monitoring-guide [검색]

### 2.6 MSI Afterburner + RivaTuner Statistics Server (게임 오버레이)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 설정 > 모니터링 탭에서 지표(프레임률, 프레임 타임, GPU 사용률·온도, CPU 사용률·온도, VRAM, RAM)를 골라 **게임 화면 위 오버레이(OSD)**에 띄운다. 지표마다 '글자 / 그래프 / 둘 다'를 고른다 [확인] |
| 시간 축 | 본 창의 하드웨어 모니터(Ctrl+M)에 지표별 그래프가 세로로 쌓인다 [검색]. 오버레이 그래프는 프레임 타임처럼 순간 변화가 중요한 지표에 쓴다 [확인] |
| 밀도·위계 | 오버레이는 '깔끔하고 읽기 쉽게(Keep it clean and readable)'가 권장 사항. 글꼴 크기·불투명도·위치 조절, 반투명 검은 배경 옵션 [확인]. 지표를 너무 많이 높은 빈도로 갱신하면 부담이 커진다 [확인] |
| 목록·표 | 지표 목록에서 체크로 켜고 끈다. CapFrameX 같은 도구는 같은 그룹 이름을 한 줄에 묶고 끌어서 순서를 바꾼다 [확인] |
| 이상 상태 강조 | 기본은 없음. CapFrameX 등에서 **임계값 색**(예: GPU 온도가 한계를 넘으면 빨강)을 지정한다 [확인] |
| 트레이 | 두 프로그램이 모두 백그라운드에 상주해야 오버레이가 동작한다 [검색]. 단축키로 오버레이를 켜고 끈다 [확인] |
| 다크/라이트 | 본 창은 **스킨**으로 바꾼다. 스킨에 따라 설정 버튼 위치까지 달라진다 [확인] |
| 전문가/초보자 | 용도별 프로필(벤치마크 = 지표 많음, 게임 = 프레임률·온도만, 방송 = 최소) [확인] |
| 잘한 점 | 지표마다 '글자 / 그래프'를 고르게 해 순간값과 추이를 구분. 용도별 최소 구성 프로필 |
| 피할 점 | 스킨 때문에 버튼 위치가 바뀌는 등 일관성이 없다. 계기판·네온 같은 장식 스킨은 정보보다 분위기를 우선한다 |

출처(확인일 2026-12-10)
- https://wccftech.com/how-to-set-up-high-quality-performance-overlays-with-rtss/ [확인]
- https://www.msi.com/blog/msi-afterburner-on-screen-display [검색]
- https://www.microcenter.com/site/mc-news/article/onscreen-msi-afterburner.aspx [검색]

### 2.7 NZXT CAM

| 항목 | 내용 |
|---|---|
| 실시간 수치 | CPU·GPU·메모리·저장소의 실시간 사용률과 온도 그래프 [확인]. 계기판형 원형 게이지를 쓴다 [추정] |
| 시간 축 | 3.5에서 '더 읽기 쉬운 그래프', CPU 코어 그래프를 4개에서 8개까지 표시 [확인*]. 게임 페이지는 게임별 CPU·GPU 온도와 FPS를 함께 기록(최대 30개 게임) [확인*] |
| 밀도·위계 | 3.5 재설계 목표가 '핵심 정보를 강조한 대시보드', 기능별 탭 묶음, 창은 작게 하되 정보량은 유지 [확인*]. 4.x에서 왼쪽 탐색 링크로 바꾸고, 탐색 항목을 설정에서 숨길 수 있게 했다 [확인*] |
| 목록·표 | 'PC 모니터링 > 상위 프로세스' 화면 [확인*] |
| 이상 상태 강조 | 온도 경고 색 규칙은 확인하지 못함 |
| 트레이 | 트레이·제목 표시줄·설정에서 **미니 모드**로 전환한다. 미니 모드는 바탕화면에 고정되는 작은 오버레이 [확인*][확인] |
| 다크/라이트 | 라이트 모드가 있다(라이트 모드 색 가시성 버그 수정 기록). 시작 화면이 다크 모드 설정을 따른다 [확인*] |
| 전문가/초보자 | 구분 없음. 4.61.7에서 접근성을 위해 탐색·모니터링 라벨과 탭 순서를 고쳤다 [확인*]. 창 크기 조절은 4.55.1(2023)에야 추가 [확인*] |
| 잘한 점 | 재설계 때 '정보량 유지 + 창 축소'를 목표로 삼았다. 탐색 항목 숨기기, 미니 모드로 상세 ↔ 요약 전환 |
| 피할 점 | 수랭 LCD·커뮤니티 스킨(항공기 계기판 등)처럼 장식적인 게이지 중심 표현. 창 크기 고정을 오래 유지했다 |

\* 릴리스 노트·블로그는 가져오기 도구의 요약으로 확인했다(1.4절).

출처(확인일 2026-12-10)
- https://nzxt.com/en-intl/pages/cam-release-notes [확인*]
- https://nzxt.com/en-intl/blogs/news/cam-upgrades-to-3-5 [확인*]
- https://nzxt.com/software/cam [확인]
- https://www.tomshardware.com/news/nzxt-cam-3.5-software-update,35613.html [검색]

### 2.8 iStat Menus 7 (macOS)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 메뉴 막대에 CPU·메모리·네트워크 등을 글자·작은 그래프로 띄운다. 7.0에서 **라벨과 값을 위아래로 쌓는 모드**가 추가됐다 [확인]. 메뉴 막대 글자·그래프 스타일을 세밀하게 바꾼다 [검색] |
| 시간 축 | 드롭다운의 기록 그래프 범위: 10분, 1·3·6·12시간, 1·3·7·14·28일 [검색]. 시간 단위 그래프는 6초 평균, 일 단위는 144초 평균 표본 [검색]. **최댓값이 항상 들어오도록 축을 자동 조정** [검색] |
| 밀도·위계 | 메뉴 막대(한두 숫자) → 드롭다운(상세) 2단계. CPU 드롭다운: 코어별 사용률, 기록 그래프, 부하 평균, 가동 시간, 주파수. 메모리 드롭다운: 사용량, 기록, **메모리 압박**, 압축 메모리, 스왑, **메모리를 가장 많이 쓰는 앱 목록** [확인] |
| 목록·표 | 드롭다운 안에 '상위 앱' 짧은 목록(네트워크는 앱별 대역폭, 디스크는 앱별 사용량과 S.M.A.R.T. 상태) [확인] |
| 이상 상태 강조 | 사용자가 정하는 **알림 규칙**(CPU 급증, 디스크 공간 부족, 공인 IP 변경, 연결 문제 등) [확인] |
| 트레이 | 메뉴 막대 상주가 제품 그 자체. **통합(Combined) 모드**로 여러 항목을 메뉴 막대 자리 하나에 모은다(노트북처럼 자리가 좁을 때) [확인]. 배터리 상태(방전·충전·완충)에 따라 메뉴 막대 항목을 바꾼다 [확인] |
| 다크/라이트 | 테마와 메뉴 배경색 선택지 추가 [확인] |
| 전문가/초보자 | 명시적 구분 없음. 메뉴 막대에 띄울 항목 수로 사용자가 밀도를 정한다 [추정] |
| 잘한 점 | 요약(숫자 1개) → 상세(드롭다운)의 짧은 위계, 기록 범위를 고르게 함, 상세 안에 '원인 앱 상위 목록'을 붙임 |
| 피할 점 | 항목을 다 켜면 메뉴 막대가 숫자로 가득 찬다(그래서 통합 모드가 생겼다) |

출처(확인일 2026-12-10)
- https://www.macrumors.com/2024/07/31/istat-menus-7-0-brings-new-features [확인]
- https://bjango.com/help/istatmenus6/historygraphs/ [검색]
- https://apps.apple.com/app/id6499559693 [검색]
- https://thesweetbits.com/tools/istat-menus/ [검색]

### 2.9 Stats (macOS 오픈소스, exelban/stats)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 모듈(CPU, GPU, 메모리, 디스크, 네트워크, 배터리, 팬, 센서, 블루투스, 시계)마다 메뉴 막대 위젯을 고른다 [확인]. 위젯 종류(소스 파일 기준 14종): Mini, LineChart, BarChart, PieChart, NetworkChart, Speed, Battery, Memory, Stack, Tachometer, Label, Text, Dot, Icon [확인] |
| 시간 축 | LineChart 위젯이 메뉴 막대 안의 작은 추이 그래프다 [확인]. 팝업 창에 모듈별 상세 그래프 [추정, 저장소의 popups 스크린샷으로 존재만 확인] |
| 밀도·위계 | 메뉴 막대 위젯 → 클릭 시 모듈 팝업 2단계 [확인] |
| 목록·표 | 팝업 안의 상위 프로세스 목록 [추정] |
| 이상 상태 강조 | README에는 경보 설명 없음 |
| 트레이 | 메뉴 막대 상주. 순서는 macOS가 정하고 사용자는 ⌘-드래그로 바꾼다 [확인]. **센서·블루투스 모듈이 가장 비효율적이라 끄면 CPU 사용을 최대 50% 줄인다**고 README에 밝힌다 [확인]. 데스크톱 위젯은 시스템 부하 때문에 기본으로 꺼 둔다 [확인] |
| 다크/라이트 | macOS 시스템 설정을 따른다 [추정] |
| 전문가/초보자 | 구분 없음. 모듈 단위로 켜고 끈다 |
| 잘한 점 | 같은 데이터를 숫자·선·막대·원·속도계 중 무엇으로 볼지 사용자에게 맡긴다. **모니터링 자체의 비용을 문서에 솔직히 적는다** |
| 피할 점 | 속도계(Tachometer)·원형(PieChart)처럼 작은 공간에서 읽기 어려운 형태도 같은 무게로 제공 |

출처(확인일 2026-12-10)
- https://github.com/exelban/stats [확인]
- https://github.com/exelban/stats/tree/master/Kit/Widgets [확인]
- https://formulae.brew.sh/cask/stats [검색]

### 2.10 macOS 활동 모니터

| 항목 | 내용 |
|---|---|
| 실시간 수치 | 탭(CPU·메모리·에너지·디스크·네트워크)마다 위는 프로세스 표, **아래는 요약 수치와 작은 그래프** [확인]. CPU 탭 하단: 시스템·사용자·유휴 % [확인]. 메모리 탭 하단: **메모리 압박 그래프**, 물리 메모리, 사용된 메모리(앱 메모리·와이어드·압축됨), 캐시된 파일, 스왑 사용량 [확인] |
| 시간 축 | 하단 작은 그래프 + 별도 창('CPU 사용량', 'CPU 기록') [확인]. 기본 갱신 주기 **5초** [확인]. 에너지 탭 하단에 전체 에너지 영향 그래프 [확인] |
| 밀도·위계 | 중간. 표가 주인공이고 요약은 아래에 작게 [확인] |
| 목록·표 | 열 머리글 클릭으로 정렬, 화살표로 순서 뒤집기, 검색창 필터, '보기 > 열'에서 열 표시·숨기기 [확인]. 보기 필터: 모든 프로세스, 계층으로 보기, 내 프로세스, 시스템, 활성, 비활성, 윈도우가 있는 프로세스, 최근 12시간 사용한 앱 등 [확인] |
| 이상 상태 강조 | 메모리 압박 그래프만 색을 쓴다. **초록 = RAM을 효율적으로 쓰는 중, 노랑 = 언젠가 RAM이 더 필요할 수 있음, 빨강 = RAM이 더 필요함** [확인]. 압박은 여유 메모리·스왑 속도·와이어드·캐시 메모리로 계산한다 [확인]. 응답 없는 프로세스는 '(응답 없음)'이 붙고 빨갛게 표시 [확인] |
| 트레이 | **Dock 아이콘을 CPU 실시간 그래프로 바꾸는 옵션**('보기 > Dock 아이콘') [확인]. 메뉴 막대 상주는 없음 |
| 다크/라이트 | 시스템 설정을 따른다 [추정] |
| 전문가/초보자 | 명시적 구분 없음. 보기 필터가 그 역할을 한다 |
| 잘한 점 | '사용률 %' 대신 **'압박' 3단계와 그 뜻을 한 문장으로** 설명. 표는 차분한 무채색, 색은 상태 그래프 하나에만 |
| 피할 점 | 압박 단계의 수치 기준을 공개하지 않는다 |

출처(확인일 2026-12-10)
- https://support.apple.com/guide/activity-monitor/view-memory-usage-actmntr1004/mac [확인]
- https://support.apple.com/kb/PH19650 [확인]
- https://support.apple.com/guide/activity-monitor/welcome/mac [확인]
- https://support.apple.com/guide/activity-monitor/view-cpu-activity-actmntr43452/mac [확인]
- https://support.apple.com/guide/activity-monitor/view-information-about-processes-actmntr1001/mac [확인]
- https://support.apple.com/guide/activity-monitor/quit-a-process-actmntr1002/mac [확인]

### 2.11 Grafana (참고용 웹 대시보드)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | **Stat 패널**: 큰 숫자 하나 + 선택적으로 배경에 옅은 스파크라인. 스파크라인은 패널이 작아지면 자동으로 숨는다 [확인]. 단위를 명시한다 [검색] |
| 시간 축 | Time series 패널. 임계값을 선·점선·영역으로 그래프에 겹칠 수 있다 [확인]. CPU는 코어 합계가 아닌 **전체 대비 %로 정규화**해 축을 맞추라고 권한다 [확인]. 누적(stacking)은 오해를 부를 수 있어 대부분 끄라고 권한다 [확인] |
| 밀도·위계 | '큰 것 → 작은 것, 일반 → 구체'로 배치하고 **드릴다운이 있는 계층형 대시보드**를 만들라고 권한다 [확인]. '어떤 서버가 문제인가'라는 질문에는 문제 있는 서버만 보여 줘 인지 부담을 줄인다 [확인]. 하드웨어 자원에는 **USE(사용률·포화·오류)** 방법이 맞다 [확인] |
| 목록·표 | 표 셀도 임계값으로 색칠한다 [확인] |
| 이상 상태 강조 | 임계값 기본값: **기준 = 초록, 80 = 빨강**, 절대값 모드 [확인]. 색 모드: 없음 / 값만 / 배경 그라데이션 / 배경 단색 [확인]. 증감률 색은 '높을수록 나쁜 지표(CPU)'면 반전(증가 = 빨강)을 쓴다 [확인]. 값이 중요하지 않을 때는 이름과 색만 보이는 모드가 있다 [확인] |
| 트레이 | 해당 없음(웹) |
| 다크/라이트 | 둘 다 지원 [추정] |
| 전문가/초보자 | 해당 없음. 대신 '설계 지침을 문서로 남겨 **일관성**을 지키라'고 권한다 [확인] |
| 잘한 점 | 단일값·게이지·시계열을 쓰는 상황을 문서로 구분. 데이터 변화보다 자주 새로고침하지 말라는 권고 [확인] |
| 피할 점 | 기본 임계값(80 = 빨강)을 그대로 쓰면 모든 패널이 같은 기준으로 빨개진다. 데이터마다 기준을 정해야 한다 [추정] |

출처(확인일 2026-12-10)
- https://grafana.com/docs/grafana/latest/panels-visualizations/visualizations/stat/ [확인]
- https://grafana.com/docs/grafana/latest/panels-visualizations/configure-thresholds/ [확인]
- https://grafana.com/docs/grafana/latest/dashboards/build-dashboards/best-practices/ [확인]
- https://notes.kodekloud.com/docs/Grafana-Prometheus-for-Metrics-Driven-Observability/Visualizing-Metrics-in-Grafana/Single-Value-Panels-Stat-Gauge-Bar-Gauge/page [검색]

### 2.12 Datadog (참고용 웹 대시보드)

| 항목 | 내용 |
|---|---|
| 실시간 수치 | **Query Value** 위젯: 현재 값 하나, 조건부 서식(초록·노랑·빨강 배경). '좁지만 모호하지 않은 창'이라고 설명한다 [확인]. 순간값 대신 '최근 60분 최댓값'처럼 구간 집계를 보여 줄 수 있다 [확인] |
| 시간 축 | Timeseries 위젯은 CPU·메모리·네트워크 추이용 [확인]. 선 그래프는 '다른 그래프가 더 맞는데도 기본으로 쓰이는 경우가 많다'고 경고한다 [확인]. 전체를 이루는 같은 단위 지표(CPU 사용자·시스템·유휴)는 **누적 영역**, 자주 0인 지표나 횟수는 **막대**(선은 보간 때문에 오해를 부름), 출처가 많은 지표는 **히트맵** [확인] |
| 밀도·위계 | 대시보드가 커지면 탭으로 묶는다 [확인]. 요약 수치는 '상태 보드'에, 추이는 그 아래에 [확인*] |
| 목록·표 | **Top List** 위젯: 자원을 가장 많이 쓰는 호스트·서비스를 순위로 [확인] |
| 이상 상태 강조 | 단일값의 조건부 배경색, 경보 기록 그래프, 모니터 요약(현재 경보 상태) [확인] |
| 트레이 | 해당 없음(웹) |
| 다크/라이트 | 둘 다 지원 [추정] |
| 전문가/초보자 | 해당 없음 |
| 잘한 점 | **데이터 성격(연속·희소·구성비·순위)에 따라 그래프 종류를 고르는 기준**을 공개 |
| 피할 점 | 위젯 종류가 많아 대시보드가 쉽게 잡다해진다 [추정] |

\* 블로그 후반부는 가져오기 도구의 요약으로 확인했다.

출처(확인일 2026-12-10)
- https://docs.datadoghq.com/dashboards/widgets/ [확인]
- https://www.datadoghq.com/blog/timeseries-metric-graphs-101/ [확인]
- https://www.datadoghq.com/blog/summary-graphs-metric-graphs-101/ [확인*]

### 2.13 보조 사례: Windows 파일 탐색기 '내 PC'의 드라이브 막대

제품 분석 대상은 아니지만 4장의 디스크 용량 근거로 쓴다.
- 드라이브마다 가로 막대와 'n GB 사용 가능 / 전체 n GB' 글자를 보여 준다 [검색].
- 여유 공간이 부족해지면 막대가 **파랑에서 빨강으로** 바뀐다(대략 여유 10% 안팎) [검색]. 경고 대화 상자 없이 색만 바뀐다 [검색].

출처(확인일 2026-12-10)
- https://support.microsoft.com/help/4344866 [검색]
- https://www.easeus.com/c-drive/c-drive-red-bar.html [검색]

---

## 3. 비교표

### 3.1 수치·추이·위계·목록

| 제품 | ① 실시간 수치 | ② 시간 축 | ③ 밀도·위계 | ④ 목록·표 |
|---|---|---|---|---|
| 작업 관리자 | 왼쪽 목록에 작은 그래프 + 숫자, 오른쪽 큰 그래프 | 60초, 동적 축, 앱 기록 30일 | 간단히/자세히, 앱→백그라운드→Windows 묶음 | 정렬, 열 추가, 값↔% 전환, 시작 영향 정렬 |
| 리소스 모니터 | 머리글 줄 글자 + 오른쪽 그래프 열 | 60초, 한 그래프에 두 선 | 매우 높음, 개요 → 자원 탭, 접는 구역 | 모든 구역이 표, 프로세스 교차 필터 |
| Process Explorer | 도구 모음 기록 그래프, 툴팁에 원인 프로세스 | 5~35분(가변) | 위아래 2칸(프로세스/핸들·DLL) | 트리↔정렬 순환, 열 선택, 서비스 툴팁 |
| System Informer | 열 수치 + 시스템 정보 그래프 | 툴팁·더블클릭으로 그 시점 원인 | 매우 높음, 상세 통계 기본 꺼짐 | 트리, 열 추가, 드라이버 숨기기 |
| HWiNFO | 센서 표(현재·최소·최대·평균) | 센서별 그래프 창 | 매우 높음, 굵은 그룹 머리글 | 열 선택, 이름 변경, 최소·최대 초기화 |
| Afterburner+RTSS | 게임 위 오버레이, 글자/그래프 선택 | 하드웨어 모니터 창, 프레임 타임 그래프 | 용도별 최소 구성 권장 | 체크로 지표 선택, 그룹·순서 |
| NZXT CAM | 사용률·온도 그래프, 게이지 [추정] | 게임별 기록 | 핵심 정보 대시보드, 탐색 숨기기 | 상위 프로세스 |
| iStat Menus | 메뉴 막대 숫자·작은 그래프, 쌓은 라벨 | 10분~28일 선택, 자동 축 | 메뉴 막대 → 드롭다운 2단계 | 드롭다운 안 상위 앱 |
| Stats | 위젯 14종(숫자·선·막대·원·속도계) | 메뉴 막대 선 그래프 | 위젯 → 팝업 2단계 | 팝업 상위 프로세스 [추정] |
| 활동 모니터 | 표 + 하단 요약 수치·작은 그래프 | 하단 그래프, 5초 갱신 | 표 중심, 요약은 아래 | 정렬, 열 선택, 보기 필터 |
| Grafana | Stat(큰 숫자 + 옅은 스파크라인) | 시계열, % 정규화, 누적 자제 | 일반→구체, 계층 드릴다운 | 표 셀 임계 색 |
| Datadog | Query Value(구간 집계 가능) | 데이터 성격별 선·영역·막대·히트맵 | 상태 보드 → 추이, 탭 묶음 | Top List |

### 3.2 강조·상주·테마·모드

| 제품 | ⑤ 이상 상태 강조 | ⑥ 트레이·메뉴바 | ⑦ 다크/라이트 | ⑧ 전문가/초보자 |
|---|---|---|---|---|
| 작업 관리자 | 히트맵(옅은 노랑→주황), **임계에서만 빨강** + 열 머리글 빨강 | 실행 중 CPU 아이콘 [추정], 항상 위 | 시스템 테마·강조 색 | 간단히/자세히 |
| 리소스 모니터 | 거의 없음 | 없음 | 미지원 [추정] | 전문가 전용 |
| Process Explorer | 행 배경 7색(종류·상태), 범례 별도 | CPU 기록 그래프 아이콘 + 툴팁 | 미확인 | 전문가 전용 |
| System Informer | 기본 강조 켜짐, 위험 동작 구체 경고 | 자원별 그래프 아이콘 여러 개 + 팝업 | 라이트·다크 | 전문가 전용 |
| HWiNFO | 사용자 임계값 경보, 흰·노랑·빨강 [검색] | 센서별 숫자 아이콘, 색 지정 | 미확인 | 전문가 전용 |
| Afterburner+RTSS | 도구별 임계 색(빨강) | 상주 필수, 단축키 토글 | 스킨 | 용도별 프로필 |
| NZXT CAM | 미확인 | 미니 모드 바탕화면 고정 | 라이트·다크 | 구분 없음 |
| iStat Menus | 사용자 알림 규칙 | 메뉴 막대 상주, 통합 모드 | 테마·배경색 | 구분 없음 |
| Stats | 미확인 | 메뉴 막대 상주, 모듈별 비용 공개 | 시스템 [추정] | 구분 없음 |
| 활동 모니터 | 메모리 압박 초록·노랑·빨강 + 뜻 설명 | Dock 아이콘 그래프(선택) | 시스템 [추정] | 보기 필터 |
| Grafana | 임계값(기준 초록, 80 빨강), 색 모드 4종 | — | 둘 다 [추정] | — |
| Datadog | 조건부 배경(초록·노랑·빨강) | — | 둘 다 [추정] | — |

### 3.3 관찰

1. **정상일 때는 색이 거의 없다.** 작업 관리자는 옅은 노랑, 활동 모니터는 표 전체가 무채색이고 메모리 압박 그래프 하나만 색을 쓴다. 빨강은 '임계'에만 쓴다. 정상 항목마다 초록 체크를 붙이는 제품은 없다.
2. **숫자에는 항상 단위와 비교 기준이 붙는다.** 'n GB 사용 가능 / 전체 n GB', '현재·최소·최대·평균', '최근 60초'처럼 값이 무엇에 대한 것인지 화면에 있다.
3. **위계는 2단계가 기본이다.** 작은 그래프 목록 → 큰 그래프(작업 관리자), 메뉴 막대 → 드롭다운(iStat·Stats), 개요 → 자원 탭(리소스 모니터), 표 → 하단 요약(활동 모니터). 3단계 이상은 전문가 도구뿐이다.
4. **추이 그래프에는 '원인'이 붙는다.** Process Explorer·System Informer는 그래프 시점의 원인 프로세스를, iStat은 드롭다운에 상위 앱 목록을 보여 준다. 숫자만 보여 주고 끝내는 제품은 드물다.
5. **원형 게이지·계기판은 게이밍 제품과 장식 스킨에서만 쓴다.** 운영체제 내장 도구와 전문가 도구, 대시보드 지침은 숫자·막대·선을 쓴다. Grafana도 게이지는 '기준 범위 대비 위치'가 중요할 때로 한정한다.
6. **상주 UI는 비용이 있다.** Stats는 센서 모듈 비용을 문서에 적고, System Informer는 상세 통계를 기본으로 꺼 둔다. Afterburner는 오버레이를 위해 두 프로그램을 상주시킨다. 우리 제품 원칙 P6(상주 0개)과 직접 부딪히는 영역이다.
7. **초보자 모드는 '감추기'로 구현한다.** 작업 관리자의 간단히 보기, HWiNFO의 센서만 모드, Afterburner의 프로필 모두 별도 디자인이 아니라 같은 화면의 일부만 보여 준다.

---

## 4. 데이터 시각화 패턴 정리

### 4.1 데이터 종류별 권장 시각화

우리 제품이 보여 주는 데이터를 기준으로 정리했다. '권장'은 기본 표현, '보조'는 상세 화면이나 고급 정보에서 쓴다.

| 데이터 | 성격 | 권장 표현 | 보조 표현 | 쓰지 않을 표현 | 근거 제품 |
|---|---|---|---|---|---|
| CPU 사용률(현재) | 0~100% 연속값, 자주 흔들림 | 숫자(%) | 최근 60초 작은 선 그래프, 축 0~100% 고정 | 원형 게이지, 속도계 | 작업 관리자(목록 숫자 + 작은 그래프), Grafana(Stat, % 정규화) |
| CPU 사용률(추이) | 시계열 | 선 또는 영역 그래프, 축 고정 0~100% | 툴팁에 그 시점 상위 프로세스 | 동적 축(작은 변화가 크게 보임) | 작업 관리자, Process Explorer, System Informer, Grafana |
| 메모리 사용량 | 용량(GB), 전체가 정해짐 | 'n GB / 전체 n GB' + 가로 막대 | 사용 구성(앱·캐시 등) 누적 막대 | 원형 차트 | 활동 모니터(하단 요약), Datadog(구성비는 누적) |
| 메모리 여유 상태 | 상태 판단 | 3단계 상태 문구 + 한 문장 뜻 설명 | 메모리 상위 앱 목록 | 빨간 % 숫자만 단독 표시 | 활동 모니터(메모리 압박 3색과 뜻), iStat(상위 앱) |
| 디스크 용량(드라이브별) | 용량, 천천히 변함 | 드라이브마다 가로 막대 + 'n GB 남음 / 전체 n GB' | 임계(여유 10% 안팎)에서만 막대 색 변경 | 도넛·원형 게이지 | 파일 탐색기 내 PC, 리소스 모니터 저장소 구역 |
| 디스크 용량 구성(범주별) | 구성비 | 범주별 가로 막대 목록(큰 순) | 한 줄 누적 막대 | 원형 차트(범주 5개 이상) | Windows 설정 > 저장소(RO-14 2.2), Datadog(구성비) |
| 디스크·네트워크 활동(I/O) | 희소·급변 시계열 | 숫자(MB/s)와 최근 60초 그래프 | 동적 축을 쓰면 축 최댓값 라벨 필수 | 단위가 다른 두 선 겹치기 | 작업 관리자(동적 축), 리소스 모니터(피할 점) |
| 부팅 시간(회차별) | 이산값, 횟수 적음 | 최근 n회 **막대**(회차 = 막대 1개) + 기준값(평균) 가로선 | '펌웨어 시간'과 'Windows 시작 시간' 분리 | 선 그래프(회차 사이 보간), 큰 단일 숫자만 | Datadog(희소값은 막대), 작업 관리자(마지막 BIOS 시간 분리) |
| 시작 프로그램 영향 | 범주(높음·중간·낮음·측정 안 됨) | 표의 '영향' 열 글자 + 정렬 | 열 배경 옅은 음영(높을수록 진하게, 빨강 없음), 숨은 열로 CPU 시간·디스크 I/O 실측값 | 빨간 경고 아이콘 | 작업 관리자(시작 영향 기준·숨은 열·히트맵) |
| 프로세스별 자원 사용 | 순위 | 상위 5개 목록(이름 + 값) | 전체 표(정렬·열 선택) | 막대 차트로 전체 나열 | iStat(드롭다운 상위 앱), Datadog(Top List), NZXT CAM(상위 프로세스) |
| 측정 구간 요약(최소·최대·평균) | 통계 | 표 열 4개(현재·최소·최대·평균) | 초기화 버튼 | 순간값만 표시 | HWiNFO |
| 상태(양호·확인 권장·조치 필요) | 범주 | 정상은 표시 최소화, 비정상만 아이콘 + 문구 | 색은 문구의 보조 | 정상 항목마다 초록 체크, 빨간 배경 패널 | 작업 관리자(임계에서만 빨강), 활동 모니터(색 1곳), Grafana(값 무관 시 이름·색만) |
| 정리 전후 효과 | 비교 | 같은 축의 막대 2개(전·후) + 차이 숫자 | 여러 회차는 막대 묶음 | 퍼센트 '개선율'만 크게 | Datadog(변화 비교), HWiNFO(비교 기준 표시) [추정 적용] |
| 긴 작업 진행 | 진행률 | 확정 진행 막대 + 'n / 전체' 글자 | 단계 목록 | 회전하는 원형만 | 작업 관리자 계열 Windows 기본 진행 표시 [추정] |

### 4.2 공통 규칙(4.1에서 뽑은 것)

| # | 규칙 | 근거 |
|---|---|---|
| V1 | 모든 수치에 단위와 비교 기준(전체 용량, 측정 구간, 횟수)을 함께 적는다 | 파일 탐색기, HWiNFO, 작업 관리자 |
| V2 | %로 표현되는 값은 축을 0~100%로 고정한다. 처리량(MB/s)처럼 상한이 없는 값만 동적 축을 쓰고, 이때 축 최댓값 라벨을 보인다 | Grafana(정규화), 작업 관리자(동적 축) |
| V3 | 시간 축에는 구간을 글자로 적는다('최근 60초', '최근 5회 부팅') | 작업 관리자, iStat |
| V4 | 정상 상태에는 색을 쓰지 않는다. 주의는 옅은 강조, 빨강은 '조치 필요'에만 쓴다 | 작업 관리자 히트맵, 활동 모니터, 파일 탐색기 |
| V5 | 색만으로 상태를 전달하지 않는다. 항상 문구가 있고 색은 보조다(WCAG 2.2 1.4.1) | 활동 모니터(색마다 뜻 문장) |
| V6 | 추이·합계 옆에 '원인 상위 n개'를 붙인다 | Process Explorer, System Informer, iStat |
| V7 | 이산값(부팅 회차, 정리 회차)은 막대, 연속값은 선으로 그린다 | Datadog |
| V8 | 원형 게이지·도넛·속도계를 쓰지 않는다 | 3.3절 관찰 5 |
| V9 | 갱신 주기는 데이터 변화 속도에 맞춘다(용량·부팅 시간은 화면 진입 시 1회, CPU는 1초) | Grafana(과도한 새로고침 자제), 활동 모니터(5초) |

---

## 5. 우리 제품에 적용할 시사점

### 5.1 'AI가 만든 것 같은' 인상과 실제 도구의 차이

현재 ui-ux.md 와이어프레임과 조사한 제품을 비교하면 차이는 다음과 같다.

| 현재 설계 | 실제 모니터링 도구 |
|---|---|
| 같은 크기 카드 7개를 격자로 나열, 카드마다 이모지 아이콘 | 왼쪽 목록 + 오른쪽 상세(작업 관리자), 표 + 하단 요약(활동 모니터). 카드 격자는 게이밍 제품에만 있다 |
| 모든 타일에 상태 배지(✓ 양호 포함) | 정상은 무표시, 이상만 강조 |
| 수치 한 줄 + `[자세히]` | 수치 + 단위 + 비교 기준 + 작은 추이 + 원인 상위 목록 |
| 문장형 설명이 수치보다 앞에 옴 | 숫자가 먼저, 설명은 툴팁·하단 |

아래 시사점은 이 차이를 줄이는 방향이다. 기술 전제(WPF .NET 10 + Fluent, MVVM)와 P1~P7, C1~C12, UX-2, WCAG 2.2 AA는 바꾸지 않는다. 그래프는 WPF 기본 도형(Polyline·Rectangle)으로 그릴 수 있는 막대·선으로 한정한다.

### 5.2 시사점 목록

| # | 대상 화면 | 시사점 | 근거 |
|---|---|---|---|
| I-1 | S-02 홈 | **카드 격자를 '왼쪽 상태 목록 + 오른쪽 상세' 2단 구성으로 바꾸는 안을 검토한다.** 왼쪽에 항목 7개(저장 공간·시작 속도·백그라운드·보안·업데이트·디스크 상태·마지막 작업)를 한 줄씩 '이름 · 핵심 숫자 · 상태'로 두고, 선택한 항목의 상세(막대·목록)를 오른쪽에 보인다. 대안은 카드를 유지하되 크기를 정보량에 맞춰 다르게 하는 것 | 작업 관리자 성능 탭, iStat 메뉴 막대 → 드롭다운, 3.3절 관찰 3 |
| I-2 | S-02 홈 | **정상 항목의 '✓ 양호' 배지를 없앤다.** 상태 표시는 '확인 권장'·'조치 필요'일 때만 아이콘 + 문구로 붙이고, 모두 정상이면 히어로 문장 한 곳에만 적는다. 상태 3단계 문구(UX-2)는 그대로 쓴다 | 작업 관리자(임계에서만 빨강), 활동 모니터(색 1곳), V4 |
| I-3 | S-02 홈 저장 공간, S-15 | 드라이브마다 **가로 막대 + 'n GB 남음 / 전체 n GB'**로 표시하고, 여유가 10% 미만일 때만 막대 색을 바꾼다(문구 '확인 권장' 동반). 도넛·게이지는 쓰지 않는다. S-15 범주 목록도 큰 순 가로 막대 | 파일 탐색기 내 PC, Windows 저장소 설정, V1·V8 |
| I-4 | S-02 시작 속도, S-06 부팅 시간 카드 | 부팅 시간을 **최근 회차별 막대 + 평균 기준선**으로 보이고 축 라벨에 '최근 3회 부팅'처럼 구간을 적는다(현재 수집기 `BootTimeCollector`는 최근 3회를 제공한다, modules.md). 펌웨어(BIOS) 시간을 별도 값으로 분리해 '시작 프로그램을 꺼도 줄지 않는 부분'을 구분한다. S-06 효과 리포트는 같은 축에서 '변경 전 평균 / 변경 후 회차'를 비교한다 | 작업 관리자(마지막 BIOS 시간), Datadog(이산값은 막대), V3·V7 |
| I-5 | S-02 백그라운드 | 메모리 상태를 % 숫자 단독이 아닌 **상태 문구 + 한 문장 뜻**('여유가 있습니다' / '앱을 더 열면 느려질 수 있습니다')으로 보이고, 아래에 **메모리를 많이 쓰는 앱 상위 5개**(이름 + GB)를 붙인다. 메모리 정리 버튼 없음(N2)은 유지 | 활동 모니터(메모리 압박), iStat(상위 앱), Datadog Top List, V6 |
| I-6 | S-08 시작 프로그램 | 목록을 **정렬 가능한 표**로 바꾸고 기본 정렬을 '시작 시 영향'으로 한다. '영향' 열 머리글 툴팁에 측정 기준(CPU 시간 1초·디스크 I/O 3MB 등)을, '측정 안 됨'에는 '다음 부팅 후 측정됩니다'를 적는다. 영향 열은 높을수록 진한 옅은 음영만 쓰고 빨강·경고 아이콘은 쓰지 않는다 | 작업 관리자 시작 앱 탭·히트맵, Microsoft 시작 영향 정의 |
| I-7 | S-08 시작 프로그램 | **기본 열 4개(상태·이름·게시자·영향) + '열 선택'**으로 고급 열(시작 시 CPU 시간, 시작 시 디스크 I/O, 명령줄, 범위)을 켠다. 초보자·전문가 모드를 따로 만들지 않고 열 표시로 밀도를 조절한다. 오른쪽 상세 패널은 유지 | 작업 관리자 숨은 열, Process Explorer·활동 모니터 열 선택, 3.3절 관찰 7 |
| I-8 | S-14 성능 설정 | 디스크 최적화 카드를 **볼륨별 표**(드라이브 · 매체 · 마지막 최적화 · 예약 · 상태)로 바꾼다. 전원 모드·시각 효과·게임 모드는 큰 카드 대신 Windows 설정 앱과 같은 **설정 행**(이름 · 한 줄 설명 · 컨트롤)으로 한다. 성능 수치를 약속하는 그래프는 넣지 않는다 | 리소스 모니터 저장소 구역, 작업 관리자 표, Windows 설정 행(RO-14 2.2) |
| I-9 | S-03 스캔 진행, S-05 미리보기 | 진행 표시는 확정 진행 막대 + 'n / 전체' 글자 + 현재 단계 이름. 미리보기 합계 옆에 '용량이 큰 항목 상위 5개'를 붙여 합계의 원인을 보여 준다 | V6, Process Explorer·System Informer(원인 연결) |
| I-10 | ui-ux.md 5.1 트레이 | **트레이 아이콘 없음(P6)을 유지한다.** Process Explorer·HWiNFO·System Informer·iStat의 실시간 트레이 그래프는 상주를 전제로 하므로 가져오지 않는다. 선택 옵션 트레이 아이콘도 정적 아이콘으로 두고 실시간 그래프·숫자 아이콘은 넣지 않는다. 비용을 공개하는 Stats의 태도는 설정 > 정보에 '이 앱은 창을 닫으면 백그라운드에서 실행되지 않습니다'로 반영한다 | Stats(모니터링 비용 공개), 3.3절 관찰 6 |
| I-11 | 전 화면(시각 언어) | **테마는 시스템 설정을 따른다**(WPF Fluent의 시스템 테마 사용). 스킨·커스텀 배경·네온·그라데이션은 쓰지 않는다. 색은 무채색 + 시스템 강조 색 1개 + 상태색 2개(확인 권장·조치 필요)로 제한하고, 모든 숫자는 고정폭 숫자(tabular figures)로 정렬한다 | 작업 관리자 22H2, System Informer, 활동 모니터, Afterburner(스킨의 피할 점) |
| I-12 | S-02, S-06, S-11 | **차트를 넣는 곳은 3곳으로 한정한다**(저장 공간 막대, 부팅 시간 막대, 효과 리포트 전후 막대). 그 밖의 수치는 숫자 + 단위로 충분하다. 우리 제품은 상시 모니터가 아니고 feature-spec에 실시간 CPU 표시 기능이 없으므로 실시간 CPU 그래프는 넣지 않는다 | Grafana(인지 부담 감소), Datadog(선 그래프 남용 경고), V8·V9 |

### 5.3 ui-ux.md 재구성(RO-13)에 넘길 메모
- I-1의 2단 구성 여부는 RO-14 결과(정리 제품의 홈 구성)와 함께 결정한다. 결정 전에는 I-2·I-3·I-11처럼 레이아웃과 무관한 항목부터 반영할 수 있다.
- 4.1 표의 '쓰지 않을 표현'은 ui-ux.md의 공통 규칙(C1~C12)이나 시각 언어 절에 금지 목록으로 옮긴다.
- 부팅 시간 분리(I-4)는 측정 데이터(modules.md 3.7절, 이벤트 ID 100 `BootTime`)에 펌웨어 시간이 따로 있는지 확인이 필요하다. 제공하지 않으면 '전체 부팅 시간'만 보이고 분리는 뒤로 미룬다.

---

## 6. 출처 목록

모든 출처의 확인일은 **2026-12-10**이다. 표시: [확인] 본문 확인, [검색] 검색 결과 요약만 확인, [확인*] 가져오기 도구 요약으로 확인.

| 제품·주제 | URL | 근거 |
|---|---|---|
| 작업 관리자 | https://blogs.windows.com/windowsexperience/2013/06/06/windows-8-task-manager-in-depth/ | 확인 |
| 작업 관리자 | https://learn.microsoft.com/en-us/troubleshoot/windows-server/support-tools/support-tools-task-manager | 확인 |
| 작업 관리자 | https://learn.microsoft.com/en-us/archive/blogs/tip_of_the_day/tip-of-the-day-startup-itemsagain | 확인 |
| 작업 관리자 | https://www.ninjaone.com/blog/how-to-graph-summary-view-in-task-manager/ | 확인 |
| 작업 관리자 | https://www.windowscentral.com/whats-new-task-manager-windows-11-version-22h2 | 검색 |
| 작업 관리자 | https://www.ghacks.net/2022/01/21/windows-11-has-a-new-task-manager-with-a-fluent-design-heres-how-you-can-try-it-in-the-insider-program/ | 검색 |
| 작업 관리자 | https://www.windowscentral.com/software-apps/windows-11/how-to-change-the-task-manager-default-startup-page-on-windows-11 | 검색 |
| 작업 관리자 | https://www.howtogeek.com/265623/what-is-last-bios-time-in-the-windows-task-manager/ | 검색 |
| 리소스 모니터 | https://en.wikipedia.org/wiki/Resource_Monitor | 확인 |
| 리소스 모니터 | https://technet.microsoft.com/en-us/library/cc749226(v=ws.10) | 검색 |
| 리소스 모니터 | https://www.digitalcitizen.life/how-use-resource-monitor-windows-7/ | 검색 |
| 리소스 모니터 | https://www.thewindowsclub.com/use-resource-monitor-windows-10 | 검색 |
| Process Explorer | https://learn.microsoft.com/en-us/sysinternals/downloads/process-explorer | 확인 |
| Process Explorer | https://www.threatdown.com/blog/process-explorer-part-two/ | 확인 |
| Process Explorer | https://www.computerworld.com/article/1346034/installing-and-tweaking-process-explorer-part-2.html | 검색 |
| Process Explorer | https://documentation.help/procexp/System_Information.htm | 검색 |
| Process Explorer | https://www.addictivetips.com/windows-tips/process-explorer | 검색 |
| System Informer | https://system-informer.com | 확인 |
| System Informer | https://github.com/winsiderss/systeminformer | 확인 |
| System Informer | https://github.com/processhacker/processhacker/releases | 검색 |
| System Informer | https://www.neowin.net/software/system-informer-307578/ | 검색 |
| HWiNFO | https://www.techspot.com/downloads/5245-hwinfo64.html | 검색 |
| HWiNFO | https://www.softpedia.com/reviews/windows/HWiNFO64-Review-462713.shtml | 검색 |
| HWiNFO | https://www.hwinfo.com/forum/threads/hard-to-read-alert-threshold-colored-systray-icon.2556 | 검색 |
| HWiNFO | https://www.hwinfo.com/forum/threads/only-sensors-on-the-system-tray.4348/ | 검색 |
| HWiNFO | https://hackingpc.pages.dev/pc-optimization/hwinfo64-sensor-monitoring-guide | 검색 |
| Afterburner+RTSS | https://wccftech.com/how-to-set-up-high-quality-performance-overlays-with-rtss/ | 확인 |
| Afterburner+RTSS | https://www.msi.com/blog/msi-afterburner-on-screen-display | 검색 |
| Afterburner+RTSS | https://www.microcenter.com/site/mc-news/article/onscreen-msi-afterburner.aspx | 검색 |
| NZXT CAM | https://nzxt.com/en-intl/pages/cam-release-notes | 확인* |
| NZXT CAM | https://nzxt.com/en-intl/blogs/news/cam-upgrades-to-3-5 | 확인* |
| NZXT CAM | https://nzxt.com/software/cam | 확인 |
| NZXT CAM | https://www.tomshardware.com/news/nzxt-cam-3.5-software-update,35613.html | 검색 |
| iStat Menus | https://www.macrumors.com/2024/07/31/istat-menus-7-0-brings-new-features | 확인 |
| iStat Menus | https://bjango.com/help/istatmenus6/historygraphs/ | 검색 |
| iStat Menus | https://apps.apple.com/app/id6499559693 | 검색 |
| iStat Menus | https://thesweetbits.com/tools/istat-menus/ | 검색 |
| Stats | https://github.com/exelban/stats | 확인 |
| Stats | https://github.com/exelban/stats/tree/master/Kit/Widgets | 확인 |
| Stats | https://formulae.brew.sh/cask/stats | 검색 |
| 활동 모니터 | https://support.apple.com/guide/activity-monitor/view-memory-usage-actmntr1004/mac | 확인 |
| 활동 모니터 | https://support.apple.com/kb/PH19650 | 확인 |
| 활동 모니터 | https://support.apple.com/guide/activity-monitor/welcome/mac | 확인 |
| 활동 모니터 | https://support.apple.com/guide/activity-monitor/view-cpu-activity-actmntr43452/mac | 확인 |
| 활동 모니터 | https://support.apple.com/guide/activity-monitor/view-information-about-processes-actmntr1001/mac | 확인 |
| 활동 모니터 | https://support.apple.com/guide/activity-monitor/quit-a-process-actmntr1002/mac | 확인 |
| Grafana | https://grafana.com/docs/grafana/latest/panels-visualizations/visualizations/stat/ | 확인 |
| Grafana | https://grafana.com/docs/grafana/latest/panels-visualizations/configure-thresholds/ | 확인 |
| Grafana | https://grafana.com/docs/grafana/latest/dashboards/build-dashboards/best-practices/ | 확인 |
| Grafana | https://notes.kodekloud.com/docs/Grafana-Prometheus-for-Metrics-Driven-Observability/Visualizing-Metrics-in-Grafana/Single-Value-Panels-Stat-Gauge-Bar-Gauge/page | 검색 |
| Datadog | https://docs.datadoghq.com/dashboards/widgets/ | 확인 |
| Datadog | https://www.datadoghq.com/blog/timeseries-metric-graphs-101/ | 확인 |
| Datadog | https://www.datadoghq.com/blog/summary-graphs-metric-graphs-101/ | 확인* |
| 파일 탐색기(보조) | https://support.microsoft.com/help/4344866 | 검색 |
| 파일 탐색기(보조) | https://www.easeus.com/c-drive/c-drive-red-bar.html | 검색 |
