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

## 폴더 구조

| 폴더 | 내용 |
|---|---|
| `src/` | 라이브러리·모듈·실행 파일(`Nimbus.Ui`, `Nimbus.Elevated`, `Nimbus.Scheduled`) |
| `tests/` | 단위 테스트 |
| `data/` | 정의 파일(`definitions/`)과 JSON Schema(`schemas/`) |
| `installer/`, `build/` | 설치 파일·빌드 스크립트(추후) |
| `docs/` | 기획·조사·설계 문서 |

프로젝트 참조 규칙은 [architecture.md 8장](docs/design/architecture.md)을 따른다. `Nimbus.Core`는 어떤 프로젝트도 참조하지 않는다.
