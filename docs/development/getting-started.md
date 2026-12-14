> **기준 시점: 2026-12 (작성일 2026-12-11). 코드·스크립트의 현재 상태(RO-46 브랜치)를 기준으로 썼다. 실행 결과 수치는 적지 않았고, 이 환경에서 직접 실행해 확인하지 못한 명령은 해당 스크립트의 도움말과 코드를 읽고 옮겼다.**

# 개발 시작 가이드

Nimbus(개인용 Windows 최적화 도구)를 처음 빌드하고 모듈을 추가하는 사람을 위한 안내다. 설계 배경은 [docs/README.md](../README.md)의 문서 색인을 따른다.

## 목차

1. [필요 도구](#1-필요-도구)
2. [빌드·테스트](#2-빌드테스트)
3. [정의 파일 서명 키 생성](#3-정의-파일-서명-키-생성)
4. [개발 모드 상승 테스트](#4-개발-모드-상승-테스트)
5. [프로젝트 구조](#5-프로젝트-구조)
6. [새 모듈 추가 절차](#6-새-모듈-추가-절차)

---

## 1. 필요 도구

| 도구 | 용도 | 비고 |
|---|---|---|
| **.NET 10 SDK** | 빌드·테스트·publish | `global.json`이 10.0.100 이상 10.0.x 기능 밴드를 고정한다. `dotnet --version`으로 확인 |
| **Inno Setup 6** | 설치 파일(`build.ps1 -Installer`) | `ISCC.exe`가 필요하다. 없으면 `-Installer` 단계만 건너뛴다. 6.x 최신 패치 권장(security-and-release.md 2.3절) |
| **PowerShell 7** (`pwsh`) | `build/*.ps1` 실행 | 스크립트가 `#requires -Version 7.0`을 쓴다. Windows PowerShell 5.1로는 실행되지 않는다 |
| Visual Studio C++ 빌드 도구 | Native AOT publish(`Nimbus.Elevated`·`Nimbus.Scheduled`) | "C++를 사용한 데스크톱 개발" 워크로드. 단위 테스트만 돌릴 때는 필요 없다 |
| Hyper-V 또는 Windows Sandbox | 실기 확인(선택) | [docs/testing/vm-setup.md](../testing/vm-setup.md) |

- OS는 Windows 10 22H2 이상 x64다. ARM64는 교차 publish가 되는지만 확인한다(`build.ps1 -Arm64`).
- 원격 CI는 쓰지 않는다. 빌드·테스트·설치 파일은 모두 로컬 스크립트로 만들고 **결과물(`artifacts/`, 설치 파일)은 커밋하지 않는다**.

## 2. 빌드·테스트

IDE 없이 명령줄만으로 된다. 저장소 루트에서 실행한다.

```powershell
dotnet build Nimbus.slnx -c Release   # 경고 0건이어야 한다(TreatWarningsAsErrors)
dotnet test Nimbus.slnx               # xUnit v3 + Microsoft.Testing.Platform
```

전체 파이프라인(restore → build → test → publish → `trust-manifest.json` → 요약)은 스크립트로 한다.

```powershell
pwsh build/build.ps1                 # x64 전체 파이프라인. 한 단계라도 실패하면 0이 아닌 종료 코드
pwsh build/build.ps1 -SkipTests      # 테스트 생략
pwsh build/build.ps1 -Smoke:$false # 앱 시작 연기 검사(smoke) 끄기
pwsh build/build.ps1 -Arm64          # win-arm64 교차 publish(테스트는 건너뜀)
pwsh build/build.ps1 -Sbom           # CycloneDX SBOM 추가
pwsh build/build.ps1 -Installer      # Inno Setup 설치 파일(ISCC 필요)
pwsh build/verify-release-no-dev-mode.ps1   # Release 산출물에 개발 모드 코드가 없는지 검사
```

**smoke 단계(앱 시작 연기 검사)**: publish·manifest 다음에 `Nimbus.Ui.exe`를 실제로 실행해 주 창 핸들이 10초 안에 생기는지 확인하고 종료한다(`build/smoke-app.ps1`, 창 감지는 `scripts/measure-m1.ps1`과 같은 방식). 단위 테스트가 통과해도 XAML 바인딩 오류로 시작하자마자 죽는 경우(m1-report 위험 3)를 잡는다. 창이 뜨지 않거나 앱이 먼저 끝나면 단계가 실패해 `build.ps1`이 0이 아닌 종료 코드를 반환한다. 기본으로 켜져 있고, 화면이 없는 환경 등에서는 `-Smoke:$false`로 끈다. ARM64 교차 빌드는 실행할 수 없어 자동으로 건너뛴다. 스크립트만 따로 돌릴 수도 있다: `pwsh build/smoke-app.ps1 [-AppPath <exe>] [-TimeoutSeconds 10]`.

테스트 쪽에서는 `tests/Nimbus.Ui.Tests/MainWindowSmokeTests.cs`가 STA 스레드에서 실제 구성(`AppComposition`·`ShellComposition`)의 `ShellViewModel`로 `MainWindow`를 만들고 `PageId` 전체를 순회하며 창 표시 없이 Measure/Arrange를 돈다. 바인딩 오류는 `PresentationTraceSources` 수신기로 모아 실패로 처리하므로, M2에서 `PageId`가 늘어나면 새 페이지도 자동으로 검사된다. 위반 샘플 테스트(`Run.Text` TwoWay 바인딩)로 이 검사가 실제로 실패를 잡는지 확인한다.

- 산출물 위치: `artifacts/test-results/*.trx`, `artifacts/publish/<프로젝트>/release_<rid>/`, `artifacts/installer/`. 매개변수 표는 저장소 [README.md](../../README.md)에 있다.
- 서명 단계는 없다(개인용, [ADR-001](../design/decisions/adr-001-unsigned-trust-model.md)). 대신 publish 직후 SHA-256 허용 목록(`trust-manifest.json`)을 만든다. 나중에 서명을 넣는다면 그 목록을 만들기 **전**이다(서명하면 해시가 바뀐다).
- 일부 테스트는 실제 레지스트리·프로세스를 쓴다(`*RealRegistry*`). 가짜 OS를 쓰는 테스트는 `Nimbus.Testing.Fakes`를 쓴다.

## 3. 정의 파일 서명 키 생성

정의 파일(`data/definitions/*.json`)은 ECDSA P-256으로 서명한다(Authenticode 코드 서명과는 별개이며 유지한다). **개인 키는 로컬에서만 만들고 절대 커밋하지 않는다.** `keys/`, `*.pem`, `*.private.*`는 `.gitignore`에 들어 있다.

```powershell
pwsh build/new-definition-key.ps1                  # keys\defs-<연도>a.private.pem / .public.txt 생성
pwsh build/new-definition-key.ps1 -KeyId defs-2026b
```

1. 스크립트가 `keys\<KeyId>.private.pem`(개인 키)과 `keys\<KeyId>.public.txt`(공개 키 Base64)를 만들고 코드에 넣을 항목을 출력한다.
2. 출력된 공개 키를 `src/Nimbus.Definitions/DefinitionKeyRing.cs`의 `Production` 사전(`keyId` → 공개 키 Base64)에 추가한다. **공개 키만** 코드에 넣는다.
3. 정의 파일에 서명한다.

   ```powershell
   pwsh build/sign-definitions.ps1 -KeyId defs-2026a        # data\definitions\*.json 전부
   pwsh build/sign-definitions.ps1 -KeyId defs-2026a -Path data\definitions\cleanup-rules.json
   ```
4. 개인 키는 암호 보호해 PC 밖에도 1부 백업한다. **키를 잃으면** 새 키 쌍을 만들고 새 공개 키로 앱을 다시 빌드·설치한 뒤 정의 파일을 다시 서명해야 한다. 앱은 검증에 실패하면 마지막 정상 정의(또는 내장 기본 정의)로 계속 동작한다(ADR-001 3.6절).

## 4. 개발 모드 상승 테스트

상승 작업자(`Nimbus.Elevated`)는 Release에서는 `%ProgramFiles%\Nimbus\` 아래 파일만 실행한다. 개발 중에는 Debug 빌드의 `DevelopmentTrustVerifier`가 `artifacts\` 빌드 출력 폴더의 작업자를 받아들인다. **이 코드는 `#if DEBUG`로 Release에 들어가지 않는다**(`verify-release-no-dev-mode.ps1`이 검사). 개발 모드에서도 PID·세션·토큰 검사는 그대로 적용된다.

### 4.1 자동 테스트

```powershell
dotnet test tests/Nimbus.Ipc.Tests          # 파이프 인증 실패 케이스
dotnet test tests/Nimbus.Elevated.Tests     # 작업자 명령 처리
dotnet test tests/Nimbus.Modules.Tests      # 모듈 왕복(가짜 OS)
```

### 4.2 UAC를 포함한 실기 확인(DevCli)

UAC 동의 화면은 사람이 눌러야 한다. 시스템 범위(HKLM) 시작 프로그램 변경·롤백 왕복을 `tools/Nimbus.DevCli`로 확인한다. 이름이 `NimbusDevDummy.`로 시작하는 더미 값만 건드린다.

```powershell
dotnet build Nimbus.slnx                                   # Debug: DevCli + 작업자가 함께 빌드된다
$devcli = 'artifacts\bin\Nimbus.DevCli\debug\Nimbus.DevCli.exe'

# 관리자 권한 터미널에서 더미 값 만들기
& $devcli startup seed-machine --name NimbusDevDummy.manual1

# 일반(비상승) 터미널에서 왕복. UAC 화면이 1회 뜬다
& $devcli startup roundtrip --scope machine --name NimbusDevDummy.manual1
```

- 사용자 범위(HKCU)는 UAC 없이 `--scope user`로 된다.
- 체크리스트와 기대 결과: [elevation-manual-check.md](../testing/elevation-manual-check.md) 6장.
- 격리된 환경(VM·Sandbox)에서 Win10·Win11을 확인하는 방법: [vm-setup.md](../testing/vm-setup.md), `tests/System.Tests/Invoke-RoundTrip.ps1`. 실행 결과는 사람이 보고서에 채운다.
- Release 설치 경로(허용 목록·ACL) 확인은 설치 파일을 만들어(`build.ps1 -Installer`) 설치한 뒤 같은 체크리스트의 1~5장을 따른다.

## 5. 프로젝트 구조

아키텍처 설명은 [architecture.md 8장](../design/architecture.md)이 기준이다. 요약:

| 폴더 | 내용 |
|---|---|
| `src/Nimbus.Core` | 정책(보호 목록 L1·L2)·경로 정규화·IPC 계약·이력 모델·OS 인터페이스. OS를 직접 호출하지 않는다(AOT 호환) |
| `src/Nimbus.Platform.Windows` | Win32·레지스트리·`WinVerifyTrust`·파이프 보안·신뢰 검증 구현 |
| `src/Nimbus.Engine` | `IOptimizationModule`, 트랜잭션 실행기(`SessionRunner`), 항목 상태 머신, 중단 세션 복구 |
| `src/Nimbus.Engine.Generators` | `[Module]` 특성을 읽어 모듈 등록 코드를 만드는 소스 생성기 |
| `src/Nimbus.Storage` | 이력·저널 저장, 원자 쓰기, ACL 생성 |
| `src/Nimbus.Definitions` | 정의 파일 로더, ECDSA 검증, 버전 최고 기록 |
| `src/Nimbus.Ipc` | Named Pipe 서버·클라이언트, 인증 핸드셰이크 |
| `src/Modules/Nimbus.Modules.*` | 기능 모듈. M0에는 `Nimbus.Modules.Startup`(F-06)만 있다 |
| `src/Nimbus.Ui` · `Nimbus.Elevated` · `Nimbus.Scheduled` | WPF UI, 상승 작업자(Native AOT), 예약 정리기(Native AOT) |
| `tools/Nimbus.DevCli` | Debug 전용 개발 도구 |
| `tests/` | 프로젝트마다 `Nimbus.<이름>.Tests`, 공용 `Nimbus.Testing.Fakes`, 시스템 테스트 스크립트 `System.Tests` |
| `data/` | 정의 파일(`definitions/`)과 JSON Schema(`schemas/`) |
| `build/` · `installer/` | 로컬 빌드 스크립트 · Inno Setup 스크립트 |

**프로젝트 참조 규칙**은 `Nimbus.Architecture.Tests`가 검사한다. 어기면 테스트가 실패한다(요약: `Core`는 아무것도 참조하지 않고, 모듈은 `Ui`·`Ipc`·다른 모듈을 참조하지 않으며, `Elevated`·`Scheduled`는 `Ui`·WPF를 참조하지 않는다. 표는 architecture.md 8장).

## 6. 새 모듈 추가 절차

M1에서 모듈 15개 안팎을 더할 때 같은 순서를 따른다. 기준 구현은 `src/Modules/Nimbus.Modules.Startup`, 설계는 [modules.md](../design/modules.md)다.

1. **프로젝트 만들기**: `src/Modules/Nimbus.Modules.<이름>/`에 `Nimbus.Modules.Startup.csproj`를 본떠 csproj를 만들고 `Nimbus.slnx`의 `/src/`에 추가한다. 참조는 Core·Platform·Engine·Definitions까지만 한다.
2. **클래스에 `[Module]` 특성 붙이기**: `IOptimizationModule`을 구현하고 public 기본 생성자를 둔다. 소스 생성기가 모듈 레지스트리 코드를 만든다(동적 DLL 로드는 하지 않는다, AD-2).

   ```csharp
   [Module("F-06", "startup.approved", ModuleCategory.Startup, ElevationRequirement.Partial,
       RiskLevel.Low, RollbackKind.Full, 300, LockedOnManagedPc = true)]
   public sealed class StartupAppsModule : IOptimizationModule
   ```

   인자는 순서대로 기능 ID, 키, 범주, 권한 요구, 최대 위험도, 롤백 종류, 실행 순서다. 선택 속성: `Scopes`, `AllowedHosts`(기본 UI+상승, 예약 실행은 명시), `Schedulable`, `LockedOnManagedPc`, `ScanTimeoutSeconds`. `Descriptor`는 특성 값과 같아야 한다.
3. **Scan → Preview → Apply → Verify → Rollback 구현**: 변경은 반드시 `RollbackToken`과 변경 전 값 캡처를 거치고, 모든 OS 접근은 `ctx.Registry` 등 `Nimbus.Core.Platform`의 인터페이스로만 한다(테스트에서 가짜로 바꿀 수 있어야 한다). 대상은 허용 루트·정책 L1·L2 검사를 통과해야 한다.
4. **왕복 테스트 템플릿 쓰기**: `tests/Nimbus.Modules.Tests/`에 `Nimbus.Testing.Fakes.ModuleRoundTripTests<TModule>`을 상속한 클래스를 만든다. 기반 클래스가 Capture→Apply→Verify→Rollback 왕복과 원래 바이트 복원을 검사한다. 구현해야 할 것은 세 가지다.

   ```csharp
   public class MyModuleUserRoundTripTests : ModuleRoundTripTests<MyModule>
   {
       protected override MyModule CreateModule() => new();
       protected override void Seed(ModuleTestEnvironment env) { /* 가짜 레지스트리·파일에 시작 상태 심기 */ }
       protected override Selection CreateSelection(ScanResult scan) =>
           new([.. scan.Items.Select(i => i.TargetId)], new Dictionary<string, string>(), SelectionSource.Manual);
   }
   ```

   시스템 범위(상승) 모듈은 `Machine` 컨텍스트로 같은 왕복을 하나 더 만든다(`StartupAppsMachineRoundTripTests` 참고). 본보기는 `tests/Nimbus.Testing.Fakes.Tests/DummyModuleRoundTripTests.cs`다.
5. **추가 테스트**: 모듈 고유 규칙(보호 목록 제외 등)은 `StartupAppsModuleTests`처럼 따로 쓰고, 장애 주입(저널 기록 실패 시 적용 안 함, C5)은 `Nimbus.Engine.Tests`의 패턴을 따른다.
6. **상승이 필요한 모듈**이면 `Nimbus.Elevated`의 명령 화이트리스트(architecture.md 3.2.5절)에 열거형 명령을 더한다. 경로·레지스트리 키를 인수로 받지 않고 `targetId`를 작업자가 다시 해석한다.
7. **확인**: `dotnet build Nimbus.slnx -c Release`(경고 0건) → `dotnet test Nimbus.slnx` → `pwsh build/build.ps1`.
