# PoC 1: WPF 셸(Fluent 테마)·ko/en 실시간 전환·내레이터 읽기

근거: [tech-stack.md 8.4절](../design/tech-stack.md) 1번 항목(K7). 작업: RO-40.

## 1. 구현 요약

| 항목 | 내용 |
|---|---|
| 프로젝트 | `src/Nimbus.Ui` (.NET 10 WPF) |
| 테마 | 내장 Fluent 테마 `ThemeMode`(`App.xaml`·`MainWindow.xaml`, 전환은 `WpfThemeApplier`). 시스템 따름·라이트·다크. `ThemeMode`는 .NET 10에서 평가판 API라 `WPF0001`을 이 프로젝트에서만 끈다 |
| 셸 | 왼쪽 내비게이션(`ListBox`, 240px) + 페이지 2개(홈·설정, 내용 없음). ui-ux.md 2.1의 첫 항목과 하단 고정 항목만 반영 |
| 다국어 | `Resources/Strings.resx`(기본=ko), `Strings.ko-KR.resx`, `Strings.en-US.resx`. `LocalizationService`의 인덱서(`Item[]`) 바인딩으로 재시작 없이 전환 |
| 접근성 | 창·내비게이션·항목·콤보 상자에 `AutomationProperties.Name`(리소스 바인딩). 장식용 글리프는 템플릿 안 TextBlock이라 컨트롤 뷰에서 빠진다(WPF에는 `AccessibilityView`가 없음) |
| 창 제목·앱 이름 | `App_Title` = Nimbus |
| 단위 테스트 | `tests/Nimbus.Ui.Tests/LocalizationTests.cs` (언어 전환 후 문자열 변경, 변경 알림, 테마 적용, 키 누락 검사) |

## 2. 검증 상태

- 이 작업을 수행한 환경에는 .NET SDK가 없어 **빌드·테스트·실행을 하지 못했다.** 코드는 눈으로만 검토했다.
- 아래 확인은 .NET 10 SDK가 있는 PC에서 사람이 한다.

```powershell
dotnet build src\Nimbus.Ui\Nimbus.Ui.csproj
dotnet test --project tests\Nimbus.Ui.Tests
dotnet run --project src\Nimbus.Ui
```

## 3. 수동 확인 체크리스트

기록 방법: 결과 칸에 `통과` / `실패` / `해당 없음`과 메모, 확인 일자·환경(OS 빌드, 배율)을 적는다.

### 3.1 실행·Fluent 테마

| # | 확인 | 결과 | 메모 |
|---|---|---|---|
| T1 | 실행하면 창이 뜨고 제목이 `Nimbus`다 | | |
| T2 | 콘트롤(목록·콤보 상자)이 Fluent 스타일이다(둥근 모서리, Win11 색상) | | |
| T3 | 설정 > 테마 `시스템 설정 따름`: Windows 앱 모드를 바꾸면 창 색이 따라간다 | | |
| T4 | `라이트` 선택 시 즉시 밝은 테마 | | |
| T5 | `다크` 선택 시 즉시 어두운 테마(제목 표시줄 포함) | | |
| T6 | 내비게이션 `홈`↔`설정` 이동 시 페이지가 바뀐다 | | |

### 3.2 언어 전환

| # | 확인 | 결과 | 메모 |
|---|---|---|---|
| L1 | 설정 > 언어 `English` 선택 시 재시작 없이 내비게이션·제목·본문·콤보 항목이 영어로 바뀐다 | | |
| L2 | `한국어` 선택 시 모두 한국어로 돌아온다 | | |
| L3 | 언어 목록의 `한국어`·`English`는 어느 언어에서도 자국어 표기다 | | |
| L4 | 전환 중 창 제목은 `Nimbus`로 유지된다 | | |
| L5 | 첫 실행 언어가 Windows 표시 언어(ko면 한국어, 그 외 영어)를 따른다 | | |

### 3.3 내레이터 읽기 (Win+Ctrl+Enter)

| # | 확인 | 기대 읽기 | 결과 | 메모 |
|---|---|---|---|---|
| N1 | 창 활성화 | `Nimbus` | | |
| N2 | 내비게이션 목록 진입 | `주 메뉴`(en: `Main menu`), 목록 | | |
| N3 | 항목 이동 | `홈`, `설정`(글리프 문자는 읽지 않는다) | | |
| N4 | 설정 페이지 콤보 상자 | `언어`·`테마` + 현재 값 | | |
| N5 | 언어를 영어로 바꾼 뒤 위 항목 | 영어 이름으로 읽는다 | | |
| N6 | Tab·Shift+Tab만으로 모든 조작 가능, 포커스 표시가 보인다 | | | |

## 4. 측정·판정 (사람이 기록)

| 항목 | 값 |
|---|---|
| 확인 일자·확인자 | |
| OS 빌드 / 표시 배율 | |
| 내레이터 버전 | |
| 시작 후 창 표시까지 시간(참고) | |
| 판정(K7: WPF Fluent로 진행 / 재검토) | |
| 발견된 문제 | |

## 5. 알려진 한계

- 내비게이션은 `ListBox` 기반이다. WPF에 `NavigationView`가 없어 M1에서 접기(48px)·하단 고정 항목은 직접 구현한다.
- 언어·테마 선택은 저장하지 않는다(M1의 설정 저장 때 처리).