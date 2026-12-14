# RO-87 빌드 검증 기록 (F-23 디스크 최적화 점검·상승 작업자 명령)

인수 조건 "build/build.ps1이 경고 0·실패 0으로 끝난다"의 실행 근거다. 산출물(`artifacts\`)은 커밋하지 않으므로 아래 명령으로 다시 확인한다.

## 실행

- 날짜: 2026-12-14, 개발 PC(Windows 11 Pro 10.0.26300)
- 대상 커밋: `7ebe02b` (agile/integration 병합 후. RO-81~84·RO-86·RO-89 변경 포함)
- 명령: `pwsh -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, `dotnet build -warnaserror`)
- 종료 코드: 0
- 빌드 로그에서 `warning XX0000`·`error XX0000` 형식 줄 수: 0 · 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** |
| test | 성공, trx 12개, 952개 중 952개 통과(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |
| smoke | 성공 |

## F-23 테스트 (모두 통과)

| 대상 | 테스트 |
|---|---|
| 모듈 점검·적용 (`tests/Nimbus.Modules.Tests/DiskOptimizationModuleTests.cs`) | `Scan_in_ui_host_reads_media_trim_last_optimized_and_battery_without_writing`, `Collector_reports_trim_disabled_and_schedule_state`, `ReFs_volume_is_reported_as_not_applicable_and_never_optimized`, `Apply_rechecks_that_the_volume_is_still_ntfs`, `Apply_is_refused_in_the_ui_host`, `Ssd_volume_builds_exactly_the_volume_O_U_arguments`, `Defrag_command_accepts_only_a_drive_letter_and_never_exposes_other_options`, `Nonzero_exit_code_is_reported_as_external_tool_error_with_the_code`, `Timeout_is_not_success_and_says_it_may_still_run`, `Schedule_enable_then_rollback_restores_the_original_disabled_state`, `Already_enabled_schedule_has_nothing_to_change`, `A_change_that_disables_the_schedule_is_refused_by_the_module` |
| 정책 L1 | `DiskOptimizationPolicyTests.Only_enabling_ScheduledDefrag_is_allowed_among_microsoft_tasks`, `PolicyEvaluatorTests.L1MicrosoftTask_IsDenied(\microsoft\windows\defrag\ScheduledDefrag)` |
| 상승 작업자 명령 (`tests/Nimbus.Elevated.Tests/DiskOptimizationCommandTests.cs`) | `Run_defrag_optimize_executes_only_volume_O_U_for_an_ntfs_volume`, `Run_defrag_optimize_refuses_unusable_volumes_without_running_defrag`(`""`, `C: /D`, `C:\`, `E:`, `Z:`), `Run_defrag_optimize_nonzero_exit_fails_the_item`, `Disabling_the_scheduled_defrag_is_rejected_without_touching_the_task`, `Enabling_then_rolling_back_restores_the_original_disabled_state` |
| 금지 명령 검사 | `ForbiddenCommandTests.Command_sources_never_pass_the_defrag_D_option`, `The_defrag_D_check_flags_violation_samples`, `The_defrag_D_check_allows_the_fixed_optimize_arguments` |

실제 defrag 실행과 UAC 실기 확인은 자동 테스트 범위 밖이며 사람 확인 체크리스트로 넘긴다.
