# 테스트 환경 가이드: Win10·Win11 VM과 Windows Sandbox

roadmap.md M0 완료 기준 ②(Win10 22H2·Win11 25H2에서 상승 작업자 왕복)를 개인 환경에 맞게 줄인 절차다. 실제 실행 결과는 사람이 `elevation-manual-check.md`와 보고서에 채운다.

## 0. 단계 표기

| 표기 | 뜻 |
|---|---|
| **[자동]** | 스크립트가 알아서 하고 PASS/FAIL을 출력한다. |
| **[사람]** | 사람이 UAC 동의 화면·마법사·Hyper-V 관리자 화면을 직접 조작하거나 눈으로 확인한다. |

## 1. 어떤 환경을 쓸까

| | Hyper-V VM 2대 | Windows Sandbox |
|---|---|---|
| 대상 OS | Win10 22H2, Win11 25H2 각각 | **호스트와 같은 OS** (Win11 호스트면 Win11만) |
| 상태 유지 | 체크포인트로 복원 | 닫으면 전부 폐기 |
| 호스트 에디션 | Pro/Enterprise/Education | Pro/Enterprise/Education (Home 불가) |
| 용도 | **M0 기준 ②의 정식 확인** | 빠른 스모크 테스트(설치 → 왕복) |

Windows Sandbox는 호스트 OS와 같은 버전이므로 Win10 확인에는 쓸 수 없다. Win10 22H2는 Hyper-V VM이 필요하다. Sandbox 기본 사용자(`WDAGUtilityAccount`)는 관리자 계정이라 "표준 사용자 + 자격 증명 입력" 경로(체크리스트 1장 마지막 항목)도 확인할 수 없다.

## 2. Hyper-V VM 2대

### 2.1 호스트 준비 [사람]

1. Hyper-V 켜기(관리자 PowerShell, 재부팅 필요):
   ```powershell
   Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V -All
   ```
   호스트가 Pro/Enterprise/Education이고 BIOS 가상화가 켜져 있어야 한다.
2. Windows 10 22H2·Windows 11 25H2 설치 ISO를 준비한다. VM에 쓰는 라이선스·평가판 조건은 직접 확인한다.

### 2.2 VM 만들기 [사람]

Hyper-V 관리자 > 새로 만들기 > 가상 컴퓨터로 두 대를 만든다.

| 항목 | Win10 22H2 (`Nimbus-Win10`) | Win11 25H2 (`Nimbus-Win11`) |
|---|---|---|
| 세대 | 2 | 2 (보안 부팅 켬) |
| 메모리 | 4 GB 이상 | 4 GB 이상 |
| 디스크 | 60 GB 동적 | 64 GB 동적 |
| vTPM | 불필요 | 필요: 설정 > 보안 > 신뢰할 수 있는 플랫폼 모듈 사용 |
| 네트워크 | 기본 스위치 | 기본 스위치 |

계정은 **관리자 계정 1개**(UAC 동의 경로)를 만든다. 표준 사용자 + 자격 증명 경로까지 보려면 표준 사용자 계정을 하나 더 만든다.

### 2.3 게스트 준비와 체크포인트

1. [사람] Windows Update를 끝까지 적용하고 `winver`로 22H2 / 25H2를 확인한다.
2. [자동] 체크포인트 형식을 **표준**으로 바꾼다. 기본값인 프로덕션 체크포인트는 메모리 상태를 저장하지 않아 복원하면 VM이 꺼진 상태가 된다.
   ```powershell
   Set-VM -Name Nimbus-Win10 -CheckpointType Standard
   Set-VM -Name Nimbus-Win11 -CheckpointType Standard
   ```
3. [자동] 깨끗한 상태에서 이름 붙인 체크포인트를 만든다.
   ```powershell
   Checkpoint-VM -Name Nimbus-Win10 -SnapshotName clean-base
   Checkpoint-VM -Name Nimbus-Win11 -SnapshotName clean-base
   ```
4. [자동] 호스트에서 파일을 보낼 수 있게 게스트 서비스를 켠다(3.2).
   ```powershell
   Enable-VMIntegrationService -VMName Nimbus-Win10 -Name 'Guest Service Interface'
   ```

### 2.4 체크포인트 복원 절차

테스트마다 깨끗한 상태에서 시작하려고 복원한다. **복원하면 게스트의 `results\` 폴더도 사라지므로 먼저 결과를 호스트로 꺼낸다(3.3).**

- **Hyper-V 관리자 [사람]**: VM 선택 > 체크포인트 영역에서 `clean-base` 우클릭 > **적용**. 대화 상자에서 "체크포인트 만들고 적용"(현재 상태 보존) 또는 "적용"(되돌릴 수 없음)을 고른다.
- **PowerShell [자동]** (관리자):
  ```powershell
  Get-VMCheckpoint -VMName Nimbus-Win10                  # 목록 확인
  Restore-VMCheckpoint -VMName Nimbus-Win10 -Name clean-base -Confirm:$false
  Start-VM -Name Nimbus-Win10                            # 표준 체크포인트면 저장 상태로 복귀
  ```
- 체크포인트 파일(.avhdx)은 직접 지우지 말고 `Remove-VMCheckpoint`로 지운다.

## 3. 테스트 빌드 복사와 실행

### 3.1 호스트에서 만들기 [자동]

```powershell
build\build.ps1 -Installer      # 설치 파일(Release): artifacts\installer\Nimbus-Setup-<버전>-x64.exe
dotnet build Nimbus.slnx        # DevCli + 작업자(Debug): artifacts\bin\Nimbus.DevCli\debug\
```

DevCli 왕복은 Debug 구성 전용이다(`DevelopmentTrustVerifier`). 설치 파일은 Release 설치 확인(파일·trust-manifest)용이고, 왕복은 Debug 출력 폴더의 DevCli로 한다.

### 3.2 게스트로 복사

| 방법 | 명령 |
|---|---|
| 게스트 서비스 [자동] (2.3의 4단계 후, 파일 단위) | `Copy-VMFile -VMName Nimbus-Win11 -SourcePath <파일> -DestinationPath C:\Nimbus-Test\<파일> -FileSource Host -CreateFullPath` (폴더는 먼저 `Compress-Archive`로 zip) |
| PowerShell Direct [자동] | `$s = New-PSSession -VMName Nimbus-Win11 -Credential (Get-Credential)` 후 `Copy-Item -ToSession $s -Recurse <폴더> C:\Nimbus-Test\` |
| 확장 세션 복사·붙여넣기 [사람] | 가상 컴퓨터 연결 창에서 파일 복사·붙여넣기 |

복사할 구성:

```
C:\Nimbus-Test\
  Invoke-RoundTrip.ps1              (tests\System.Tests\)
  devcli\                           (artifacts\bin\Nimbus.DevCli\debug\ 전체)
  Nimbus-Setup-<버전>-x64.exe       (artifacts\installer\, 설치 확인 시)
```

### 3.3 게스트에서 실행하고 결과 꺼내기

게스트의 **일반(비상승) PowerShell**에서:

```powershell
cd C:\Nimbus-Test
Set-ExecutionPolicy -Scope Process Bypass
.\Invoke-RoundTrip.ps1 -SetupExe .\Nimbus-Setup-<버전>-x64.exe
```

| 단계 | 구분 | 내용 |
|---|---|---|
| 환경 기록 | [자동] | OS·빌드·관리자 여부 → `environment.json` |
| 설치 실행 | **[사람]** | 설치 파일의 UAC 동의 1회(`/VERYSILENT`) |
| 설치 확인 | [자동] | `%ProgramFiles%\Nimbus`의 `Nimbus.Ui.exe`·`Nimbus.Elevated.exe`·`trust-manifest.json` |
| 사용자 범위 왕복 | [자동] | `devcli startup roundtrip --scope user` |
| HKLM 더미 값 만들기 | **[사람]** | UAC 동의 |
| 시스템 범위 왕복 | **[사람]** | DevCli가 띄우는 UAC 동의 1회(취소 경로를 보려면 [아니요]) |
| HKLM 더미 값 정리 | **[사람]** | UAC 동의 |
| 작업자 잔존 확인 | [자동] | `Nimbus.Elevated` 프로세스가 없는지 |
| 결과 수집 | [자동] | `results\<컴퓨터>-<시각>\`에 transcript·summary.json·로그·사용자 이력 |

종료 코드: 0 = 통과, 1 = 실패, 2 = 사전 조건 오류. 자동 단계만 돌리려면 `-SkipMachine`, 설치를 건너뛰려면 `-SetupExe`를 생략한다.

**스크립트가 하지 않는 [사람] 확인**: `elevation-manual-check.md`를 직접 따른다. UAC 화면의 게시자 "알 수 없음" 표시(1장), 신뢰 검증 실패 변조 시험(3장), UI 강제 종료 시 작업자 종료(4장), 60초 유휴 종료(5장), 시스템 범위 세션 JSON·저널(6.3, 관리자만 읽을 수 있어 자동 수집하지 않음).

**결과 꺼내기 [자동]** (체크포인트 복원 전, 호스트에서):

```powershell
Copy-Item -FromSession $s -Recurse C:\Nimbus-Test\results .\vm-results\
```

`Copy-VMFile`은 호스트 → 게스트 방향만 되므로 게스트 → 호스트는 PowerShell Direct(`$s`는 3.2에서 만든 세션)를 쓴다.

## 4. Windows Sandbox 대안

### 4.1 켜기 [사람]

Pro/Enterprise/Education 호스트에서(관리자 PowerShell, 재부팅):

```powershell
Enable-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM -All
```

Home 에디션은 지원되지 않는다. 동시에 한 인스턴스만 실행된다.

### 4.2 `.wsb` 예시

호스트에 `C:\nimbus-sbx\`를 만들고 3.1의 산출물(`Invoke-RoundTrip.ps1`, `devcli\`, 설치 파일)을 둔다. 저장소 밖의 테스트 전용 폴더를 쓴다. `nimbus.wsb`:

```xml
<Configuration>
  <vGPU>Disable</vGPU>
  <Networking>Disable</Networking>
  <ClipboardRedirection>Enable</ClipboardRedirection>
  <MemoryInMB>4096</MemoryInMB>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>C:\nimbus-sbx</HostFolder>
      <SandboxFolder>C:\Nimbus-Test</SandboxFolder>
      <ReadOnly>false</ReadOnly>
    </MappedFolder>
  </MappedFolders>
  <LogonCommand>
    <Command>powershell.exe -NoExit -ExecutionPolicy Bypass -Command "cd C:\Nimbus-Test; .\Invoke-RoundTrip.ps1 -SetupExe (Get-ChildItem Nimbus-Setup-*.exe).FullName"</Command>
  </LogonCommand>
</Configuration>
```

- `ReadOnly`가 `false`인 이유: 결과(`results\`)가 호스트 폴더에 남아야 한다. 쓰기 가능 매핑의 변경은 Sandbox를 닫아도 남고 Sandbox 안의 앱이 호스트 폴더에 영향을 줄 수 있으므로 **이 테스트 전용 폴더만** 매핑한다.
- 매핑 폴더는 시작할 때 호스트에 이미 있어야 하고, 상대 경로는 지원되지 않는다.
- `LogonCommand`는 컨테이너 사용자(관리자 계정)로 실행된다. 복잡한 절차는 위처럼 스크립트로 넘긴다.
- 스크립트는 [사람] 단계마다 Enter를 기다린다. Enter 대기만 없애려면 `-NoPause`를 붙인다. UAC 동의는 여전히 사람이 눌러야 한다.
- 실행: `nimbus.wsb`를 더블클릭한다.

### 4.3 한계

- 호스트와 같은 OS만 확인된다(Win10 22H2 확인 불가).
- 닫으면 설치·레지스트리·로그가 모두 사라진다. 결과는 매핑 폴더에 남겨야 한다. 체크포인트 같은 복원 절차는 없고 다시 켜면 항상 새 상태다.
- 표준 사용자 + 자격 증명 경로는 확인할 수 없다.
- vGPU를 끄면 소프트웨어 렌더링(WARP)이라 UI가 느리다. 상승 작업자 왕복에는 영향이 없다.
- 네트워크를 끄면 Windows Update·웹 접근이 안 된다. 테스트에 필요 없으므로 끈 채로 둔다.

## 5. 결과 기록

| 환경 | OS 빌드 | 일시 | `summary.json` 결과 | 수동 체크리스트 | 비고 |
|---|---|---|---|---|---|
| Win10 22H2 VM | | | | | |
| Win11 25H2 VM | | | | | |
| Windows Sandbox | | | | | |

## 출처

확인일: 2026-12-11

- Windows Sandbox 개요(에디션 요건, 닫으면 폐기, 단일 인스턴스, Win11 22H2 이후 재시작 유지): https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-overview
- Windows Sandbox 구성 파일(.wsb) 옵션(vGPU·Networking·MappedFolders·LogonCommand·MemoryInMB): https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file
- Hyper-V 체크포인트(표준·프로덕션, `Checkpoint-VM`, `Restore-VMCheckpoint`, `Set-VM -CheckpointType`): https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/checkpoints

위 출처에서 확인하지 않은 내용(`Copy-VMFile`·PowerShell Direct, `Enable-WindowsOptionalFeature` 기능 이름, vTPM 설정)은 일반 지식이므로 처음 쓸 때 직접 확인한다.
