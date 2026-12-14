# RO-95 빌드 검증 기록 (홈 확장: F-17 Windows 10 점검 카드·디스크 상태 타일)

인수 조건 "build/build.ps1(smoke 포함)이 경고 0·실패 0으로 끝난다"를 실제로 실행해 확인한 기록이다. 산출물(`artifacts\`)은 커밋하지 않으므로, 다시 확인하려면 아래 명령을 실행한다.

## 실행

- 날짜: 2026-12-14, 개발 PC(Windows 11 Pro 10.0.26300), .NET SDK 10.0.405
- 대상 커밋: `68acfaa` ([RO-95] 홈 확장). 이 기록만 더한 커밋이라 코드는 같다.
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, 경고=오류, smoke 기본 켬)
- 종료 코드: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** (MSBuild 요약 "경고 0개 / 오류 0개", 전체 로그에서 `: warning `·`: error `·`IL####` 트리밍/AOT 경고 0건) |
| test | 성공, trx 13개, **1004개 중 1004개 통과**(실패 0, 건너뜀 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 |
| manifest | 성공 (trust-manifest.json 3개) |
| smoke | 성공 (Nimbus.Ui.exe 주 창 확인 3227 ms) |

trx별 통과 수: 64 · 32 · 17 · 73 · 155 · 15 · 69 · 20 · 214 · 220 · 39 · 27 · 59 (합계 1004). 155건이 Nimbus.Ui.Tests이며, 이번에 더한 HomeInsightTests 10건이 들어 있다. 이 10건은 Win11 페이크에서 카드 숨김, Win10 페이크에서 6항목 판정, 확인 후에만 원상 복구, 디스크 수집기 예외 격리, 타임아웃, '조치 필요'에서 Performance 페이지 이동을 확인한다.

## 남은 이슈

- '관리자 권한으로 확인'은 VM과 `IHomeInsightSource`까지만 연결했다. 상승 작업자 QueryElevatedInfo IPC 연결은 후속 작업이다.
- Windows 10 실기 확인(Win10 22H2 VM)은 사람 확인 체크리스트로 넘긴다.
