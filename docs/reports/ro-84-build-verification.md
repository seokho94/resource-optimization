# RO-84 빌드 검증 기록

리뷰 쪽에서 `build/build.ps1`을 직접 실행할 수 없어, 구현 쪽 실행 결과를 남긴다.

- 실행: 2026-12-13, 개발 PC(Windows 11 Pro 10.0.26300), 커밋 9bfb4cf 기준
- 명령: `pwsh -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, `TreatWarningsAsErrors=true`)
- 종료 코드: **0**
- 빌드 출력: `0 Warning(s)`, `0 Error(s)`

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공 |
| test | 성공 — trx 12개, 합계 800건 통과 / 0건 실패 |
| publish | 성공 (Nimbus.Ui·Nimbus.Elevated·Nimbus.Scheduled) |
| pe-flags | 성공 |
| manifest | 성공 |

## 인수 조건 관련 테스트 (trx outcome)

| 테스트 | 결과 |
|---|---|
| Nimbus.Architecture.Tests.AppUpdateReadOnlyTests.AppUpdate_module_never_calls_install_or_upgrade_apis | Passed |
| Nimbus.Ui.Tests.WinGetCatalogTests.Factory_uses_the_com_catalog_first | Passed |
| Nimbus.Ui.Tests.WinGetCatalogTests.Factory_falls_back_to_unavailable_when_com_cannot_be_created | Passed |
| Nimbus.Ui.Tests.WinGetCatalogTests.Updates_view_model_shows_fallback_guide_when_com_activation_fails | Passed |
| Nimbus.Ui.Tests.WinGetCatalogTests.Query_result_is_saved_to_cache_winget_json | Passed |
| Nimbus.Ui.Tests.WinGetCatalogTests.Missing_or_corrupt_cache_reads_as_null | Passed |
| Nimbus.Ui.Tests.WinGetCatalogTests.Real_com_activation_never_throws_even_without_app_installer | Passed |

## 재현 방법

```powershell
pwsh -NoProfile -File build/build.ps1 -Clean
# 요약 표의 모든 단계가 '성공'이고 종료 코드 0이면 통과. trx는 artifacts\test-results\
```

참고: 이 PC에는 winget(앱 설치 관리자)이 없어 실제 COM 조회 경로는 실행되지 않았다. 활성화 실패 시 대체 경로만 실기로 확인했다(docs/guides/app-update.md 7절).
