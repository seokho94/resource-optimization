# RO-93 빌드 검증 기록 (S-15 대용량 파일 탐색 화면)

인수 조건 "트리맵 배치 계산 단위 테스트 통과", "STA 페이지 순회 테스트가 LargeFiles 페이지를 포함해 통과", "build/build.ps1(smoke 포함)이 경고 0·실패 0으로 끝난다"의 실행 근거다. 산출물(`artifacts\`)은 커밋하지 않으므로 아래 명령으로 다시 확인한다.

## 실행

- 날짜: 2026-12-14, 개발 PC(Windows 11 Pro 10.0.26300)
- 대상 커밋: `254a50a` ([RO-93] S-15 대용량 파일 탐색 화면)
- 명령: `build/build.ps1 -Clean` (Release, win-x64, `dotnet build -warnaserror`, smoke 기본 켬)
- 종료 코드: 0
- 빌드 로그에서 `warning XX0000` 형식 줄 수: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** |
| test | 성공, trx 12개, 1008개 중 1008개 통과(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |
| smoke | 성공 (주 창 확인 2754 ms) |

## agile/integration 병합 후 재실행

- 날짜: 2026-12-14, 같은 PC. `agile/integration`(`66945cd`, S-14 성능 설정·F-19 등 포함)을 병합하고 충돌을 해결한 뒤(`5dc9693`) `build/build.ps1 -Clean`을 다시 실행했다.
- 충돌 해결: `PageId`·탐색 메뉴·`ShellViewModel` 생성자·`IsPlaceholderPage`·`MainWindow.xaml`·리소스(ko/en/neutral)에서 LargeFiles와 Performance를 둘 다 남겼다. 탐색 메뉴가 8개가 되어 테스트 이름을 `Navigation_has_eight_pages_and_footer_settings`로 바꿨다.
- 결과: 종료 코드 0, 모든 단계 성공, **경고 0개 · 오류 0개**, trx 13개에서 테스트 1084개 중 1084개 통과(실패 0), smoke 성공(주 창 확인 2965 ms).
- 그사이 `agile/integration`이 `57de2a3`(RO-95 홈 확장: F-17 카드·디스크 상태 타일)으로 앞서 나가 한 번 더 병합했다. 충돌은 `AppComposition.cs` 한 곳으로, `AppServices` 생성 시 `inputs.LargeFiles` 인자와 RO-95의 `HomeInsights`·`RiskyRestorer` 초기화를 둘 다 남겼다.
- 2차 병합 후 결과: 종료 코드 0, 모든 단계 성공, **경고 0개 · 오류 0개**, trx 13개에서 테스트 1094개 중 1094개 통과(실패 0), smoke 성공(주 창 확인 3025 ms). 아래 S-15 테스트도 모두 다시 통과했다.

## S-15 테스트 (모두 통과)

| 대상 | 테스트 |
|---|---|
| 트리맵 배치 (`tests/Nimbus.Ui.Tests/TreemapLayoutTests.cs`) | `Tile_areas_sum_to_the_whole_area`, `Each_tile_area_is_proportional_to_its_value`, `Small_items_are_grouped_into_one_other_tile_with_a_count`, `Tile_count_is_capped_and_the_rest_goes_to_other`, `A_single_small_item_is_not_grouped`, `Largest_tile_comes_first_and_other_is_last`, `Tiles_do_not_overlap`, `A_single_item_fills_the_whole_area`, `Empty_zero_and_degenerate_input_yield_no_tiles`, `Layout_is_deterministic_and_aspect_ratios_stay_reasonable` (10/10) |
| STA 페이지 순회 (`tests/Nimbus.Ui.Tests/MainWindowSmokeTests.cs`) | `Every_PageId_lays_out_without_binding_errors` — `Enum.GetValues<PageId>()`로 순회하므로 `PageId.LargeFiles` 포함 |
| 탐색 메뉴 (`ShellOnboardingTests.cs`) | `Navigation_has_eight_pages_and_footer_settings` (LargeFiles 항목 포함, 병합 후 이름 변경) |
| ViewModel (`LargeFilesViewModelTests.cs`) | 22개 모두 통과 (합계, 보호 경로, 온라인 전용, 휴지통 꺼진 볼륨, 실행 후 행 제거, 트리맵 숨김 시 표만으로 동작, 영구 삭제 명령 없음 등) |
| 정적 검사 (`Nimbus.Architecture.Tests`) | `LargeFilesScreenTests` 5개, `UiStaticCheckTests.Interactive_elements_have_automation_names` 등 UiStaticCheckTests 전부 |

휴지통 되돌리기의 실기 동작($I 메타 파일 처리)과 내레이터 확인은 자동 테스트 범위 밖이며 사람 확인 체크리스트로 넘긴다.
