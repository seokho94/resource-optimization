# RO-82 빌드 검증 기록

인수 조건 "build/build.ps1이 경고 0·실패 0으로 끝난다"의 실행 근거다. 리뷰 환경에서는 빌드를 실행할 수 없었으므로, 개발 PC에서 실행한 결과를 남긴다.

## 실행 조건

| 항목 | 값 |
|---|---|
| 실행일 | 2026-12-13 |
| 커밋 | `135adf2` ([RO-82] 앱 구성 연결 구현 커밋) |
| OS | Windows 11 Pro 10.0.26300 |
| .NET SDK | 10.0.405 |
| 명령 | `./build/build.ps1` (기본값: win-x64, Release) |

## 경고 0의 근거

- `Directory.Build.props`가 `TreatWarningsAsErrors=true`이고, build.ps1의 build 단계는 `dotnet build ... -warnaserror`로 실행한다. 경고가 하나라도 있으면 build 단계가 실패한다.
- 빌드 로그 집계: `: warning ` 0건, `: error ` 0건. MSBuild 요약은 `경고 0개`, `오류 0개`였다.

## 결과

| 단계 | 결과 |
|---|---|
| restore | 성공 (4.2s) |
| build | 성공 (108.1s) |
| test | 성공 (13.8s). 테스트 어셈블리 12개, 합계 797, 실패 0, 성공 797 |
| publish | 성공 (137.1s). Nimbus.Ui, Nimbus.Elevated, Nimbus.Scheduled |
| pe-flags | 성공. Nimbus.Elevated.exe, Nimbus.Scheduled.exe 모두 DependentLoadFlags=0x800 |
| manifest | 성공. 세 산출물 모두 trust-manifest.json 생성 |

스크립트 종료 코드: 0.

## 다시 확인하는 방법

```powershell
./build/build.ps1
```

요약 표의 모든 단계가 `성공`이고 종료 코드가 0이면 통과다. 테스트 결과(trx)는 `artifacts/test-results`에 생긴다.
