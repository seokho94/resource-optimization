> **기준일: 2026-12-10 (웹 조사 수행일)**

# 디스크 공간 분석 도구·Windows 1st-party 앱 UI 벤치마크

- 작업: RO-16 (상위: RO-13 시중 서비스 UI/UX 벤치마크 기반 UI/UX 설계 재구성)
- 작성 방식: 웹 조사(WebSearch·WebFetch, 일부는 curl로 원문을 받아 본문 확인). Microsoft Learn·Microsoft Support·Windows 블로그, 제품 공식 가이드·변경 내역, 오픈소스 저장소(GitHub)의 XAML 소스, 리뷰 기사
- 관련 문서: 정리·최적화 제품의 UI/UX는 [ux-benchmark-optimizers.md](./ux-benchmark-optimizers.md)(RO-14), 시스템 모니터의 UI/UX는 [ux-benchmark-monitors.md](./ux-benchmark-monitors.md)(RO-15), 기능·가격 비교는 [competitors.md](./competitors.md)에 있다. 이 문서는 **디스크 공간을 어떻게 보여 주고 지우게 하는가**와 **Windows 기본 앱이 실제로 쓰는 레이아웃·수치**를 다룬다. 결과는 [../design/ui-ux.md](../design/ui-ux.md) 재구성(RO-13), 특히 S-07(정리 모듈별 상세)과 S-15(대용량 파일 탐색)의 근거로 쓴다.

---

## 1. 조사 개요

### 1.1 목적
- 디스크 분석기가 **트리맵·선버스트·목록을 어떻게 조합하고**, 큰 파일을 찾아 **삭제까지 어떤 확인 단계를 두는지** 확인해 S-15를 실제 도구처럼 만든다.
- 사람이 디자인한 Windows 11 기본 앱이 쓰는 **실제 레이아웃 패턴과 수치**(카드 간격, 패딩, 페이지 폭, 헤더 스타일, 아이콘, 강조색 범위)를 모은다. 'AI가 만든 것 같은' 인상은 대개 근거 없는 여백·색·장식에서 나오므로, OS와 같은 수치를 쓰면 그 인상을 줄일 수 있다.
- Microsoft Learn의 Windows 앱 디자인 가이드를 요약하고, 각 항목을 우리 기술 전제(WPF .NET 10 + 내장 Fluent 테마, [tech-stack.md](../design/tech-stack.md))로 구현할 수 있는지 판정한다.

### 1.2 방법
- 대상 (A) 디스크 공간 분석·정리 도구 6개: WizTree, WinDirStat 2.x, TreeSize, SpaceSniffer, DaisyDisk(macOS), GrandPerspective(macOS). 참고로 Windows 11 설정 > 저장소 > 정리 권장 사항.
- 대상 (B) Windows 11 1st-party 앱 7개: 설정 앱, 작업 관리자, PowerToys, Dev Home(종료, 후속 포함), Microsoft PC Manager, WinUI 3 Gallery, Windows 보안. 공통 기준으로 Windows Community Toolkit SettingsControls.
- (A) 분석 항목: ① 트리맵·선버스트·목록 조합, ② 대용량 파일 탐색 흐름, ③ 삭제 확인 UX, ④ 색 구분과 범례, ⑤ 키보드·표 보기 대안, ⑥ 가져올 점/피할 점.
- (B) 분석 항목: ① 레이아웃 패턴(NavigationView, SettingsCard/SettingsExpander, InfoBar, 브레드크럼, 페이지 헤더), ② 아이콘(Segoe Fluent Icons), ③ 여백·밀도, ④ 강조색 사용 범위, ⑤ 배경 재질(Mica)과 상태 표시, ⑥ 잘한 점/피할 점.
- 근거 표기(RO-14·RO-15와 같다):
  - **[확인]** 페이지를 직접 열어 본문(또는 소스 파일)에서 확인한 내용
  - **[검색]** 페이지를 열지 못해 검색 결과 요약으로만 확인한 내용
  - **[추정]** 출처가 없는 조사자의 추론. 설계 결정의 단독 근거로 쓰지 않는다.

### 1.3 기준일
- 모든 출처는 **2026-12-10**에 확인했다. 6장 출처 목록의 확인일도 모두 같다. 제품 UI는 버전마다 바뀌므로 설계 확정 전에 실물을 설치해 다시 확인한다.

### 1.4 한계
- **스크린샷을 직접 보지 못했다.** 시각 특징(색, 비율)은 공식 문서의 서술과 XAML 소스 값으로 재구성했다. 소스가 공개된 PowerToys·WinUI Gallery·Community Toolkit·Dev Home은 수치 근거가 단단하고, 설정 앱·작업 관리자·PC Manager·Windows 보안은 소스가 없어 블로그·리뷰 근거다.
- 자동 접근이 막힌 사이트: uderzo.it(SpaceSniffer 공식, DNS 실패), knowledgebase.jam-software.com, windowsreport.com, thurrott.com, neowin.net, betanews.com(DNS 실패), ghacks.net, techspot.com, windowsforum.com, elevenforum.com(403). 이 경우 검색 요약이나 다른 기사로 대신하고 [검색]으로 표시했다.
- **SpaceSniffer는 공식 사이트를 열지 못해** 패키지 설명·위키백과 근거다. 근거가 가장 약하다.
- **TreeSize의 삭제 동작**은 검색 요약으로만 확인했다.
- WebFetch는 요약 모델을 거쳐 본문을 돌려주므로, [확인] 인용도 원문과 표현이 조금 다를 수 있다.
- 경쟁 제품 스크린샷은 저작권 문제로 저장소에 넣지 않는다. 출처 URL과 텍스트 설명만 남긴다.

---

## 2. 디스크 분석 도구 분석과 비교표

### 2.1 WizTree (Antibody Software, Windows)

| 항목 | 내용 |
|---|---|
| 뷰 조합 | 결과를 **Tree View(폴더 크기순) / File View(개별 파일) / 트리맵** 세 가지로 보여 주고, 트리맵은 창 하단에 붙는다 [검색]. v3.10에서 쿠션 트리맵이 들어왔고 "Selecting files on the treemap will highlight the file on the tree view and vice versa" — **양방향 선택 연동**이다 [확인]. 트리맵의 큰 항목에는 이름·크기가 적히고, 더블클릭하면 그 폴더로 확대, `..`은 한 단계 위, `\`는 루트로 돌아간다. 확대 애니메이션은 끌 수 있다 [확인]. 여유 공간을 트리맵에 표시하는 옵션이 있다 [확인] |
| 대용량 파일 탐색 | File View가 모든 파일을 크기순으로 나열한다. 기본 **상위 1,000개**, "Max files to display"로 바꿀 수 있고 'ALL'이면 느려질 수 있다고 경고한다 [확인]. 검색 문법: `*.mp3`, 공백=AND, `|`=OR, `!`=NOT, `>=500m <=1g`, `<2020/01/01`, `>=today-7`, 정규식 [확인]. File Types 보기(F8)는 확장자별 합계를 보여 주고, 확장자를 오른쪽 클릭→'Select'하면 그 확장자 파일 전체가 선택된다 [확인]. 중복 파일은 이름·크기(·날짜)로만 판별하고 "does not compare the file contents so take care"라고 경고한다 [확인] |
| 삭제 확인 | v1.01부터 "Delete functions now use standard windows dialogs" — Windows 표준 삭제 대화 상자를 쓴다 [확인]. 따라서 휴지통/Shift+Delete 영구 삭제는 셸 동작을 따른다 [추정]. 다른 프로그램에서 지운 파일도 감지해 **목록에 취소선, 합계에서 제외, 트리맵에 빨간 외곽선**으로 표시하고 삭제 중 폴더 크기가 실시간 갱신된다 [확인]. 공식 경고 "Take care not to remove any files that are required for the correct operation of your PC" [확인]. 시스템 경로 자동 차단은 문서에서 찾지 못했다 [추정] |
| 색·범례 | Options→Colors에서 'Color by: Extension', **Default / Color Blind 프리셋** [확인]. 쿠션 그라디언트와 표의 교대 행 색을 끌 수 있고 다크·고대비 모드를 지원한다 [확인] |
| 키보드·표 대안 | F3 폴더 선택, F4 트리 접기, F6 상위 선택, F7 하위 재선택, F8 File Types, F9 트리맵 토글, F10/F11 확대/축소, Ctrl+F5 선택 폴더 재스캔, Ctrl+휠 글자 크기 [확인]. 열 머리글로 정렬, CSV 내보내기(Ctrl+Alt+E), 들여쓰기 텍스트 복사(Ctrl+Alt+C) [확인]. 트리맵을 꺼도 표만으로 모든 작업이 가능하다 [추정] |
| 가져올 점 | 표↔트리맵 선택 연동, 단계 확대와 루트 복귀, 색약 프리셋, 삭제 후 취소선·합계 즉시 반영, 판별 한계를 밝히는 정직한 경고 |
| 피할 점 | 일반 사용자에게 과한 검색 문법, 시스템 경로 보호 장치 없음 |

출처(확인일 2026-12-10)
- https://diskanalyzer.com/guide [확인]
- https://diskanalyzer.com/about [확인]
- https://diskanalyzer.com/whats-new [확인]
- https://diskanalyzer.com/faq [확인]

### 2.2 WinDirStat 2.x (오픈소스, Windows)

| 항목 | 내용 |
|---|---|
| 뷰 조합 | "WinDirStat links several views together. Selecting an item in one view updates the others." [확인]. 위쪽 탭(All Files 트리 표, Largest Files, Duplicate Files, Search Results, File Watcher, Permissions)과 File Types 창, Visualization 창으로 구성되고 툴바의 Window Layout으로 배치를 바꾼다. F9 시각화, F8 파일 유형 창 토글 [확인]. 시각화는 **트리맵(Rows/Squarified/Hilbert/Moore), Flame Graph, Sunburst** 중 고른다 [확인]. 트리 표의 'Size Proportion' 막대에 마우스를 올리면 전체 대비·상위 폴더 대비 비율이 함께 보인다 [확인]. `<Free Space>`, `<Unknown>` 가상 항목을 넣을 수 있고 Unknown이 생기는 이유(메타데이터, 섀도 복사본 등)를 문서로 설명한다 [확인] |
| 대용량 파일 탐색 | Largest Files 탭: 기본 50개, 0~10,000 설정 [확인]. Ctrl+F 검색: glob/정규식, 논리·물리 크기 범위, 파일/폴더, 소유자. 결과가 상한에 걸리면 큰 파일 위주로 남기고 '+'로 불완전함을 표시 [확인]. 확장자 목록 더블클릭 = 그 확장자 검색 [확인]. 중복은 내용 해시(xxHash)로 판별하고, 64MiB 초과 파일에 샘플 해시를 쓰면 'Probable duplicates'로 구분 표시 [확인] |
| 삭제 확인 | Delete = 휴지통, Shift+Delete = 'Delete Permanently', 경고 "Permanent deletion is not easily reversible." [확인]. 문서의 **Safe Cleanup Workflow**: Ctrl+E로 탐색기에서 확인 → 일반 파일은 휴지통 삭제 → Refresh Selected [확인]. **What Not to Delete** 표가 상황별로 더 안전한 대안을 먼저 권한다(앱은 제거 프로그램, 구성 요소 저장소는 Component Store Cleanup) [확인]. 확인 창은 작업별(영구 삭제, 휴지통 삭제, 휴지통 비우기, 최대 절전 끄기, 섀도 복사본 삭제 등)로 켜고 끌 수 있고 기본값은 모두 켜짐 [확인]. 시스템 경로는 자동 차단하지 않고 문서로 경고만 한다 [확인] |
| 색·범례 | 확장자 목록이 곧 범례(확장자·색·설명·바이트·%·파일 수). 모르는 확장자는 'Group Unregistered Types'로 한 색에 묶는다 [확인]. 공식 사이트: "Area shows size, color shows file type, and nesting shows the folder structure." [확인]. 색 프리셋 **Classic, Calm, Flat, Pastel, High Contrast, Custom**, 쿠션 음영 세부 설정, 다크 모드에서 격자 색 자동 조정 [확인] |
| 키보드·표 대안 | Enter 열기, Ctrl+E 탐색기에서 보기, Alt+Enter 속성, Ctrl+M 이동, Ctrl+I 설정 [확인]. 열 머리글 정렬, 머리글 오른쪽 클릭으로 열 선택, 글꼴·툴바 배율 100~200% 또는 Windows 설정 따름, CSV/JSON 내보내기·다시 열기 [확인] |
| 가져올 점 | 더 안전한 대안을 먼저 권하는 정리 가이드, 'Calm' 프리셋, 작업별 확인 창, Unknown 공간 설명, 글꼴 배율 |
| 피할 점 | 기능 과밀(VSS 삭제·DISM /ResetBase·프로필 삭제가 한 메뉴에 있음) — 일반 사용자 앱에는 위험하다 |

출처(확인일 2026-12-10)
- https://windirstat.net/ [확인]
- https://github.com/windirstat/windirstat/wiki/Getting-Started [확인]
- https://github.com/windirstat/windirstat/wiki/Reading-Results [확인]
- https://github.com/windirstat/windirstat/wiki/Cleaning-Up [확인]
- https://github.com/windirstat/windirstat/wiki/Settings [확인]
- https://github.com/windirstat/windirstat/wiki/Search-Filters-and-Duplicates [확인]

### 2.3 TreeSize Free / Professional (JAM Software, Windows)

| 항목 | 내용 |
|---|---|
| 뷰 조합 | 왼쪽 드라이브·폴더 트리 + 오른쪽 탭(Chart, Details, Extensions, Users, Age of Files, Top Files) [확인]. 트리 행 배경의 그라디언트 막대가 크기를 나타낸다 [검색]. 차트는 파이·막대·트리맵이고 트리에서 고른 항목의 하위를 보여 준다 [확인]. 트리맵 더블클릭 = 트리에서 그 폴더로 이동, 'Level of detail' 슬라이더로 최소 타일 크기 조절(너무 작으면 "complex and confusing"), 작은 폴더는 'Other'로 묶음 [확인]. 트리맵은 Free 4.0(2017)부터 포함 [검색] |
| 대용량 파일 탐색 | **Top Files는 유료판(Personal/Pro) 전용** [검색]. 표시 개수와 기준(파일 크기/할당 크기)을 옵션에서 정하고 System Volume Information·휴지통은 제외 [확인]. 리본: Delete, Properties, Export, Copy, Open in Explorer, Copy as path, 선택 반전 등 [확인]. Extensions 보기: 'Show files of this extension', 'Filter by this…', Details 표에 확장자 열 추가, 파일 유형 그룹('Audio Files', 'System Files') [확인] |
| 삭제 확인 | 'Move to the Recycle Bin' 옵션이 켜져 있으면 휴지통, 꺼져 있으면 디스크에서 삭제. Shift+Delete는 영구 삭제. 탐색기와 같은 방식 [검색] |
| 색·범례 | 트리맵 색은 파일 유형이 아니라 **폴더 깊이**(진한 파랑→연한 파랑). 색 구성표 선택 가능. 파일·확장자·유형 그룹 타일을 켜면 계층(폴더→그룹→확장자→파일)과 범례가 바뀐다. 2D/3D 전환 [확인] |
| 키보드·표 대안 | Details 표 50개 이상 열, 머리글 오른쪽 클릭으로 열 선택, TXT·HTML·RTF·XLSX·CSV 내보내기 [확인]. 단축키 목록은 확인하지 못했다 |
| 가져올 점 | 트리 행 배경 막대(표 안에서 크기 비교), 확장자 기반 필터, 작은 항목 'Other' 묶음, 휴지통 옵션 |
| 피할 점 | 3D 차트, 리본 기능 과밀, 깊이만 나타내는 단색 트리맵(유형 정보가 없음), 핵심 기능(Top Files)의 유료 잠금 |

출처(확인일 2026-12-10)
- https://manuals.jam-software.com/treesize/EN/top-files.html [확인]
- https://manuals.jam-software.com/treesize/EN/charts.html [확인]
- https://manuals.jam-software.com/treesize/EN/extensions.html [확인]
- https://manuals.jam-software.com/treesize/EN/details.html [확인]
- https://www.jam-software.com/treesize/details-view.shtml [확인]
- https://www.jam-software.com/treesize_free [검색]
- https://knowledgebase.jam-software.com/6389 [검색 — 직접 열기 실패]

### 2.4 SpaceSniffer (Uderzo, Windows) — 근거가 가장 약함

| 항목 | 내용 |
|---|---|
| 뷰 조합 | **트리맵 하나가 중심**이고 표 형태의 보조 보기는 사실상 없다 [확인]. 클릭하면 폴더 내용이 펼쳐지고 더블클릭하면 확대, 브라우저처럼 Back·Home 버튼. 스캔이 끝나기 전에도 탐색할 수 있다 [확인] |
| 대용량 파일 탐색 | 필터 예 `*.jpg`, `>1mb`, `<3months`, 제외는 `|` 접두 [확인]. 텍스트 보고서 내보내기 [확인] |
| 삭제 확인 | 오른쪽 클릭→'Delete' [확인]. 휴지통 사용 여부는 공식 사이트가 막혀 확인하지 못했다 [추정] |
| 색·범례 | 파일 유형별 색 지정 [확인]. 색 태그(red·yellow·green·blue)를 Ctrl+1 등으로 붙이고 `:red`로 필터, `|:red`로 제외 [확인]. 디스크 변경을 **깜박임**으로 표시 [확인] |
| 키보드·표 대안 | 태그 단축키만 확인. 표 대안 없음 [확인] |
| 가져올 점 | '검토 완료' 태그 개념(사용자가 본 항목 표시) |
| 피할 점 | 깜박임 효과(차분한 UI에 어긋남, WCAG 2.3 관련 주의), 표 대안 없음, "can be a bit overwhelming", "cluttered"라는 평 [확인] |

출처(확인일 2026-12-10)
- https://community.chocolatey.org/packages/spacesniffer [확인]
- https://www.fosshub.com/SpaceSniffer.html [확인]
- https://en.wikipedia.org/wiki/SpaceSniffer [확인]
- http://www.uderzo.it/main_products/space_sniffer/ [접근 실패 — DNS 오류]

### 2.5 DaisyDisk (macOS)

| 항목 | 내용 |
|---|---|
| 뷰 조합 | **선버스트 맵 + 사이드바 목록**. 색 조각은 폴더, 회색 조각은 파일, 모든 조각은 크기순. 너무 얇은 항목은 반투명 'smaller objects' 조각으로 묶는다 [확인]. 마우스를 올리면 사이드바에 내용이 뜨고, 클릭하면 들어가고, 가운데를 클릭하면 위로 [확인]. 사이드바 표시: 취소선 = 외부에서 바뀐 항목(재스캔 권장), 보라색 = 제한된 폴더, 'hidden space' 가상 항목(purgeable·스냅샷 등) [확인] |
| 대용량 파일 탐색 | 다운로드, 영화·음악, iOS 백업, 게임 등 **일상 위치별 안내** [확인]. "use iTunes'/Steam's own UI to delete" — 앱이 관리하는 데이터는 그 앱에서 지우라고 안내 [확인]. Space로 Quick Look 미리보기(맵·사이드바·Collector 어디서나) [확인] |
| 삭제 확인 | 조각을 하단 **Collector**로 끌어 넣는다(메뉴·⌘⌫도 가능). "Don't worry, the files remain intact until you click the Delete button." [확인]. Collector를 펼쳐 미리보거나 × 버튼으로 뺄 수 있다 [확인]. /System, /Library, 홈 폴더는 **Collector가 아예 받지 않는다**(시스템 메시지 표시), 묶음 조각도 받지 않는다 [확인]. Delete 후 **5초 동안 Cancel** 가능 [확인]. 휴지통을 거치지 않고 영구 삭제("so that the disk space is actually recovered") [확인]. 삭제해도 여유 공간이 바로 늘지 않는 이유(로컬 스냅샷)를 설명 [확인]. 권장 규칙 "only delete the files that you can recognize… created or downloaded yourself" [확인] |
| 색·범례 | 폴더=색, 파일=회색, 제한 항목=보라, 묶음=반투명 [확인]. 색은 유형이 아니라 위치를 구분한다 [추정] |
| 키보드·표 대안 | ↑↓·PgUp/PgDn·Home/End로 현재 폴더 파일 선택, ⌘↑ 상위, ⌘[ / ⌘] 기록, Return 들어가기, Space 미리보기, ⌘⌫ Collector 넣기/빼기, ⌘R 재스캔 [확인]. 선버스트를 쓰지 않고 키보드만으로 목록 탐색이 가능하다 [확인] |
| 가져올 점 | '담기 → 검토 → 실행' 2단계, 보호 경로는 담기 자체를 거부, 실행 직후 짧은 취소, '직접 만들거나 받은 파일만 지우라'는 가이드, 미리보기 |
| 피할 점 | 기본 영구 삭제 — Windows 앱에서는 휴지통 기본이 신뢰에 유리하다 [추정] |

출처(확인일 2026-12-10)
- https://daisydiskapp.com/guide/4/en/UnderstandingSunburst/ [확인]
- https://daisydiskapp.com/guide/4/en/DeletingFiles/ [확인]
- https://daisydiskapp.com/guide/4/en/WhatToDelete/ [확인]
- https://daisydiskapp.com/guide/4/en/Undelete/ [확인]
- https://daisydiskapp.com/guide/4/en/Previewing/ [확인]
- https://daisydiskapp.com/guide/4/en/LocatingSpaceWasters/ [확인]
- https://daisydiskapp.com/guide/4/en/Hotkeys/ [확인]

### 2.6 GrandPerspective (macOS, 오픈소스)

| 항목 | 내용 |
|---|---|
| 뷰 조합 | **트리맵 창 + Control Panel**(Info·Display 등 탭). 파일 목록 표는 없다 [확인]. 같은 데이터를 다르게 보는 'Twin/duplicate view', 정리 전후 비교용 재스캔 [확인] |
| 대용량 파일 탐색 | 마우스를 올리면 선택, 클릭하면 선택 고정, 상위 폴더도 함께 강조 [확인]. 이름 검색 [확인]. **필터**(항목을 아예 뺌)와 **마스크**(숨기되 공간은 그대로)를 구분 [확인] |
| 삭제 확인 | 삭제는 휴지통으로. "By default, the control is disabled to reduce the chance of accidental file deletion" — **삭제 기능이 기본 꺼짐** [확인]. 환경설정에서 '삭제 끔 / 파일만 허용 / 폴더까지 허용'과 확인 창 사용 여부를 고른다 [확인]. 폴더를 지우면 보기에 안 보이는 파일(마스크·권한·스캔 이후 생성)도 함께 휴지통으로 간다고 경고 [확인]. Info 탭에 'Freed space'와 삭제한 파일 수 [확인] |
| 색·범례 | 색 매핑 10종 이상(Extension, File type, Folder, Top Folder, Level, Name, 생성·수정·접근일, Size, Nothing) [확인]. "When a color mapping is used where colors have a meaningful interpretation, a description will be shown alongside each color" — **의미 있는 매핑일 때만 범례 표시** [확인]. 'Show entire volume'으로 여유 공간까지 표시 [확인] |
| 키보드·표 대안 | 선택 고정 후 화살표 이동, ⌘+/⌘- 확대·축소, Space 미리보기 [확인]. 표 대안이 없어 접근성이 약하다 [추정] |
| 가져올 점 | 위험 기능 기본 꺼짐과 단계적 허용, 보이지 않는 파일까지 지워진다는 경고, 확보한 공간 집계, 의미 있을 때만 범례 |
| 피할 점 | 표 대안 없음 |

출처(확인일 2026-12-10)
- https://grandperspectiv.sourceforge.net/ [확인]
- https://grandperspectiv.sourceforge.net/HelpDocumentation/NavigatingViews.html [확인]
- https://grandperspectiv.sourceforge.net/HelpDocumentation/ViewDisplayPanel.html [확인]
- https://grandperspectiv.sourceforge.net/HelpDocumentation/Preferences.html [확인]
- https://grandperspectiv.sourceforge.net/HelpDocumentation/ViewInfoPanel.html [확인]
- https://grandperspectiv.sourceforge.net/HelpDocumentation/MasksAndFilters.html [확인]

### 2.7 (참고) Windows 11 설정 > 저장소 > 정리 권장 사항

- 경로: 설정 > 시스템 > 저장소 > 저장소 관리 > 정리 권장 사항 [검색].
- 범주 4개: 임시 파일 / 크거나 사용하지 않는 파일 / 클라우드에 동기화된 파일 / 사용하지 않는 앱. 범주마다 체크박스로 고른 뒤 '정리' 버튼 [검색].
- 시각화 없이 **범주별 체크 목록**만 쓴다. OS가 쓰는 패턴이라 사용자에게 익숙하다 [추정].

출처(확인일 2026-12-10)
- https://pureinfotech.com/free-up-space-cleanup-recommendations-windows-11/ [검색]
- https://support.microsoft.com/help/4027321 [검색]

### 2.8 비교표

| 항목 | WizTree | WinDirStat 2.x | TreeSize | SpaceSniffer | DaisyDisk | GrandPerspective |
|---|---|---|---|---|---|---|
| 주 시각화 | 쿠션 트리맵(하단) | 트리맵·Flame·선버스트 선택 | 파이·막대·트리맵 탭 | 트리맵 단독 | 선버스트 | 트리맵 단독 |
| 표(목록) | 트리 표 + 파일 표 | 트리 표 + 여러 탭 | 트리 + Details 표 | 없음 | 사이드바 목록 | 없음 |
| 선택 연동 | 양방향 | 양방향(모든 보기) | 트리맵→트리 이동 | — | 맵↔사이드바 | 상위 폴더 강조 |
| 큰 파일 목록 | File View 상위 1,000 | Largest Files 50(최대 10,000) | Top Files(유료판) | 필터로 대체 | 위치별 안내 | 검색으로 대체 |
| 삭제 기본값 | Windows 표준 대화 상자 | 휴지통(Shift=영구) | 옵션(휴지통 켜짐 시) | 확인 못 함 | **영구**(5초 취소) | 휴지통, **기능 기본 꺼짐** |
| 삭제 전 검토 단계 | 없음 | 작업별 확인 창 | 확인 창 | 확인 못 함 | **Collector에 담아 검토** | 확인 창(선택) |
| 보호 경로 | 없음(경고문만) | 없음(문서 경고) | 확인 못 함 | 확인 못 함 | **담기 거부** | 없음 |
| 색 기준 | 확장자 | 확장자(범례=확장자 목록) | 폴더 깊이 | 유형(사용자 지정) | 폴더/파일 구분 | 10종 이상 선택 |
| 색약·고대비 | Color Blind 프리셋, 고대비 | Calm·High Contrast 프리셋 | 색 구성표 | 확인 못 함 | 확인 못 함 | 팔레트 선택 |
| 키보드만으로 작업 | 가능(F키 체계) | 가능 | 가능[추정] | 제한적 | 가능 | 제한적 |
| 내보내기 | CSV, 클립보드 | CSV/JSON | TXT·HTML·XLSX·CSV | 텍스트 | 확인 못 함 | 확인 못 함 |
| 삭제 후 반영 | 취소선·합계 재계산 | Refresh Selected | 확인 못 함 | 깜박임 | 취소선(외부 변경) | Freed space 집계 |

### 2.9 정리: 디스크 분석 도구에서 확인된 공통 패턴
1. **표가 주, 시각화는 보조.** Windows 도구 3종(WizTree·WinDirStat·TreeSize)은 모두 트리 표를 기본 작업 공간으로 두고 트리맵은 끌 수 있는 보조 창이다. 표가 없는 SpaceSniffer·GrandPerspective는 '복잡하다'는 평과 접근성 약점을 함께 받는다.
2. **선택 연동이 기본.** 한 보기에서 고르면 다른 보기도 같은 항목을 가리킨다.
3. **색은 한 가지 의미만.** 색 기준을 하나(확장자, 깊이, 폴더/파일)로 정하고 그 목록이 곧 범례다. 무의미한 색이면 범례를 감춘다(GrandPerspective).
4. **삭제 안전 장치는 제품마다 다르고, 가장 강한 조합은 '담기 → 검토 → 실행 + 보호 경로 거부 + 짧은 취소'(DaisyDisk)다.** Windows 도구는 휴지통 기본을 공유한다.
5. **정직한 설명.** Unknown·숨은 공간(WinDirStat·DaisyDisk), 판별 한계(WizTree), 공간이 바로 늘지 않는 이유(DaisyDisk)를 문서와 화면에서 밝힌다.

---

## 3. Windows 1st-party 앱 패턴 분석

### 3.0 공통 기준: Community Toolkit SettingsCard와 Microsoft Learn 수치

1st-party 앱 대부분이 아래 수치를 공유한다. 우리 앱도 이 값을 출발점으로 삼는다.

**SettingsCard 기본값** (Community Toolkit `SettingsCard.xaml`) [확인]

| 항목 | 값 |
|---|---|
| Padding | 16,16,16,16 |
| MinHeight | 68 |
| HeaderIcon 최대 크기 / 여백 | 20 / 2,0,20,0 |
| ActionIcon(화살표) 최대 크기 | 13 |
| Description 글자 크기 | 12 |
| 세로로 접히는 폭(WrapThreshold) / 아이콘 숨김 폭 | 476 / 286 |
| 배경 / 테두리 / 모서리 | `CardBackgroundFillColorDefaultBrush` / `CardStrokeColorDefaultBrush` 1px / `ControlCornerRadius`(4) |
| 오른쪽 컨트롤 정렬 | 오른쪽 |

**설정 페이지 샘플** (Toolkit 문서·샘플) [확인]: 카드 간격 `SettingsCardSpacing` = **4**, 섹션 헤더 Margin `1,30,0,6`, 페이지 MaxWidth 1000, 클릭 가능한 카드는 `IsClickEnabled` + 오른쪽 화살표.

**간격 체계** (Microsoft Learn content-basics) [확인]: 버튼↔버튼 8, 컨트롤↔헤더 8, 컨트롤↔레이블 12, 콘텐츠 영역↔영역(카드) 12, 표면 가장자리↔텍스트 16, Title·Subtitle·Body 블록 사이 12, 다중 행 목록 아이콘 32, Expander 안 콘텐츠 들여쓰기 48 (단위 epx).

출처(확인일 2026-12-10)
- https://github.com/CommunityToolkit/Windows/blob/main/components/SettingsControls/src/SettingsCard/SettingsCard.xaml [확인]
- https://learn.microsoft.com/en-us/dotnet/communitytoolkit/windows/settingscontrols/settingscard [확인]
- https://learn.microsoft.com/en-us/windows/apps/design/basics/content-basics [확인]

### 3.1 Windows 설정 앱

| 항목 | 내용 |
|---|---|
| 레이아웃 | 항상 보이는 **왼쪽 탐색 창**: Home, System, Bluetooth & devices, Network & internet, Personalization, Apps, Accounts, Time & language, Gaming, Accessibility, Privacy & security, Windows Update [확인]. Home(23H2)은 최대 7개의 'interactive cards'(Recommended settings, Cloud storage, Account recovery, Personalization, Microsoft 365, Xbox, Bluetooth Devices)로 구성되고 카드에서 바로 조작한다. 조직 관리 기기에서는 나오지 않는다 [확인]. 상세 페이지 상단에 **브레드크럼**(예: 'System > Display')을 큰 제목 글꼴로 표시한다 [검색]. 상세 페이지는 카드형 행(왼쪽 아이콘·제목·설명, 오른쪽 컨트롤 또는 화살표)이 세로로 이어지고 하위 옵션은 Expander로 펼친다 [추정 — Toolkit 문서가 SettingsCard를 'Windows 11 style settings experiences' 재현용으로 소개 [확인]] |
| 아이콘 | 탐색 창은 **컬러 아이콘**, 본문 카드는 단색 Fluent 글리프 [검색/추정]. 컬러는 최상위 탐색에만 쓴다 |
| 여백·밀도 | 공식 수치는 공개되지 않았다. Toolkit·Gallery의 카드 간격 4, Padding 16, MinHeight 68은 설정 앱을 재현한 값으로 본다 [추정] |
| 강조색 | 토글 켜짐, 기본 버튼, 탐색 선택 표시에 한정 [추정] |
| 재질 | Mica 기본 레이어 [검색] |
| 잘한 점 | 깊은 계층을 브레드크럼으로 표시, 설정 즉시 반영, Home 카드가 상태 요약과 바로 실행을 묶음 |
| 피할 점 | Home 카드 상당수가 M365·Xbox 구독 홍보 — 유틸리티 앱이 따라 하면 광고 화면이 된다 |

출처(확인일 2026-12-10)
- https://en.wikipedia.org/wiki/Settings_(Windows) [확인]
- https://blogs.windows.com/windows-insider/2023/06/29/announcing-windows-11-insider-preview-build-23493/ [확인]
- https://learn.microsoft.com/en-us/dotnet/communitytoolkit/windows/settingscontrols/settingscard [확인]

### 3.2 작업 관리자 (22H2 이후)

| 항목 | 내용 |
|---|---|
| 레이아웃 | 발표 문구 "new hamburger style navigation bar", "new settings page", "new command bar on each page", 시스템 테마 자동 추종 [확인]. 예전 탭을 **왼쪽 탐색 창**으로 옮겼다(Processes, Performance, App history, Startup apps, Users, Details, Services, Settings) [확인]. 페이지마다 **명령 바**(New task, End task, Efficiency mode) [확인]. 설정 페이지에 기본 시작 페이지, 실시간 업데이트 속도 [확인]. 프로세스 **검색 상자를 제목 표시줄에** 두고(Build 25231 이후) 이름·PID·게시자로 거르며, 페이지를 옮겨도 필터 유지, Alt+F로 포커스 [검색] |
| 아이콘 | 효율 모드 프로세스에 나뭇잎, 일시 중단 프로세스에 일시 중지 아이콘 [확인] |
| 강조색 | 프로세스 열 **히트맵을 시스템 강조색**으로 칠하고, 강조색이 가독성을 해치면 기본 파랑으로 돌아간다 [검색]. 강조색을 '데이터 강도'에 쓰는 드문 사례 |
| 재질 | Mica [확인] |
| 잘한 점 | 탭 → 왼쪽 탐색 + 페이지별 명령 바로 Windows 11 셸 패턴에 맞춤, 제목 표시줄 검색 |
| 피할 점 | 프리뷰 때 Performance·Details에 옛 요소가 섞여 완성도가 고르지 않다는 평 [확인] — 새 셸에 옛 화면을 섞지 않는다 |

출처(확인일 2026-12-10)
- https://blogs.windows.com/windows-insider/2022/02/16/announcing-windows-11-insider-preview-build-22557/ [확인]
- https://www.windowslatest.com/2022/02/17/hands-on-with-windows-11s-redesigned-task-manager-with-dark-mode/ [확인]

### 3.3 PowerToys 설정 UI (오픈소스)

| 항목 | 내용 |
|---|---|
| 레이아웃 | NavigationView(`IsSettingsVisible=False`, 뒤로 가기·패널 토글 숨김, Compact/Expanded 전환 폭 1007). 모듈을 범주별로 중첩(System Tools, Windowing & Layouts, Input/Output, File Management, Advanced). 패널 하단에 OOBE·What's new·Feedback. 사용자 지정 TitleBar 안에 검색 AutoSuggestBox(Ctrl+F) [확인]. **페이지 헤더 `SettingsPageControl`**: 제목 `TitleTextBlockStyle`, 왼쪽 모듈 히어로 이미지(MaxWidth 160, `OverlayCornerRadius`, 오른쪽 여백 16), 오른쪽 보조 색 설명 + 'Learn more' 링크(간격 24), 섹션 간 RowSpacing 24, ScrollViewer Padding `0,0,20,48`, 폭 480 미만이면 한 열 [확인]. 본문은 `SettingsGroup`(헤더 BodyStrong, Margin `1,32,0,0`, 항목 영역 `0,8,0,0`) 안에 SettingsCard/SettingsExpander [확인]. 그룹 정책으로 잠긴 설정이면 **닫을 수 없는 InfoBar**(Informational, 아이콘 E72E) [확인] |
| 아이콘 | 탐색 창은 모듈별 **컬러 PNG**(`BitmapIcon`), Dashboard는 FontIcon E80F, 본문 카드는 단색 FontIcon(예: EDA7, EB3C) [확인] |
| 여백·밀도 | `SettingsCardSpacing` = **2**(Toolkit 4보다 촘촘), `PageMaxWidth` 1000, `PageHeaderMaxWidth` 1020, `SettingActionControlMinWidth` 240(오른쪽 컨트롤 폭 통일), 페이지 모서리 위쪽만 `8,8,0,0` [확인] |
| 강조색 | 토글·기본 버튼·선택 표시 [추정] |
| 재질 | `<MicaBackdrop />`, NavigationView 콘텐츠 배경 Transparent [확인] |
| 잘한 점 | 모든 모듈이 같은 템플릿(히어로 이미지·설명·링크·그룹 카드) — 화면이 수십 개여도 일관적. 오른쪽 컨트롤 최소 폭으로 열이 맞는다 |
| 피할 점 | 컬러 아이콘 수십 개로 탐색 창이 시끄러울 수 있다 [추정] |

출처(확인일 2026-12-10)
- https://github.com/microsoft/PowerToys/blob/main/src/settings-ui/Settings.UI/SettingsXAML/Views/ShellPage.xaml [확인]
- https://github.com/microsoft/PowerToys/blob/main/src/settings-ui/Settings.UI/SettingsXAML/Controls/SettingsPageControl/SettingsPageControl.xaml [확인]
- https://github.com/microsoft/PowerToys/blob/main/src/settings-ui/Settings.UI/SettingsXAML/App.xaml [확인]
- https://github.com/microsoft/PowerToys/tree/main/src/settings-ui/Settings.UI/SettingsXAML (SettingsGroup.xaml, GPOInfoControl.xaml, MainWindow.xaml, AlwaysOnTopPage.xaml) [확인]

### 3.4 Dev Home (종료) → 설정 > 시스템 > 고급

| 항목 | 내용 |
|---|---|
| 상태 | "Starting May 2025, Dev Home will no longer be supported as a feature in Windows 11." [확인]. GitHub 저장소는 2025-06-05 보관(읽기 전용) [확인]. 후속은 **설정 > 시스템 > 고급(Advanced, 이전 'For developers')**: 작업 표시줄 작업 끝내기, 파일 탐색기 개발자 옵션·버전 관리 통합, 긴 경로, 가상 작업 공간, Terminal, sudo, 개발자 모드, Dev Drive. 25H2부터 이 구성이며 저장소 microsoft/windowsAdvancedSettings [확인] |
| 당시 레이아웃 | 위젯 대시보드(CPU·GPU·Memory·Network 등), Machine configuration, Environments, Extensions [확인]. 설정 페이지는 `NavigationViewHeaderBehavior` + **`BreadcrumbBar`** 헤더, `ItemsRepeater` 안의 클릭 가능한 SettingsCard로 하위 페이지 이동, HeaderIcon은 Fluent 글리프, `MaxPageContentWidth`·`SettingsCardMargin` 리소스 [확인] |
| 시사점 | 설정 앱의 브레드크럼 + 클릭 카드 패턴을 독립 앱에서 그대로 재현한 사례. 결국 기능이 OS 설정에 흡수됐다 — 단순 설정 묶음은 독립 앱의 가치가 약하다 [추정] |

출처(확인일 2026-12-10)
- https://learn.microsoft.com/en-us/windows/dev-home/ [확인]
- https://github.com/microsoft/devhome [확인]
- https://github.com/microsoft/devhome/blob/main/settings/DevHome.Settings/Views/SettingsPage.xaml [확인]
- https://learn.microsoft.com/en-us/windows/advanced-settings/ [확인]
- https://github.com/microsoft/windowsAdvancedSettings [확인]

### 3.5 Microsoft PC Manager

| 항목 | 내용 |
|---|---|
| 레이아웃 | 왼쪽 사이드바 5개(Home, Protection, Storage, Apps, Toolbox) + Settings·Feedback [확인/검색]. Home의 PC Boost 영역에 메모리 사용량·임시 파일 크기와 큰 Boost 버튼, 그 아래 Health check·Process·Deep cleanup·Startup 바로가기 타일 [확인/검색]. Toolbox는 Windows 기본 도구 바로가기 [확인] |
| 아이콘·강조색·재질 | 확인하지 못했다(소스 비공개, 리뷰 사이트 다수 차단) |
| 잘한 점 | 기능을 5개 범주로 묶은 단순한 탐색, 실제 수치(GB, %) 표시 |
| 피할 점 | 원클릭 Boost가 체감 효과를 과장한다는 비판 [검색]. 대부분 기존 Windows 기능(저장소 센스 등)을 묶은 것으로 "convenience, not magic"이라는 평 [검색]. 자세한 분석은 [ux-benchmark-optimizers.md](./ux-benchmark-optimizers.md) 2.1절 |

출처(확인일 2026-12-10)
- https://www.minitool.com/news/is-microsoft-pc-manager-worth-using.html [확인]
- https://pcmanager.microsoft.com [확인 — RO-14에서 확인]

### 3.6 WinUI 3 Gallery (오픈소스)

| 항목 | 내용 |
|---|---|
| 레이아웃 | `MicaBackdrop`, WinUI `TitleBar`가 뒤로 가기·패널 토글·검색 AutoSuggestBox(MaxWidth 580, Ctrl+F)를 담당, NavigationView는 `NavigationViewItemHeader`('Controls')로 구역을 나눔 [확인]. 설정 페이지: 제목 `TitleTextBlockStyle` Margin `36,24,36,0`, ScrollView Padding `36,0,36,0`, **MaxWidth 1064**, 카드 간격 4, 섹션 헤더 BodyStrong Margin `1,30,0,6`, SettingsCard(App theme E790, Navigation style F594)·SettingsExpander(Sound, About) [확인]. 컨트롤 페이지 헤더: Title 스타일, API 상속 관계를 **BreadcrumbBar**로 표시하는 플라이아웃, Documentation·Source 드롭다운, 오른쪽에 테마 전환·링크 복사·즐겨찾기 [확인]. 예제 카드(ControlExample): 헤더 BodyStrong, 예제 영역 Padding 12·모서리 `8,8,0,0`, 오른쪽 옵션 패널 Padding 16·왼쪽 테두리, 아래 코드 Expander(`CardBackgroundFillColorSecondaryBrush`, 모서리 `0,0,8,8`) — 세 부분이 한 카드처럼 이어진다 [확인] |
| 아이콘 | 탐색 항목은 **단색** FontIcon(E8F1, EB3C, E776, E8A9) [확인] |
| 여백·밀도 | 좌우 36, 카드 간격 4, 내부 간격 4/8/12 [확인] |
| 강조색 | 선택 표시·토글·기본 버튼 [추정] |
| 잘한 점 | Microsoft가 직접 만든 '정답 예시'. 한 카드 안에서 예제·옵션·코드를 위아래 모서리 반경으로 이어 붙이는 방식 |
| 피할 점 | 갤러리 성격상 홈의 히어로 이미지·타일이 화려하다. 유틸리티 앱의 홈에는 맞지 않는다 [추정] |

출처(확인일 2026-12-10)
- https://github.com/microsoft/WinUI-Gallery/blob/main/WinUIGallery/MainWindow.xaml [확인]
- https://github.com/microsoft/WinUI-Gallery/blob/main/WinUIGallery/Pages/SettingsPage.xaml [확인]
- https://github.com/microsoft/WinUI-Gallery/tree/main/WinUIGallery (Controls/PageHeader.xaml, ControlExample.xaml) [확인]

### 3.7 Windows 보안

| 항목 | 내용 |
|---|---|
| 레이아웃 | 홈 '한눈에 보는 보안'에 보호 영역별 타일 8개(바이러스 및 위협 방지, 계정 보호, 방화벽 및 네트워크 보호, 앱 및 브라우저 컨트롤, 장치 보안, 장치 성능 및 상태, 가족 옵션, 보호 기록) [확인]. 2026년 10월 Insider 리프레시(1000.29680.0.1000)에서 "layouts, navigation, controls, typography, colors, and spacing"을 Windows 11 스타일로 맞추고 상태 표시기·대화 상자를 갱신, 구조는 유지 [확인] |
| 상태 표시 | **초록 체크**(조치 불필요) / **노랑 느낌표**(권장 사항 있음) / **빨강 X**(즉시 조치 필요) [확인]. 같은 3단계를 보안 부팅 인증서 상태(2026-03)에도 텍스트 설명과 함께 쓴다 [확인]. 색과 모양(체크·!·X)을 함께 써서 색약 지침을 지킨다 |
| 아이콘 | 타일마다 단색 큰 아이콘 + 상태 배지 겹침 [추정] |
| 재질 | 근거 약함 [검색/추정] |
| 잘한 점 | 영역별 상태를 한눈에, 색+모양+문장의 3중 표기 |
| 피할 점 | 리프레시 전 Windows 10 시절 레이아웃이 남아 OS와 동떨어졌다는 비판 |

출처(확인일 2026-12-10)
- https://support.microsoft.com/windows/security/windows-security/windows-security-app-overview [확인]
- https://support.microsoft.com/en-us/servicing/os/secure-boot/2026/03/secure-boot-certificate-update-status-in-the-windows-security-app [확인]
- https://pureinfotech.com/windows-11-security-app-new-ui/ [확인]

### 3.8 비교표

| 항목 | 설정 | 작업 관리자 | PowerToys | Dev Home(종료) | PC Manager | WinUI Gallery | Windows 보안 |
|---|---|---|---|---|---|---|---|
| 탐색 | 왼쪽 고정 | 왼쪽(햄버거) | 왼쪽(범주 중첩) | 왼쪽 | 왼쪽 5개 | 왼쪽(구역 헤더) | 왼쪽 |
| 페이지 헤더 | 브레드크럼 제목 | 페이지 제목 + 명령 바 | 제목 + 히어로 이미지 + 설명·링크 | BreadcrumbBar | 확인 못 함 | 제목 + 문서·소스 링크 | 페이지 제목 |
| 본문 | SettingsCard 행 | 표(목록) | SettingsGroup + Card/Expander | 클릭 카드 | 타일 + 큰 버튼 | Card/Expander, 예제 카드 | 영역 타일 |
| 카드 간격 | 공개 안 됨(4 추정) | — | **2** | 리소스로 지정 | 확인 못 함 | **4** | 확인 못 함 |
| 페이지 최대 폭 | 공개 안 됨 | 창 전체 | 1000 | 리소스로 지정 | 고정 창 | 1064 | 확인 못 함 |
| 검색 위치 | 탐색 창 위 | **제목 표시줄** | **제목 표시줄** | — | — | **제목 표시줄** | — |
| 아이콘 | 탐색 컬러 / 본문 단색 | 단색 + 상태 아이콘 | 탐색 컬러 PNG / 본문 단색 | 단색 글리프 | 확인 못 함 | 모두 단색 | 단색 + 상태 배지 |
| 강조색 범위 | 토글·버튼·선택 | + 히트맵 | 토글·버튼·선택 | — | 주 버튼 | 토글·버튼·선택 | 상태색은 별도(초록·노랑·빨강) |
| InfoBar | 사용[추정] | — | GPO 잠금 안내 | — | — | 데모 | 상태 배너[추정] |
| Mica | O | O | O | O[추정] | 확인 못 함 | O | 근거 약함 |

### 3.9 정리: 1st-party 앱에서 확인된 공통 패턴
1. **셸**: Mica 기본 레이어(한 번만) + 사용자 지정 제목 표시줄 + 왼쪽 NavigationView. 검색이 필요하면 제목 표시줄에 둔다. 설정은 탐색 창 맨 아래.
2. **페이지**: 최대 폭 1000~1064, 제목 `Title`(28), 섹션 헤더 `BodyStrong`(14 Semibold) 위 여백 30~32, 카드 간격 2~4, 카드 Padding 16, MinHeight 68.
3. **아이콘**: 본문은 단색 Segoe Fluent 글리프 16~20. 컬러 아이콘은 최상위 탐색·모듈 식별에만.
4. **강조색**: 기본 버튼·토글·선택 표시에만. 상태색(초록·노랑·빨강)은 강조색과 별개이고 항상 모양·문장과 함께 쓴다.
5. **안내**: 잠금·정책·지속 상태는 InfoBar, 즉시 판단이 필요한 것만 대화 상자.
6. **피할 것**: 홍보 카드, 과장된 원클릭 버튼, 새 셸에 옛 화면 섞기, Expander 2단계 이상 중첩, 화려한 히어로 이미지(유틸리티 홈).

---

## 4. Fluent 공식 가이드 요약 (WPF .NET 10 Fluent 테마 구현 가능성)

### 4.1 기술 전제와 판정 기준
- 우리 UI는 **WPF .NET 10 + 내장 Fluent 테마(`ThemeMode`, `Fluent.xaml`)**다([tech-stack.md](../design/tech-stack.md)). 판정은 '내장 테마와 표준 WPF 컨트롤만으로' 기준이다.
  - **가능**: 내장 테마·표준 WPF로 그대로 구현된다.
  - **대체 필요**: 직접 만든 스타일·템플릿, 또는 외부 라이브러리(WPF UI, iNKORE UI.WPF.Modern)가 있어야 한다.
  - **불가**: WPF 구조상 같은 동작을 만들 수 없다. 비슷한 결과로 타협해야 한다.
- 내장 Fluent 테마의 현재 상태 [확인]
  - .NET 9에서 도입. Light/Dark/System, 시스템 강조색 지원. `ThemeMode`를 코드에서 설정하면 실험 경고 **WPF0001**이 난다(API 문서: "This property is experimental and may be removed in future versions.").
  - .NET 10 새 기능 문서: "Fluent UI style support is still in progress." DatePicker, GridSplitter, GridView, GroupBox, Hyperlink, Label, NavigationWindow, RichTextBox, TextBox 스타일 추가, Expander 애니메이션·고대비 충돌·RTL 수정.
  - dotnet/wpf 개발자 문서: "Fluent theme is still in experimental mode and there can be some breaking changes." 고대비 테마가 켜지면 Fluent HC가 자동 적용되고, 강조색 변경을 실시간으로 따른다.
  - 스타일이 있는 컨트롤: Button(+`AccentButtonStyle`), CheckBox, ComboBox, ContextMenu, DataGrid, DatePicker, Expander, GridView, GroupBox, ListBox, ListView, Menu, PasswordBox, ProgressBar, RadioButton, ScrollBar, Slider, StatusBar, TabControl, TextBlock, TextBox, ToggleButton, ToolBar, ToolTip, TreeView, Window 등. **ToggleSwitch·ProgressRing은 브러시 키만 있고 컨트롤·스타일이 없다.** 리소스 사전은 WPF UI 프로젝트에서 왔다.
  - 열린 이슈 예: #9562(DataGrid 스타일 불일치), #10986(DataGrid 머리글 스타일 손실), #11054(키보드 포커스 표시 퇴행), #11777(편집 가능 ComboBox 키보드 트랩), #11798(애니메이션 끄기 설정 무시), #12153(최대화 시 제목 표시줄이 클라이언트 영역을 가림).
- 출처(확인일 2026-12-10): https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net90 [확인], https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net100 [확인], https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.thememode [확인], https://github.com/dotnet/wpf/blob/main/Documentation/docs/using-fluent.md [확인], https://github.com/dotnet/wpf/tree/main/src/Microsoft.DotNet.Wpf/src/Themes/PresentationFramework.Fluent [확인], https://github.com/dotnet/wpf/issues [확인]

### 4.2 Microsoft Learn 가이드 요약

| # | 주제 | 가이드 핵심 | 출처(확인일 2026-12-10) |
|---|---|---|---|
| G1 | 4epx 격자 | "The sizes, margins, and positions of UI elements should always be in multiples of 4 epx." 텍스트는 예외 | https://learn.microsoft.com/en-us/windows/apps/design/layout/screen-sizes-and-breakpoints-for-responsive-design [확인] |
| G2 | 중단점 | Small ≤640, Medium 641–1007, Large ≥1008. 화면이 아니라 창 폭 기준 | 같은 페이지 [확인] |
| G3 | 간격 | 버튼↔버튼 8, 컨트롤↔헤더 8, 컨트롤↔레이블 12, 카드↔카드 12, 가장자리↔텍스트 16, Expander 안 들여쓰기 48 | https://learn.microsoft.com/en-us/windows/apps/design/basics/content-basics [확인] |
| G4 | 모서리 | 창·플라이아웃·대화 상자 8, 페이지 안 컨트롤 4, 막대형(ProgressBar 등) 4, 맞닿는 가장자리·스냅/최대화 창 0. `ControlCornerRadius` 4, `OverlayCornerRadius` 8 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry [확인] |
| G5 | 타이포 | Segoe UI Variable. Caption 12/16, Body 14/20, Body Strong 14/20 Semibold, Body Large 18/24, Subtitle 20/28, Title 28/36, Title Large 40/52, Display 68/92. 본문 Regular, 제목 Semibold, 왼쪽 정렬, 문장형 대소문자, 줄당 50–60자. **한국어 UI 글꼴은 맑은 고딕** | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography [확인] |
| G6 | 색 | 라이트/다크 두 모드. 어두운 면 = 덜 중요, 밝은 면 = 더 중요. 강조색은 "used sparingly", 상호 작용 상태 표시에 쓰고 상호 작용 신호는 한 색으로. 빨강/초록만으로 구분 금지 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/color [확인] |
| G7 | 재질 | Mica = 창 기본 레이어(불투명, 배경 화면 색조, 활성/비활성 표시). Acrylic = 일시적 표면(플라이아웃·컨텍스트 메뉴)에만. Smoke = 모달 뒤를 어둡게. Mica는 투명 효과 꺼짐·배터리 절약·비활성 창·22000 미만에서 단색으로 대체. 배경 재질을 UI 요소에 적용하거나 두 번 적용하지 말 것 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/materials [확인], https://learn.microsoft.com/en-us/windows/apps/design/style/mica [확인] |
| G8 | 레이어·높이 | 기본 레이어(메뉴·명령·탐색) + 콘텐츠 레이어(연속 또는 카드). 높이 값: 창·대화 상자 128, 플라이아웃 32, 툴팁 16, 카드 8, 컨트롤 2, 레이어 1. 모두 1px 테두리 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering [확인] |
| G9 | 아이콘 | Segoe Fluent Icons(Windows 11 기본 포함, Windows 10은 별도 다운로드, MDL2 Assets 대체). 권장 크기 16·20·24·32·40·48·64. 1epx 단선. 수정자 아이콘은 아래 사분면에 겹침. 예: Settings E713, Delete E74D, Refresh E72C, Search E721, Info E946, Warning E7BA, Error E783, Folder E8B7 | https://learn.microsoft.com/en-us/windows/apps/design/iconography/segoe-fluent-icons-font [확인], https://learn.microsoft.com/en-us/windows/apps/design/iconography/ [확인] |
| G10 | InfoBar | 레이아웃 공간을 차지하는 인라인·지속 상태 메시지. 심각도 Error/Warning/Success/Informational. 색·아이콘만으로 전달하지 말고 문장 포함. 반복 표시/숨김(깜박임) 금지. 막는 메시지는 ContentDialog, 맥락 정보는 Flyout | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/infobar [확인] |
| G11 | BreadcrumbBar | 꺾쇠로 구분, 공간이 부족하면 왼쪽부터 줄임표로 접음, 2단계뿐이면 쓰지 말 것, 마지막(현재) 항목은 이동하지 않음 | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/breadcrumbbar [확인] |
| G12 | NavigationView | 범주 5–10개는 왼쪽 모드. 자동 모드: ≥1008 Left, 641–1007 LeftCompact, ≤640 LeftMinimal. 설정은 맨 아래, 콘텐츠 여백 24(Minimal 12) | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/navigationview [확인] |
| G13 | TreeView | 접힘 →, 펼침 ↓ 꺾쇠. 계층이 중요할 때만, 아니면 목록. 다중 선택 시 체크박스·하위 연쇄·부분 선택 상태. 지연 로드 | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/tree-view [확인] |
| G14 | 앱 설정 | 탐색 창 맨 아래에서 진입, 한 열·스크롤, 최대 폭 약 1000–1100, 섹션 헤더 BodyStrong, SettingsCard/SettingsExpander, Expander 중첩 1단계까지, 즉시 반영(저장 버튼 없음), 적용 안 되는 설정은 숨기지 말고 비활성 + 이유, 테마는 '라이트/다크/시스템 설정 사용' ComboBox, 맨 아래 About | https://learn.microsoft.com/en-us/windows/apps/design/app-settings/guidelines-for-app-settings [확인] |
| G15 | Fluent 2 공통 | 기본 단위 4px, 간격 토큰 0·2·4·6·8·10·12·16·20·24·28·32·36·40·48·52·56. Fluent 2 웹 중단점(320/480/640/1024/1366/1920)은 Windows 앱에 쓰지 않는다 | https://fluent2.microsoft.design/layout [확인] |

### 4.3 항목별 WPF .NET 10 Fluent 테마 구현 가능성

| # | 가이드 항목 | 판정 | 근거·대안 |
|---|---|---|---|
| G1 | 4epx 격자·간격 값 | **가능** | WPF 단위(DIP, 1/96인치)는 epx와 같이 동작한다. `Thickness`·`Double` 리소스로 간격 토큰(4/8/12/16/24/32/48)을 정의해 쓴다 [추정] |
| G2 | 창 폭 중단점 | **대체 필요** | WPF에는 `AdaptiveTrigger`/`VisualStateManager` 창 폭 트리거가 없다. `SizeChanged` 처리기나 폭 변환기 + DataTrigger로 구현 [추정] |
| G3 | 간격 체계 | **가능** | G1과 같다. 카드 간격은 `StackPanel`에 Margin(.NET에는 `Spacing` 속성 없음 [추정])으로 준다 |
| G4 | 모서리 4/8/0 | **가능** | 내장 `ControlCornerRadius` 4, `OverlayCornerRadius` 8, `PopupCornerRadius` 8 [확인]. 스냅·최대화 시 창 모서리는 OS가 처리 [추정] |
| G5-a | 타입 램프 크기 | **가능** | 내장 `CaptionTextBlockStyle` 12, `BodyTextBlockStyle` 14, `BodyStrongTextBlockStyle` 14 SemiBold, `SubtitleTextBlockStyle` 20, `TitleTextBlockStyle` 28, `TitleLargeTextBlockStyle` 40, `DisplayTextBlockStyle` 68 [확인] |
| G5-b | 줄 높이·Body Large 18 | **대체 필요** | 내장 스타일에 `LineHeight`가 없고 Body Large가 없다 [확인]. 직접 스타일 추가 |
| G5-c | Segoe UI Variable·맑은 고딕 | **대체 필요** | 내장 테마가 `FontFamily`를 지정하지 않는다 [추정]. `"Segoe UI Variable Text, Segoe UI, Malgun Gothic"` 같은 대체 목록을 직접 지정 |
| G5-d | 가변 글꼴 광학 크기 자동 조정 | **불가** | WPF 텍스트 스택은 가변 글꼴 축(opsz)을 자동으로 조정하지 않는다 [추정]. 이름 있는 인스턴스('Segoe UI Variable Display/Text/Small')를 크기별로 지정해 타협 |
| G6-a | 라이트/다크/시스템 | **가능** | `ThemeMode`. 코드에서 설정 시 WPF0001 경고 억제 필요 [확인] |
| G6-b | 시스템 강조색 | **가능** | `SystemColors.AccentColor`·Light1–3·Dark1–3, `AccentFillColor*` 브러시, 실시간 반영 [확인] |
| G6-c | 고대비 | **가능** | Fluent HC 자동 적용 [확인]. 열린 버그가 있어 실기 검사 필요 |
| G6-d | 중립 레이어·카드 브러시 | **가능** | `LayerFillColorDefaultBrush`, `CardBackgroundFillColorDefaultBrush`, `CardStrokeColorDefaultBrush` 등 존재 [확인]. 카드 자체는 `Border`로 조합 |
| G7-a | Mica(창 기본 레이어) | **가능** (Windows 11) | Fluent 테마가 켜지면 DWM으로 Mica를 자동 적용, Windows 10·고대비에서는 단색 대체 [확인] |
| G7-b | Mica Alt·Acrylic 선택 | **대체 필요** | 배경 종류를 고르는 API가 없다 [확인]. `DwmSetWindowAttribute` 직접 호출 또는 WPF UI `FluentWindow` |
| G7-c | 제목 표시줄까지 Mica 확장(사용자 지정 제목 표시줄) | **대체 필요** | 내장 지원 없음, 이슈 #12153 열림 [확인]. `WindowChrome` 또는 WPF UI `TitleBar` |
| G7-d | 앱 내부 Acrylic(뒤 콘텐츠 흐림) | **불가** | WPF에는 백드롭 브러시가 없어 앱 안 요소 뒤를 실시간 흐리게 할 수 없다 [추정]. 플라이아웃은 불투명 `Popup` 배경으로 타협(G7 가이드상 플라이아웃 전용이라 영향 작음) |
| G7-e | Smoke(모달 뒤 어둡게) | **대체 필요** | 반투명 검정 오버레이를 직접 둔다 [추정] |
| G8 | 높이(그림자) 값 | **대체 필요** | `ThemeShadow` 대응이 없다. `DropShadowEffect`로 근사하되 성능 비용이 있어 플라이아웃·대화 상자에만 [추정]. 카드는 그림자 없이 1px 테두리로 충분 |
| G9-a | Segoe Fluent Icons | **가능** | 내장 `SymbolThemeFontFamily` = "Segoe Fluent Icons, Segoe MDL2 Assets"로 Windows 10에서 MDL2로 대체 [확인]. 새 글리프는 MDL2에 없을 수 있어 사용 글리프 목록을 양쪽에서 확인 [추정] |
| G9-b | 아이콘 크기 16/20/24/32 | **가능** | `TextBlock`의 `FontSize`로 지정(WPF에는 `FontIcon` 컨트롤이 없음) [추정] |
| G10 | InfoBar | **대체 필요** | WPF에 없다. 직접 템플릿(`Border` + 심각도 브러시 + 아이콘 + 문장 + 동작 버튼) 또는 WPF UI·iNKORE `InfoBar` [확인] |
| G11 | BreadcrumbBar | **대체 필요** | WPF에 없다. `ItemsControl` + 꺾쇠 구분자 + 넘침 메뉴 또는 WPF UI `BreadcrumbBar` [확인] |
| G12 | NavigationView(왼쪽·축소·최소 모드) | **대체 필요** | WPF에 없다. `ListBox` 기반 사용자 지정 창 또는 WPF UI `NavigationView` [확인] |
| G13-a | TreeView(꺾쇠·아이콘·지연 로드) | **가능** | 내장 Fluent 스타일 있음, .NET 10에서 RTL 수정 [확인]. 지연 로드는 `Expanded` 이벤트 + 자리 표시 자식 [추정] |
| G13-b | TreeView 다중 선택·3상태 체크 | **대체 필요** | WPF TreeView는 단일 선택만 지원. `CheckBox` 항목 템플릿 + 3상태 ViewModel [추정] |
| G13-c | 표(DataGrid/ListView+GridView) | **가능** (주의) | 스타일 있음(GridView는 .NET 10 추가) [확인]. DataGrid 스타일 이슈(#9562, #10986)가 있어 ListView+GridView를 우선 검토 [추정] |
| G14-a | SettingsCard/SettingsExpander | **대체 필요** | Toolkit 컨트롤은 WinUI 전용. 직접 `Border`(Padding 16, MinHeight 68, 카드 브러시) + Fluent `Expander` 재스타일, 또는 iNKORE `SettingsCard`, WPF UI `CardControl`/`CardExpander` [확인] |
| G14-b | 설정 페이지 구성(한 열, 최대 폭, BodyStrong 헤더, 즉시 반영, 테마 ComboBox, About) | **가능** | 카드 대체(G14-a)만 있으면 표준 컨트롤로 모두 가능 [추정] |
| G14-c | ToggleSwitch | **대체 필요** | 브러시 키만 있다 [확인]. `ToggleButton` 재템플릿 또는 WPF UI |
| — | ProgressRing | **대체 필요** | 브러시 키만 있다 [확인]. `ProgressBar`(가로 막대, 스타일 있음)로 대신하거나 원호 애니메이션 직접 구현 |
| — | NumberBox, TeachingTip, ContentDialog | **대체 필요** | WPF에 없다. NumberBox·ContentDialog는 WPF UI, TeachingTip은 iNKORE 또는 `Popup` 직접 구현 [확인] |
| G15 | Fluent 2 간격 토큰 | **가능** | 리소스로 정의(G1과 같음) [추정] |

**정리**
- 기반(모서리, 타입 크기, 색 브러시, 강조색, 라이트/다크/고대비, Windows 11 Mica, 아이콘 글꼴)은 내장 테마로 **가능**하다.
- 1st-party 앱이 실제로 쓰는 **구조 컨트롤(NavigationView, SettingsCard/Expander, InfoBar, BreadcrumbBar, ToggleSwitch)은 모두 '대체 필요'**다. 직접 템플릿을 만들지, WPF UI를 넣을지는 의존성 결정이므로 RO-13 재구성과 tech-stack.md 갱신에서 정한다. 외부 라이브러리와 내장 테마를 섞으면 리소스 키가 충돌할 수 있다 [추정 — 미검증].
- **불가** 항목(가변 글꼴 광학 크기 자동, 앱 내부 Acrylic)은 시각 차이가 작아 설계에 영향이 거의 없다.
- 내장 테마가 아직 실험 상태이므로, 포커스 표시(#11054)·ComboBox 키보드 트랩(#11777)·애니메이션 끄기 무시(#11798)는 WCAG 2.2 AA(2.4.7 포커스 표시, 2.1.2 키보드 트랩 없음, 2.3.3 애니메이션)와 직접 관련된다. 0주차 PoC에서 확인 항목에 넣는다.

---

## 5. 대용량 파일 탐색(S-15)과 공간 정리(S-07)에 대한 시사점

현재 설계([ui-ux.md](../design/ui-ux.md) S-07·S-15)와 P1~P7, C1~C12, 금지 표현, WCAG 2.2 AA를 유지한다는 전제다. 아래는 RO-13 재구성 때 반영할 후보이며 근거 절을 함께 적는다.

### 5.1 S-15 대용량 파일 탐색

| # | 시사점 | 근거 | 현재 설계와의 차이 |
|---|---|---|---|
| L1 | **표를 주 작업 공간으로, 트리맵을 보조 창으로.** 기본 보기를 '표'로 두고, 트리맵은 표 위나 옆에 접을 수 있는 창으로 둔다. `[트리맵]/[표]` 전환이 아니라 두 보기를 함께 띄우고 트리맵만 끌 수 있게 한다 | 2.1·2.2·2.3(Windows 도구 3종 모두 표 중심), 2.4·2.6(표 없는 도구의 혼잡 평·접근성 약점) | 현재는 전환 방식이고 트리맵이 먼저다 |
| L2 | **표↔트리맵 양방향 선택 연동.** 표에서 행을 고르면 트리맵 타일에 포커스 테두리, 트리맵 타일을 고르면 표가 그 행으로 스크롤. 트리맵은 마우스 보조 수단이고 키보드·스크린 리더는 표만으로 모든 작업이 가능해야 한다 | 2.1(양방향 연동), 2.2("Selecting an item in one view updates the others"), 2.5(키보드로 목록 탐색) | 연동 규칙이 없다 |
| L3 | **삭제를 '담기 → 검토 → 휴지통' 2단계로.** 행 체크 = 하단 '정리 목록'에 담기. 정리 목록을 펼쳐 항목·합계를 확인하고 뺄 수 있다. 실행 전까지 파일은 그대로임을 문장으로 알린다. 실행은 **휴지통으로만**(영구 삭제 없음 유지) | 2.5(Collector, "files remain intact until you click Delete"), 2.2(휴지통 기본), 2.9-4 | 현재 하단 동작 바에 개수·합계만 있다. 검토 목록이 없다 |
| L4 | **보호 경로는 담기 자체를 거부.** `C:\Windows`, `Program Files`, `ProgramData`, 사용자 프로필 루트 같은 경로는 체크박스를 비활성으로 두고 이유를 한 줄로 적는다(C 규칙의 '비활성 + 사유'). 앱이 관리하는 데이터(게임 라이브러리, 휴대폰 백업 등)는 '그 앱에서 정리하세요' + 앱 열기 링크 | 2.5(보호 경로 거부, 앱 데이터는 그 앱에서), 2.2(What Not to Delete — 더 안전한 대안 먼저) | 보호 경로 규칙이 화면에 없다 |
| L5 | **색은 한 가지 의미(파일 형식 그룹)만, 범례 = 형식 필터.** 트리맵 색을 6~8개 형식 그룹(동영상·사진·음악·문서·압축·설치 파일·기타)으로 고정하고, 범례 목록을 클릭하면 그 형식만 거르는 필터로 쓴다. 색만으로 구분하지 않도록 범례·툴팁·표에 형식 이름을 항상 함께 적는다. 기본 팔레트는 채도 낮은 계열(WinDirStat 'Calm' 참고), 고대비 모드에서는 시스템 색 | 2.2(확장자 목록 = 범례, Calm·High Contrast 프리셋), 2.1(Color Blind 프리셋), 2.6(의미 있을 때만 범례), 4.2 G6(빨강/초록 단독 구분 금지) | 현재 색 규칙이 없다 |
| L6 | **삭제 후 즉시 반영과 확보량 표시.** 휴지통으로 보낸 행은 취소선 후 목록에서 빠지고 합계가 다시 계산된다. 상단에 '이번에 휴지통으로 보낸 크기 9.0GB · 휴지통을 비우기 전까지 디스크 공간은 늘지 않습니다' 같은 정직한 문장 | 2.1(취소선·합계 재계산), 2.6(Freed space), 2.5(공간이 바로 늘지 않는 이유 설명) | 결과 표시가 없다 |
| L7 | **트리맵 탐색은 단계 확대 + 브레드크럼.** 타일 더블클릭(또는 Enter)으로 그 폴더로 들어가고, 트리맵 위에 경로 브레드크럼(`C: › Users › jiyeon › Videos`)을 둬 위로 돌아간다. 작은 항목은 '기타 N개'로 묶는다 | 2.1(`..`·루트 복귀), 2.3('Other' 묶음·Level of detail), 2.5('smaller objects'), 4.2 G11 | 현재 트리맵이 한 단계뿐이다 |
| L8 | **표 안에서도 크기를 막대로 비교.** 크기 열 셀 배경에 전체 대비 비율 막대를 옅게 넣는다(숫자는 항상 함께). 정렬은 열 머리글, 내보내기(CSV)는 보조 메뉴 | 2.2(Size Proportion 막대), 2.3(트리 행 배경 막대), 2.1·2.2(CSV) | 표에 크기 비교 수단이 없다 |
| L9 | **알 수 없는 공간을 숨기지 않는다.** 접근할 수 없는 폴더, 온라인 전용(☁) 파일, 시스템 예약 공간을 '표시되지 않은 공간' 가상 행으로 두고 이유를 설명한다(현재의 '건너뛴 폴더 2개' 문장을 확장) | 2.2(`<Unknown>` 설명), 2.5(hidden space) | 건너뛴 폴더 수만 있다 |

### 5.2 S-07 정리 모듈별 상세 (공간 정리)

| # | 시사점 | 근거 | 현재 설계와의 차이 |
|---|---|---|---|
| J1 | **상단 탭 대신 Windows 설정의 '정리 권장 사항'처럼 범주 목록 + SettingsExpander.** 임시 파일·업데이트 캐시·휴지통·브라우저를 한 열의 Expander 카드로 두고, 접힌 상태 머리글에 '이름 · 예상 크기 · 체크박스', 펼치면 하위 항목과 '지우는 것/지우지 않는 것'을 보여 준다. 사용자는 한 화면에서 전체 합계를 본다 | 2.7(OS 정리 권장 사항의 범주별 체크 목록), 3.0·3.3(SettingsExpander, 카드 간격 2~4), 4.2 G14(Expander 중첩 1단계) | 현재 탭 방식이라 모듈 간 합계를 한 번에 보기 어렵다 |
| J2 | **카드 수치는 1st-party 값 그대로.** 카드 Padding 16, MinHeight 68, 카드 간격 4, 오른쪽 크기·컨트롤 열 최소 폭 240(PowerToys)으로 맞춰 행마다 숫자가 같은 열에 오게 한다. 페이지 최대 폭 1000, 섹션 헤더 BodyStrong. 그림자·그라디언트 없이 1px 카드 테두리만 | 3.0, 3.3(`SettingActionControlMinWidth` 240), 3.6(MaxWidth 1064), 4.2 G3·G8·G14 | 현재 수치 기준이 없다 |
| J3 | **'지우지 않는 것'은 2열 박스 대신 펼친 카드 안의 짧은 문장 + 더 안전한 대안 링크.** 브라우저 쿠키 → '브라우저 기록 삭제 화면 열기', 앱 데이터 → '설정 > 앱 열기'처럼 WinDirStat의 'What Not to Delete'식으로 대안을 먼저 보여 준다 | 2.2(What Not to Delete), 2.5(앱 데이터는 그 앱에서) | 현재 2열 박스가 매 모듈 상단에 있어 문구 밀도가 높다 |
| J4 | **비활성 사유는 InfoBar 하나로.** 재부팅 대기·브라우저 실행 중·관리자 정책으로 잠김 같은 지속 상태는 해당 카드 안 또는 페이지 상단의 InfoBar(Informational/Warning, 닫기 가능 여부 구분)로 보여 준다. 깜박이며 나타났다 사라지지 않게 하고, 색과 아이콘만으로 전달하지 않는다 | 3.3(GPO 잠금 InfoBar), 4.2 G10, 3.7(색+모양+문장) | 현재 비활성 문장이 행마다 다른 형태다 |
| J5 | **위험도 표시는 Windows 보안식 3단계 모양 + 문장.** '낮음/확인 필요/되돌릴 수 없음'을 색 배지가 아니라 단색 Segoe Fluent 아이콘(예: E946 정보, E7BA 경고) + 텍스트로 표기하고, 빨강은 '되돌릴 수 없음'에만 쓴다(과장 경고 금지 유지) | 3.7(체크·!·X + 문장), 4.2 G6·G9, RO-15 2.1(임계에서만 빨강) | 현재 위험도·권한·배지가 기호로 섞여 있다 |
| J6 | **확인 단계는 작업 성격별로만.** 휴지통 비우기(되돌릴 수 없음)처럼 복구가 안 되는 작업만 S-05 확인 화면을 거치고, 휴지통으로 가는 작업은 실행 후 결과 InfoBar(Success) + '휴지통 열기'로 충분하게 한다. 확인 창 남발은 확인 피로를 만든다 | 2.2(작업별 확인 창 설정), 2.6(위험 기능 기본 꺼짐), 4.2 G10(Success는 장기 작업 완료) | 현재 모든 적용 경로가 S-05를 거친다(C2와의 관계는 RO-13에서 판단) |
| J7 | **스캔 결과는 표 숫자로, 장식 없이.** 모듈 머리글의 예상 크기는 오른쪽 정렬·같은 단위(MB/GB, 소수 1자리)로 쓰고, 합계는 하단 동작 바에만 크게(Subtitle 20) 둔다. 원형 게이지·점수·일러스트는 쓰지 않는다 | 3.9-2·4, 2.8(디스크 도구는 모두 숫자 + 표), RO-14 결과 표현 | 현재 크기 표기 규칙이 없다 |

### 5.3 S-07·S-15 공통 시각 규칙 후보 (RO-13 검토용)
- 아이콘은 단색 Segoe Fluent Icons 16(표·목록)·20(카드 머리글)만. 컬러 아이콘·일러스트·이모지는 쓰지 않는다(3.9-3).
- 강조색은 주 버튼(`AccentButtonStyle`)·체크박스·선택 표시에만. 트리맵 색은 강조색과 별도 팔레트(5.1 L5).
- 페이지 헤더는 제목(Title 28) + 한 줄 설명(Body, 보조 색)만. PowerToys식 히어로 이미지는 쓰지 않는다(3.3 피할 점, 3.6 피할 점).
- 상태·안내는 InfoBar, 되돌릴 수 없는 작업만 대화 상자(4.2 G10).
- 모든 수치는 4의 배수 간격(4.2 G1·G3).

---

## 6. 출처 목록

모든 출처의 확인일은 **2026-12-10**이다. 근거 수준은 본문 각 절의 표기를 따른다.

### 6.1 디스크 분석 도구
| 대상 | URL | 수준 |
|---|---|---|
| WizTree | https://diskanalyzer.com/guide | 확인 |
| WizTree | https://diskanalyzer.com/about | 확인 |
| WizTree | https://diskanalyzer.com/whats-new | 확인 |
| WizTree | https://diskanalyzer.com/faq | 확인 |
| WinDirStat | https://windirstat.net/ | 확인 |
| WinDirStat | https://github.com/windirstat/windirstat/wiki/Getting-Started | 확인 |
| WinDirStat | https://github.com/windirstat/windirstat/wiki/Reading-Results | 확인 |
| WinDirStat | https://github.com/windirstat/windirstat/wiki/Cleaning-Up | 확인 |
| WinDirStat | https://github.com/windirstat/windirstat/wiki/Settings | 확인 |
| WinDirStat | https://github.com/windirstat/windirstat/wiki/Search-Filters-and-Duplicates | 확인 |
| TreeSize | https://manuals.jam-software.com/treesize/EN/top-files.html | 확인 |
| TreeSize | https://manuals.jam-software.com/treesize/EN/charts.html | 확인 |
| TreeSize | https://manuals.jam-software.com/treesize/EN/extensions.html | 확인 |
| TreeSize | https://manuals.jam-software.com/treesize/EN/details.html | 확인 |
| TreeSize | https://www.jam-software.com/treesize/details-view.shtml | 확인 |
| TreeSize | https://www.jam-software.com/treesize_free | 검색 |
| TreeSize | https://knowledgebase.jam-software.com/6389 | 검색(접근 실패) |
| SpaceSniffer | https://community.chocolatey.org/packages/spacesniffer | 확인 |
| SpaceSniffer | https://www.fosshub.com/SpaceSniffer.html | 확인 |
| SpaceSniffer | https://en.wikipedia.org/wiki/SpaceSniffer | 확인 |
| SpaceSniffer | http://www.uderzo.it/main_products/space_sniffer/ | 접근 실패 |
| DaisyDisk | https://daisydiskapp.com/guide/4/en/UnderstandingSunburst/ | 확인 |
| DaisyDisk | https://daisydiskapp.com/guide/4/en/DeletingFiles/ | 확인 |
| DaisyDisk | https://daisydiskapp.com/guide/4/en/WhatToDelete/ | 확인 |
| DaisyDisk | https://daisydiskapp.com/guide/4/en/Undelete/ | 확인 |
| DaisyDisk | https://daisydiskapp.com/guide/4/en/Previewing/ | 확인 |
| DaisyDisk | https://daisydiskapp.com/guide/4/en/LocatingSpaceWasters/ | 확인 |
| DaisyDisk | https://daisydiskapp.com/guide/4/en/Hotkeys/ | 확인 |
| GrandPerspective | https://grandperspectiv.sourceforge.net/ | 확인 |
| GrandPerspective | https://grandperspectiv.sourceforge.net/HelpDocumentation/NavigatingViews.html | 확인 |
| GrandPerspective | https://grandperspectiv.sourceforge.net/HelpDocumentation/ViewDisplayPanel.html | 확인 |
| GrandPerspective | https://grandperspectiv.sourceforge.net/HelpDocumentation/Preferences.html | 확인 |
| GrandPerspective | https://grandperspectiv.sourceforge.net/HelpDocumentation/ViewInfoPanel.html | 확인 |
| GrandPerspective | https://grandperspectiv.sourceforge.net/HelpDocumentation/MasksAndFilters.html | 확인 |
| Windows 정리 권장 사항 | https://pureinfotech.com/free-up-space-cleanup-recommendations-windows-11/ | 검색 |
| Windows 정리 권장 사항 | https://support.microsoft.com/help/4027321 | 검색 |

### 6.2 Windows 1st-party 앱
| 대상 | URL | 수준 |
|---|---|---|
| Community Toolkit | https://github.com/CommunityToolkit/Windows/blob/main/components/SettingsControls/src/SettingsCard/SettingsCard.xaml | 확인 |
| Community Toolkit | https://learn.microsoft.com/en-us/dotnet/communitytoolkit/windows/settingscontrols/settingscard | 확인 |
| 설정 앱 | https://en.wikipedia.org/wiki/Settings_(Windows) | 확인 |
| 설정 앱 | https://blogs.windows.com/windows-insider/2023/06/29/announcing-windows-11-insider-preview-build-23493/ | 확인 |
| 작업 관리자 | https://blogs.windows.com/windows-insider/2022/02/16/announcing-windows-11-insider-preview-build-22557/ | 확인 |
| 작업 관리자 | https://www.windowslatest.com/2022/02/17/hands-on-with-windows-11s-redesigned-task-manager-with-dark-mode/ | 확인 |
| PowerToys | https://github.com/microsoft/PowerToys/blob/main/src/settings-ui/Settings.UI/SettingsXAML/Views/ShellPage.xaml | 확인 |
| PowerToys | https://github.com/microsoft/PowerToys/blob/main/src/settings-ui/Settings.UI/SettingsXAML/Controls/SettingsPageControl/SettingsPageControl.xaml | 확인 |
| PowerToys | https://github.com/microsoft/PowerToys/blob/main/src/settings-ui/Settings.UI/SettingsXAML/App.xaml | 확인 |
| PowerToys | https://github.com/microsoft/PowerToys/tree/main/src/settings-ui/Settings.UI/SettingsXAML | 확인 |
| Dev Home | https://learn.microsoft.com/en-us/windows/dev-home/ | 확인 |
| Dev Home | https://github.com/microsoft/devhome | 확인 |
| Dev Home | https://github.com/microsoft/devhome/blob/main/settings/DevHome.Settings/Views/SettingsPage.xaml | 확인 |
| 설정 > 고급 | https://learn.microsoft.com/en-us/windows/advanced-settings/ | 확인 |
| 설정 > 고급 | https://github.com/microsoft/windowsAdvancedSettings | 확인 |
| PC Manager | https://www.minitool.com/news/is-microsoft-pc-manager-worth-using.html | 확인 |
| PC Manager | https://pcmanager.microsoft.com | 확인(RO-14) |
| WinUI Gallery | https://github.com/microsoft/WinUI-Gallery/blob/main/WinUIGallery/MainWindow.xaml | 확인 |
| WinUI Gallery | https://github.com/microsoft/WinUI-Gallery/blob/main/WinUIGallery/Pages/SettingsPage.xaml | 확인 |
| WinUI Gallery | https://github.com/microsoft/WinUI-Gallery/tree/main/WinUIGallery | 확인 |
| Windows 보안 | https://support.microsoft.com/windows/security/windows-security/windows-security-app-overview | 확인 |
| Windows 보안 | https://support.microsoft.com/en-us/servicing/os/secure-boot/2026/03/secure-boot-certificate-update-status-in-the-windows-security-app | 확인 |
| Windows 보안 | https://pureinfotech.com/windows-11-security-app-new-ui/ | 확인 |

### 6.3 Microsoft Learn 디자인 가이드·WPF Fluent 테마
| 대상 | URL | 수준 |
|---|---|---|
| 디자인 개요 | https://learn.microsoft.com/en-us/windows/apps/design/ | 확인 |
| 레이아웃 허브 | https://learn.microsoft.com/en-us/windows/apps/design/layout/ | 확인 |
| 화면 크기·중단점·4epx | https://learn.microsoft.com/en-us/windows/apps/design/layout/screen-sizes-and-breakpoints-for-responsive-design | 확인 |
| 간격(콘텐츠 기본) | https://learn.microsoft.com/en-us/windows/apps/design/basics/content-basics | 확인 |
| 모서리 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry | 확인 |
| 타이포그래피 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography | 확인 |
| 색 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/color | 확인 |
| 재질 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/materials | 확인 |
| Mica | https://learn.microsoft.com/en-us/windows/apps/design/style/mica | 확인 |
| 레이어·높이 | https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering | 확인 |
| Segoe Fluent Icons | https://learn.microsoft.com/en-us/windows/apps/design/iconography/segoe-fluent-icons-font | 확인 |
| 아이콘 | https://learn.microsoft.com/en-us/windows/apps/design/iconography/ | 확인 |
| InfoBar | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/infobar | 확인 |
| BreadcrumbBar | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/breadcrumbbar | 확인 |
| NavigationView | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/navigationview | 확인 |
| TreeView | https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/tree-view | 확인 |
| 앱 설정 가이드 | https://learn.microsoft.com/en-us/windows/apps/design/app-settings/guidelines-for-app-settings | 확인 |
| Fluent 2 레이아웃 | https://fluent2.microsoft.design/layout | 확인 |
| WPF .NET 9 새 기능 | https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net90 | 확인 |
| WPF .NET 10 새 기능 | https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net100 | 확인 |
| Window.ThemeMode API | https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.thememode | 확인 |
| WPF Fluent 개발자 문서 | https://github.com/dotnet/wpf/blob/main/Documentation/docs/using-fluent.md | 확인 |
| WPF Fluent 리소스 소스 | https://github.com/dotnet/wpf/tree/main/src/Microsoft.DotNet.Wpf/src/Themes/PresentationFramework.Fluent | 확인 |
| WPF 이슈(#9561, #9562, #10986, #11054, #11777, #11798, #12153) | https://github.com/dotnet/wpf/issues | 확인 |
| WPF UI 라이브러리 | https://github.com/lepoco/wpfui | 확인 |
| iNKORE UI.WPF.Modern | https://github.com/iNKORE-NET/UI.WPF.Modern | 확인 |
