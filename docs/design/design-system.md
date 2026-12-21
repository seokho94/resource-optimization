> **기준 시점: 2026-12-21. 시각 언어의 '값'은 [ui-ux.md 2.5절](./ui-ux.md#25-시각-언어)이 정하고, 이 문서는 그 값을 WPF 리소스로 옮긴 '구현'과 사용 규칙을 적는다.**

# 디자인 시스템: Themes 리소스 사전과 사용 규칙

화면 XAML(`src/Nimbus.Ui/Views/*.xaml`)은 글자 크기·굵기·글꼴·색·테두리를 직접 쓰지 않는다. 모든 스타일 값은 `src/Nimbus.Ui/Themes/`에 있고, 화면은 그 **키**만 쓴다. 규칙은 `Nimbus.Architecture.Tests`의 `UiStaticCheckTests`가 빌드마다 검사한다(4장).

## 1. 파일 구성

| 파일 | 내용 | 바꾸는 경우 |
|---|---|---|
| `Themes/DesignSystem.xaml` | 진입점. 아래 네 사전을 병합한다. `MainWindow.xaml`은 이 파일 하나만 병합한다 | 새 사전을 추가할 때 |
| `Themes/Tokens.xaml` | 테마와 무관한 값: 글자 크기, 글꼴, 간격(Thickness), 모서리, 크기, 글리프 코드 포인트, S-15 파일 형식 팔레트 | 숫자 하나를 바꿀 때(예: 내비게이션 폭) |
| `Themes/Typography.xaml` | 글자 스타일(`Nimbus.Text.*`), 글리프 스타일(`Nimbus.Glyph.*`) | 타입 램프 변경 |
| `Themes/Surfaces.xaml` | 면 스타일(`Nimbus.Surface.*`, `Nimbus.Card`, `Nimbus.SettingsRow`, `Nimbus.ListRow`, `Nimbus.InfoBar`, `Nimbus.Callout`, `Nimbus.ActionBar`) | 층 구분·카드 모양 변경 |
| `Themes/Controls.xaml` | 컨트롤 스타일(버튼, 내비게이션 항목, 목록 행, 표, 막대, S-15 칩·트리맵 타일) | 컨트롤 역할 추가 |

- `Tokens.xaml`은 다른 사전마다 직접 병합한다. WPF의 `StaticResource`는 형제 병합 사전의 키를 보장하지 않기 때문이다.
- 컨트롤 스타일은 모두 Fluent 기본 스타일을 `BasedOn`으로 이어받는다. 포커스 표시·고대비 동작을 유지하려는 것이다. 그래서 `Application.ThemeMode`가 켜져 있어야 한다(App.xaml, 테스트는 `StaHarness`).

## 2. 색과 층: 라이트·다크 구분감

색은 **Fluent 테마 키만** 쓴다(`{DynamicResource …}`). 테마를 바꾸면 즉시 따라가고, 하드코딩 색은 S-15 팔레트(2.3) 하나뿐이다.

### 2.1 층 구조(Windows 11 설정 앱과 같은 문법)

| 층 | 스타일 | 배경 키 | 테두리 키 | 놓이는 것 |
|---|---|---|---|---|
| 1 창 배경 | (Fluent 창 기본, Mica) | `ApplicationBackgroundBrush` | — | 왼쪽 내비게이션 |
| 2 콘텐츠 레이어 | `Nimbus.Surface.ContentLayer` | `LayerFillColorDefaultBrush` | `CardStrokeColorDefaultBrush`(위·왼쪽 1px, 왼쪽 위 모서리 8) | 페이지 제목·인포바·본문 |
| 3 카드 | `Nimbus.Card`, `Nimbus.SettingsRow`, `Nimbus.ListRow`, `Nimbus.DataGrid` | `CardBackgroundFillColorDefaultBrush` | `CardStrokeColorDefaultBrush` 1px | 묶음, 설정 행, 목록 항목, 표 |

라이트 모드에서는 층이 올라갈수록 흰색이 진해지고(약 #F3 → #F9 → #FD), 다크 모드에서는 밝아진다(약 #20 → #27 → #2D). 세 층과 1px 테두리가 영역을 나누므로 그림자·컬러 배경을 쓰지 않는다(ui-ux.md 2.5.2).

**바뀐 점(2026-12-21)**: 이전에는 모든 영역이 창 배경 한 장 위에 있었고, 카드는 채움 없이 클래식 시스템 회색(`SystemColors.ControlDarkBrush`, 테마를 따르지 않음) 테두리만 있었다. 다크 모드에서는 목록 상자 기본 채움이 우연히 내비게이션을 구분해 줬지만, 라이트 모드에서는 그 채움이 배경과 거의 같아 영역 구분이 사라졌다.

### 2.2 그 밖의 색 역할

| 역할 | 키 | 쓰는 곳 |
|---|---|---|
| 보조 글자 | `TextFillColorSecondaryBrush` | `Nimbus.Text.BodySecondary`, `Nimbus.Text.Caption` |
| 강조(주 버튼·선택·막대 채움) | Fluent `AccentButtonStyle`, `AccentFillColorDefaultBrush` | `Nimbus.Button.Primary`, 내비게이션 선택 막대, `Nimbus.Bar` |
| 인포바(정보) | `SystemFillColorAttentionBackgroundBrush`, 글리프 `AccentTextFillColorPrimaryBrush` | `Nimbus.InfoBar`, `Nimbus.Decor.InfoGlyph` |
| 안내 상자 | `CardBackgroundFillColorSecondaryBrush` | `Nimbus.Callout` |
| 구분선 | `DividerStrokeColorDefaultBrush` | `Nimbus.ActionBar`, 표 가로선 |
| 마우스 올림·선택 면 | `SubtleFillColorSecondaryBrush` | 내비게이션 항목 |

### 2.3 S-15 파일 형식 팔레트(유일한 고정 색)

`Nimbus.Brush.FileType.{Video|Audio|Image|Archive|DiskImage|Document|Other}`와 그 위 글자색 `Nimbus.Brush.OnPalette`. 채도를 낮춘 중간 밝기라 라이트·다크에서 같은 값을 쓴다. 범례 칩(`Nimbus.FileTypeChip`)과 트리맵 타일(`Nimbus.TreemapTile`)이 뷰모델의 `Group` 값으로 색을 고른다(뷰모델에는 색이 없다). ui-ux.md 6.3의 '라이트/다크 팔레트 분리'와 고대비 대응은 후속 과제다.

## 3. 사용 규칙

### 3.1 글자(ui-ux.md 2.5.3)

| 스타일 | 크기·굵기 | 용도 | 한 화면 최대 |
|---|---|---|---|
| `Nimbus.Text.PageTitle` | 28 SemiBold | 페이지 제목 | 1 |
| `Nimbus.Text.Display` | 40 SemiBold | 결과 화면 합계 수치 | 1 |
| `Nimbus.Text.Subtitle` | 20 SemiBold | 한 줄 요약·합계 | 2 |
| `Nimbus.Text.SectionHeader` | 14 SemiBold, 위 여백 24 | 카드 바깥 묶음 제목 | — |
| `Nimbus.Text.BodyStrong` | 14 SemiBold | 카드·행 이름 | — |
| `Nimbus.Text.Body` / `Nimbus.Text.Message` | 14 | 본문·값 / 비면 숨는 상황 메시지 | — |
| `Nimbus.Text.BodySecondary` | 14 보조색 | 설명 문장 | — |
| `Nimbus.Text.Caption` / `Nimbus.Text.CaptionInline` | 12 보조색 | 라벨·단위·설정 행 설명 / `<Run>`으로 채우는 경우 | — |
| `Nimbus.Text.Cell` | 14 말줄임 | 표 셀 | — |
| `Nimbus.Text.Mono` | 12 고정폭 | 복사용 명령어 | — |

`Nimbus.Text.Caption`과 `Nimbus.Text.Message`는 문구가 비면 자리를 차지하지 않는다. `<Run>`으로 내용을 채우면 `Text` 속성이 비어 보이므로 그때는 `CaptionInline`을 쓴다.

### 3.2 버튼

| 스타일 | 용도 |
|---|---|
| `Nimbus.Button.Primary` | 화면의 주 동작 1개(강조색): 스캔, 검토, 적용, 선택 항목 정리, 휴지통으로 이동, 저장 |
| `Nimbus.Button.PrimaryLarge` / `Nimbus.Button.Large` | 홈의 첫 행동 줄(높이 40) |
| `Nimbus.Button` | 그 밖의 독립 버튼(최소 폭 96, 높이 32) |
| `Nimbus.Button.Compact` | 행 안의 작은 동작(복원, 빼기, 안내) |
| `Nimbus.Button.Header` | 표 머리글 정렬 |

### 3.3 면·목록

- 묶음 하나 = `Nimbus.Card`(사이 12). 설정 하나 = `Nimbus.SettingsRow`(이름·설명 왼쪽, 컨트롤 오른쪽, 사이 4, 최소 높이 68).
- 늘어나는 목록의 항목 = `Nimbus.ListRow`. `ListBox`는 `Nimbus.RowList` + `ItemContainerStyle="{StaticResource Nimbus.RowItem}"`.
- 인포바 = `Nimbus.InfoBar` + 장식 글리프 `Nimbus.Decor.InfoGlyph`(스크린 리더는 옆 문구를 읽는다).
- 하단 동작 바 = `Nimbus.ActionBar`(구분선 위, 주 버튼은 오른쪽).

### 3.4 간격·폭

- 모든 Margin·Padding은 4의 배수다. 자주 쓰는 값은 토큰(`Nimbus.Padding.*`, `Nimbus.Margin.*`)으로 둔다.
- 페이지 본문은 '최대 폭을 가진 왼쪽 정렬 열'로 감싼다(흐름형 `Nimbus.Size.FlowMaxWidth` 900, 설정 행형 `Nimbus.Size.SettingsMaxWidth` 1040). `MaxWidth` + `HorizontalAlignment="Left"`는 내용 폭에 맞춰 줄어들어 화면마다 폭이 달라지므로 쓰지 않는다.

```xml
<Grid Margin="{StaticResource Nimbus.Margin.ScrollContent}">
  <Grid.ColumnDefinitions>
    <ColumnDefinition Width="*" MaxWidth="{StaticResource Nimbus.Size.SettingsMaxWidth}" />
    <ColumnDefinition Width="Auto" />
  </Grid.ColumnDefinitions>
  <StackPanel> … </StackPanel>
</Grid>
```

- 스크롤 영역의 콘텐츠에는 `Nimbus.Margin.ScrollContent`(오른쪽 16)를 준다. 겹쳐 그려지는 Fluent 스크롤 막대가 카드 테두리를 가리지 않게 하려는 것이다.

### 3.5 아이콘

- 단색 Segoe Fluent 글리프만 쓴다(이모지 금지, D5). `Nimbus.Glyph`(16), `Nimbus.Glyph.Large`(20).
- 관리자 권한 기호는 `Nimbus.Glyph.Admin`(E7EF, 창+방패)이다. 방패(EA18)는 프라이버시 메뉴 아이콘과 겹쳐 쓰지 않는다. 의미가 있는 글리프에는 `AutomationProperties.Name`을 붙인다.

### 3.6 테마

- `ThemeMode`는 `App.xaml`(Application)에서만 정한다. 창에 `ThemeMode`를 두면 저장된 라이트/다크 설정이 시작할 때 덮어써진다.

## 4. 자동 검사(`UiStaticCheckTests`)

| 테스트 | 검사 |
|---|---|
| `Screen_xaml_uses_design_system_for_typography_and_color` | Themes 밖 XAML의 `FontSize`·`FontWeight`·`FontFamily`·`FontStyle`·`Foreground`·`Background`·`BorderBrush`·`Fill`·`Stroke`·`Color` 직접 값(속성과 `Setter`) |
| `Spacing_is_a_multiple_of_four` | 모든 XAML의 `Margin`·`Padding`·`<Thickness>` |
| `Xaml_has_no_emoji` | 보조 평면 문자, 기타 기호·딩뱃(U+2600~27BF), 이모지 변형 선택자 |
| `Windows_do_not_override_app_theme_mode` | `<Window ThemeMode=…>` |
| `Design_system_dictionaries_exist` | Themes 사전 5개 |

`MainWindowSmokeTests`는 Fluent 테마를 켠 상태로 모든 페이지를 레이아웃해 스타일 해석 오류(없는 키, `BasedOn` 실패)도 잡는다.

## 5. 남은 일

- S-15 팔레트의 라이트/다크 분리와 고대비 테마 대응(2.3).
- 인포바 심각도(경고·오류) 변형: 지금은 정보형 하나다. 안전 모드 같은 경고는 `ShellViewModel`에 심각도 값이 생기면 `Nimbus.InfoBar.Caution`을 추가한다.
- 토글 스위치(ui-ux.md 6.2): 시작 프로그램의 '끄기' 토글은 아직 Fluent `ToggleButton`이다.
