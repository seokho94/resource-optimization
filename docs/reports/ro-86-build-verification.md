# RO-86 빌드 검증 기록 (F-24 전원 모드·구성표)

인수 조건 "build/build.ps1이 경고 0·실패 0으로 끝난다"의 실행 근거다. 산출물(`artifacts\`)은 커밋하지 않으므로 아래 명령으로 다시 확인한다.

## 실행

- 날짜: 2026-12-13, 개발 PC(Windows 11 Pro 10.0.26300)
- 대상 커밋: `9c2c73f` ([RO-86] F-24 전원 모드·구성표 관리 모듈)
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, 경고=오류)
- 종료 코드: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** |
| test | 성공, trx 12개, 837개 중 837개 통과(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |

## F-24 테스트(`tests/Nimbus.Modules.Tests/PerformanceModuleTests.cs`, 모두 통과)

| 인수 조건 | 테스트 |
|---|---|
| Modern Standby 페이크에서 구성표 생성·복제·값 쓰기 미호출 | `PowerModeModuleTests.Modern_standby_never_creates_duplicates_or_writes_scheme_values`, `Module_source_has_no_scheme_creation_or_value_write_calls` |
| S3 롤백 시 이전 활성 GUID 복구 | `PowerModeSchemeRoundTripTests.Capture_Apply_Verify_Rollback_RestoresOriginalState` |
| Modern Standby 롤백 시 이전 오버레이 복구 | `PowerModeOverlayRoundTripTests.Capture_Apply_Verify_Rollback_RestoresOriginalState` |
| 오버레이 API 실패 시 설정 앱 안내 | `Overlay_failure_returns_settings_app_guidance_and_changes_nothing`, `Overlay_api_unavailable_is_reported_by_scan_with_fallback_uri` |
| 기술자 Scopes=User(상승 불필요) | `Descriptor_is_user_scope_without_elevation` |

그 밖에 `S3_switches_only_among_default_schemes`, `Missing_scheme_is_not_applied`, `Vendor_power_app_gets_a_badge`, `Apply_is_refused_from_elevated_host`, 왕복 템플릿의 `Descriptor_IsValid`·`Scan_And_ReadState_DoNotWrite`(S3·Modern Standby 각각)도 통과했다.
