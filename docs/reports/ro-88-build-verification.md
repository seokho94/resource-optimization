# RO-88 빌드 검증 기록 (F-14 대용량 파일 탐색·휴지통 이동)

인수 조건 "build/build.ps1이 경고 0·실패 0으로 끝난다"의 실행 근거다. 산출물(`artifacts\`)은 커밋하지 않으므로 아래 명령으로 다시 확인한다.

## 실행

- 날짜: 2026-12-13, 개발 PC(Windows 11 Pro 10.0.26300)
- 대상 커밋: `efc939c` ([RO-88] F-14 대용량 파일 탐색 모듈(LargeFilesModule)과 휴지통 이동 어댑터)
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean` (Release, win-x64, 경고=오류)
- 종료 코드: 0

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 |
| build | 성공, **경고 0개 · 오류 0개** |
| test | 성공, trx 12개, 856개 중 856개 통과(실패 0) |
| publish | 성공 (Nimbus.Ui · Nimbus.Elevated · Nimbus.Scheduled) |
| pe-flags | 성공 (Elevated·Scheduled `DependentLoadFlags=0x800`) |
| manifest | 성공 (trust-manifest.json 3개) |

테스트 수는 `artifacts\test-results\*.trx`의 `Counters`(total·passed·failed)를 합산한 값이다.

## agile/integration 병합 후 재실행

- 날짜: 2026-12-14, 같은 개발 PC
- 대상: `agile/integration`(`4470249`, RO-87 F-23 병합까지)을 이 브랜치에 병합한 결과
- 충돌: `Contexts.cs`·`ModuleHostContexts.cs`·`NativeMethods.txt`·`ModuleTestEnvironment.cs` 4개. 모두 양쪽이 서로 다른 항목을 추가한 충돌이라 두 쪽을 다 남겼다(F-14 `LargeFiles`·`RecycleBin`과 F-17 `Readiness`·F-22 `ManagedPc`·F-23 `DefragRunner` 등)
- 명령: `powershell -NoProfile -File build/build.ps1 -Clean`, 종료 코드 0
- build **경고 0개 · 오류 0개**, test trx 12개 971개 중 971개 통과(실패 0), publish·pe-flags·manifest 성공

## F-14 인수 조건별 테스트 (모두 통과)

| 인수 조건 | 테스트 |
|---|---|
| 상위 N 정렬 | `LargeFilesModuleTests.Top_files_are_sorted_by_size_and_limited_to_N` |
| 재분석 지점 미추적 | `LargeFilesModuleTests.Reparse_points_are_not_followed` |
| 온라인 전용 파일 용량 제외 | `LargeFilesModuleTests.Cloud_only_files_are_excluded_from_local_bytes_and_badged` |
| 시스템 폴더 묶음 처리 | `LargeFilesModuleTests.System_folders_are_aggregated_into_one_group_without_file_entries` |
| IFileSystemWriter·FileDispositionInfo 미참조 | `Nimbus.Architecture.Tests/LargeFilesNoPermanentDeleteTests` |
| 적용 전 변경 시 E_TARGET_CHANGED | `LargeFilesModuleTests.Apply_returns_target_changed_when_size_or_mtime_changed_since_scan` |
| NukeOnDelete=1 볼륨 이동 불가 | `LargeFilesModuleTests.Nuke_on_delete_removable_and_network_volumes_are_not_recyclable` |
| 이력에 파일 경로 없음 | `LargeFilesModuleTests.Session_history_records_counts_and_bytes_but_no_file_paths` |
