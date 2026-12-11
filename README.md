# Nimbus

Windows 리소스 최적화 도구(개인용). 설계 문서는 [docs/README.md](docs/README.md)를 참고한다.

## 요구 사항

- Windows 10 22H2 이상 (x64)
- .NET 10 SDK (`global.json`이 10.0.100 이상 10.0.x 기능 밴드를 고정)

## 빌드·테스트

```powershell
dotnet build Nimbus.slnx -c Release   # 경고 0건이어야 한다 (TreatWarningsAsErrors)
dotnet test Nimbus.slnx               # xUnit v3 + Microsoft.Testing.Platform
```

빌드 산출물은 `artifacts/`에 모이며 커밋하지 않는다.

## 로컬 빌드 파이프라인 (`build/build.ps1`)

원격 CI 대신 쓰는 스크립트다. restore → build(Release, 경고=오류) → test(trx) → publish → trust-manifest.json → (선택) SBOM → 요약 순으로 실행하고, 한 단계라도 실패하면(테스트 실패 포함) 0이 아닌 종료 코드를 반환한다.

```powershell
pwsh build/build.ps1                 # x64 전체 파이프라인
pwsh build/build.ps1 -Arm64          # win-arm64 교차 publish (테스트는 건너뜀)
pwsh build/build.ps1 -Sbom           # CycloneDX SBOM 추가 생성
pwsh build/build.ps1 -Installer      # Inno Setup 설치 파일 생성 (ISCC 필요, 없으면 안내 후 건너뜀)
```

| 매개변수 | 설명 |
|---|---|
| `-Arm64` | x64 대신 `win-arm64`로 교차 publish. 실행할 수 없으므로 테스트는 건너뛴다. |
| `-Sbom` | CycloneDX(`dotnet tool`, `artifacts/tools`에 설치)로 `artifacts/sbom/`에 SBOM 생성. 첫 실행에는 NuGet 접근이 필요하다. |
| `-Installer` | 세 publish 결과를 `artifacts/stage/<rid>`에 합치고 설치 루트용 `trust-manifest.json`을 만든 뒤 `installer/setup.iss`를 ISCC로 컴파일해 `artifacts/installer/`에 만든다. 측정은 `build/measure-startup.ps1`, 보고서는 `docs/reports/poc-2-installer.md`. |
| `-SkipTests` | 테스트 단계를 건너뛴다. |
| `-Clean` | 시작 전에 `artifacts/`를 지운다. |
| `-Configuration` | 빌드 구성(기본 `Release`). |

산출물: `artifacts/test-results/*.trx`, `artifacts/publish/<프로젝트>/release_<rid>/`(`Nimbus.Ui` 자체 포함, `Nimbus.Elevated`·`Nimbus.Scheduled` AOT, 각 폴더에 `trust-manifest.json`). AOT publish에는 Visual Studio C++ 빌드 도구가 필요하다. Authenticode 서명 단계는 없으며(개인용), 넣을 자리는 스크립트 주석에 표시해 두었다.

## 폴더 구조

| 폴더 | 내용 |
|---|---|
| `src/` | 라이브러리·모듈·실행 파일(`Nimbus.Ui`, `Nimbus.Elevated`, `Nimbus.Scheduled`) |
| `tests/` | 단위 테스트 |
| `data/` | 정의 파일(`definitions/`)과 JSON Schema(`schemas/`) |
| `installer/`, `build/` | 설치 파일·빌드 스크립트(추후) |
| `docs/` | 기획·조사·설계 문서 |

프로젝트 참조 규칙은 [architecture.md 8장](docs/design/architecture.md)을 따른다. `Nimbus.Core`는 어떤 프로젝트도 참조하지 않는다.
