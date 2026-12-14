# RO-92 빌드 검증 기록 (S-14 성능 설정 화면)

인수 조건 "build/build.ps1(smoke 포함)이 경고 0·실패 0으로 끝난다"를 실제로 실행해 확인한 기록이다. 산출물(`artifacts\`)은 커밋하지 않으므로, 다시 확인하려면 아래 명령을 실행한다.

## 실행

- 날짜: 2026-12-14, 개발 PC(Windows 11 Pro 10.0.26300), .NET SDK 10.0.405
- 대상 커밋: `6940712` ([RO-92] S-14 성능 설정 화면). 이 기록만 더한 커밋이라 코드는 같다.
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, 경고=오류, smoke 기본 켬)
- 종료 코드: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** (MSBuild 요약 "경고 0개 / 오류 0개", 전체 로그에서 `: warning `·`: error `·`IL####` 트리밍/AOT 경고 0건) |
| test | 성공, trx 13개, **994개 중 994개 통과**(실패 0, 건너뜀 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled). Elevated·Scheduled는 Native AOT(`Generating native code`) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |
| smoke | 성공 (Nimbus.Ui.exe 주 창 확인 2526 ms) |

trx별 통과 수: 17 · 20 · 64 · 73 · 15 · 145 · 39 · 32 · 69 · 214 · 59 · 27 · 220 (합계 994). 145건이 Nimbus.Ui.Tests이며 PerformanceViewModelTests, UiStaticCheckTests(N14 금지 표현 샘플 포함), Performance 페이지를 포함한 STA 페이지 순회 테스트가 들어 있다.

## 남은 이슈

- 전원 모드 드롭다운이 설명의 "전원 연결 시/배터리 사용 시" 2개가 아니라 1개다. F-24 모듈(PowerModeModule)이 전원 구성표/오버레이 하나를 고르는 방식이라 연결 시·배터리 시를 따로 설정하는 경로가 없기 때문이며, AC/DC 구분 적용은 후속 작업으로 추적한다(리뷰에서 이번 수정 범위 밖으로 정함).
