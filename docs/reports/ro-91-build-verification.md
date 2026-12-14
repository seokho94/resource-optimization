# RO-91 빌드 검증 기록 (F-19 작업 스케줄러 등록·외부 변경 감지·토스트·라이선스)

인수 조건 "build/build.ps1이 경고 0·실패 0으로 끝난다"를 실제로 실행해 확인한 기록이다. 산출물(`artifacts\`)은 커밋하지 않는다. 다시 확인하려면 아래 명령을 실행한다.

## 실행

- 날짜: 2026-12-14, 개발 PC(Windows 11 Pro 10.0.26300)
- 대상 커밋: `f8b5719` ([RO-91] F-19 작업 스케줄러 등록…). 이 기록은 문서만 더한 커밋이라 코드는 같다.
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, 경고=오류)
- 종료 코드: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** (로그에서 `: warning `·`: error ` 0건) |
| test | 성공, trx 13개, **969개 중 969개 통과**(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled, Scheduled는 Native AOT) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |

trx별 통과 수: 214 · 32 · 20 · 73 · 124 · 38 · 43 · 69 · 48 · 15 · 59 · 27 · 207 (합계 969).

## 재실행: agile/integration 합친 뒤

통합 브랜치(F-23 디스크 최적화 포함)를 합친 결과에서 같은 명령을 다시 실행했다.

- 날짜: 2026-12-14, 같은 개발 PC
- 대상 커밋: `4f782b2` (Merge agile/integration into agile/RO-91-f-19)
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean`
- 종료 코드: 0

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** (로그에서 `: warning `·`: error ` 0건) |
| test | 성공, trx 13개, **1008개 중 1008개 통과**(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |
| smoke | 성공 (Nimbus.Ui.exe 창 확인) |

## 인수 조건별 테스트 (모두 통과)

| 인수 조건 | 테스트 |
|---|---|
| 등록 경로가 `\Nimbus\ScheduledCleanup` 하나뿐이고 조건(전원·놓친 실행·30분 제한)이 설정과 같다 | `ScheduledCleanupServiceTests.User_scope_registration_creates_exactly_one_task_at_the_fixed_path_with_the_required_conditions`, `Every_frequency_round_trips_through_the_task_xml`(Daily·Weekly·Monthly) |
| 시스템 범위 항목 포함 시에만 상승 명령 RegisterScheduledCleanup 호출 | `ScheduledCleanupServiceTests.Machine_scope_items_go_through_the_elevated_command_and_never_register_directly`, `User_scope_registration_…`(상승 호출 0건 확인) |
| Nimbus.Elevated.Tests: 고정 경로 외 실행 파일을 등록하지 않음 | `RegisterScheduledCleanupTests.Registers_only_the_fixed_task_path_with_the_fixed_executable_at_highest_privilege`, `Payloads_carrying_a_path_are_rejected_and_nothing_is_registered`(4건), `The_payload_type_has_no_path_member` |
| 라이선스 비 Pro에서 삭제 없이 Enabled=false | `ScheduledCleanupServiceTests.Non_pro_license_disables_the_task_without_deleting_it_and_raises_the_notice_once` |
| 작업 XML 변조·삭제 시 '외부 변경' | `ScheduledCleanupServiceTests.Tampered_task_xml_is_an_external_change`(5건), `Unparseable_task_xml_is_an_external_change`, `Deleted_task_is_an_external_change` |
| 신뢰 검증 실패 시 정리 미실행·무결성 실패 기록 | `ScheduledCleanerTests.Failed_integrity_check_runs_nothing_and_counts_the_failure` |
| 실행 1회당 토스트 정확히 1건 | `ScheduledCleanerTests.A_completed_run_sends_exactly_one_toast_even_with_several_modules`, `Skipped_and_integrity_failed_runs_send_no_toast` |

## 남은 확인 (사람)

1. **실제 작업 스케줄러 등록**: COM 등록·삭제와, 작업 스케줄러가 돌려주는 XML이 `ScheduledTaskSnapshot.TryParse` 비교와 맞는지(맞지 않으면 '외부 변경' 오탐). 자동 테스트는 페이크 스케줄러로만 확인했다.
2. **토스트 표시**: `Shell_NotifyIcon` 풍선 알림이 Win10·Win11 알림 센터에 토스트로 표시·보관되는지. Debug 빌드로 `Nimbus.Scheduled.exe --ignore-conditions`를 실행해 확인한다.

## 재실행: agile/integration 2차 합친 뒤 (RO-88·RO-92 포함)

- 날짜: 2026-12-14, 같은 개발 PC
- 대상 커밋: `198f125` (Merge branch 'agile/integration' into agile/RO-91-f-19). 충돌은 `NativeMethods.txt` 한 곳이며 양쪽 항목(F-19 스케줄러·알림 API, F-14 `IFileOperationProgressSink`·`SIGDN`)을 모두 남겼다.
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean`
- 종료 코드: 0

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** (로그에서 `: warning `·`: error ` 0건) |
| test | 성공, trx 13개, **1047개 중 1047개 통과**(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |
| smoke | 성공 (Nimbus.Ui.exe 창 확인) |
