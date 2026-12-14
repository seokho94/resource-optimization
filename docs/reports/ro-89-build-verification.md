# RO-89 빌드 검증 기록 (F-17 Windows 10 점검)

인수 조건 "build/build.ps1이 경고 0·실패 0으로 끝난다"를 실제로 실행해 확인한 기록이다. 산출물(`artifacts\`)은 커밋하지 않으므로, 다시 확인하려면 아래 명령을 실행한다.

## 실행

- 날짜: 2026-12-13, 개발 PC(Windows 11 Pro 10.0.26300)
- 대상 커밋: `8134057` ([RO-89] F-17 Windows 10 점검 모듈). 이 기록과 체크리스트 문서만 더한 커밋이라 코드는 같다.
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, 경고=오류)
- 종료 코드: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** (로그에서 `: warning `·`: error ` 0건) |
| test | 성공, trx 12개, **904개 중 904개 통과**(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |

trx별 통과 수: 32 · 20 · 48 · 68 · 214 · 15 · 69 · 115 · 30 · 27 · 59 · 207 (합계 904).

## F-17 테스트 (모두 통과)

| 인수 조건 | 테스트 |
|---|---|
| Win11 빌드 페이크에서 비활성, Win10 페이크에서 6개 요건 판정 | `Win10ReadinessModuleTests.Windows_11_build_makes_the_module_inactive_with_no_items`, `Active_only_below_build_22000`, `Windows_10_fake_yields_six_requirement_verdicts_all_met_on_a_good_pc`, `Windows_10_fake_yields_not_met_for_each_failing_requirement` |
| 관리되는 PC 페이크에서 위험 설정 항목 없음 | `Win10ReadinessModuleTests.Managed_pc_creates_no_risky_items_and_reports_managed_by_organization`, `RestoreRiskySettingTests.Managed_pc_creates_no_items_so_nothing_is_restored` |
| wuauserv Disabled·Defender 정책 1 요청 거부 (Nimbus.Elevated.Tests) | `RestoreRiskySettingTests.Request_to_set_wuauserv_disabled_is_rejected_by_l1`, `Request_to_write_one_to_defender_policy_is_rejected_by_l1` |
| 적용 → 롤백 왕복 | `RestoreRiskySettingTests.Restore_then_rollback_returns_service_start_type_and_policy_values_to_their_original_state` |
| 정의 파일 스키마·서명 검증, 출처 URL·확인일 | `HealthDefinitionsTests.Shipped_file_passes_signature_and_schema_verification`, `Tampered_file_fails_signature_verification`, `Cpu_support_records_microsoft_learn_sources_with_verified_dates`, `Health_thresholds_has_os_support_dates_and_sources` |

이 밖에 TPM 조회 실패·CPU 목록 밖·WSC 판독 불가·Tamper Protection(E_PROTECTED)·복원 지점 실패 분기 테스트도 통과했다.

## 남은 확인 (사람)

1. **소비자 ESU 종료일 확정**: `data/definitions/health-thresholds.json`의 `osSupport.windows10.consumerEsuEnd`는 feature-spec 2.8절 값인 `2026-10-13`이다. 오늘(2026-12-13) 기준으로 이미 지난 날짜라 Windows 10 PC의 지원 상태가 `OsSupportState.Ended`(지원 종료)로 나온다. 2026-12-13에 Microsoft 지원 페이지를 확인했을 때는 소비자 ESU가 2027-10-12까지로 안내돼 있어 값이 서로 맞지 않는다(파일의 `notes`에도 적어 두었다). 자동 작업에서는 값을 바꾸지 않았다. 사람이 최신 정책을 확인해 값을 정하고, 바꾸면 정의 파일을 다시 서명한다.
2. **Windows 10 22H2 VM 실기**: TPM·보안 부팅·WSC 판정은 페이크로만 확인했다. [m1-manual-verification.md](../testing/m1-manual-verification.md)의 C-1 항목으로 넘긴다.
