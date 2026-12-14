# RO-90 빌드 검증 기록 (F-19 예약 정리기 실제 실행)

인수 조건 "build/build.ps1(Scheduled AOT publish 포함)이 경고 0·실패 0으로 끝난다"를 실제로 실행해 확인한 기록이다. 산출물(`artifacts\`)은 커밋하지 않으므로, 다시 확인하려면 아래 명령을 실행한다.

## 실행

- 날짜: 2026-12-14, 개발 PC(Windows 11 Pro 10.0.26300), .NET SDK 10.0.405
- 대상 커밋: `9096cf6` ([RO-90] F-19 예약 정리기 실제 실행). 이 기록만 더한 커밋이라 코드는 같다.
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, 경고=오류). `-Clean` 없이 한 번 더 실행해도 같은 결과였다.
- 종료 코드: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** (로그에서 `: warning `·`: error `·`IL` 트리밍/AOT 경고 0건) |
| test | 성공, trx 13개, **935개 중 935개 통과**(실패 0, 건너뜀 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled). Elevated·Scheduled는 Native AOT(`Generating native code`) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |

trx별 통과 수: 48 · 32 · 214 · 69 · 73 · 17 · 20 · 124 · 30 · 59 · 15 · 27 · 207 (합계 935).

## F-19 테스트 (모두 통과)

| 인수 조건 | 테스트 (`Nimbus.Scheduled.Tests.ScheduledCleanerTests`) |
|---|---|
| 위험도 중·schedulable=false 항목이 설정에 있어도 실행 제외 | `Medium_risk_and_non_schedulable_items_listed_in_settings_are_never_executed`, `Without_item_list_only_default_selected_eligible_items_run` |
| 설정 변경형 모듈이 Scheduled 레지스트리에 없음 | `Scheduled_registry_holds_only_cleanup_modules_and_never_setting_change_modules` (그 밖에 `RegistryTests.Scheduled_host_excludes_settings_changing_modules`) |
| 배터리·유휴 미충족·전체 화면에서 건너뜀, 연속 건너뜀 증가 | `Unmet_conditions_skip_the_run_and_count_consecutive_skips(OnBattery / NotIdle / FullScreen)`, `A_completed_run_resets_the_consecutive_skip_count` |
| Trigger=Scheduled·확보 용량을 담아 이력 저장 | `Run_is_saved_as_a_scheduled_session_with_freed_bytes_and_health_snapshots`, `Real_temp_cleanup_module_deletes_old_files_through_the_scheduled_host` |
| 짧은 제한 주입 시 '시간 초과' 기록 | `Exceeding_the_time_limit_stops_the_run_and_records_a_timeout`, `Default_time_limit_is_thirty_minutes` |

이 밖에 무결성 실패(`Failed_integrity_check_runs_nothing_and_counts_the_failure`), 재부팅 대기 시 F-03만 제외(`Reboot_pending_skips_only_the_update_cache_module`), 상태 파일 왕복·손상 파일 복구, 시스템 범위 항목 계획 조건 테스트도 통과했다.

NFR-P6 작업 집합 측정은 [poc-4-scheduled.md](poc-4-scheduled.md)의 "추가 측정: F-19 실제 정리 실행" 절에 있다.
