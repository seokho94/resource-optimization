<#
.SYNOPSIS
  VM·Windows Sandbox 안에서 실행하는 시스템 테스트 골격: 설치 -> DevCli 왕복 -> 결과 수집.
.DESCRIPTION
  docs/testing/vm-setup.md 의 절차에서 게스트(Win10 22H2 / Win11 25H2)에 복사한 뒤 실행한다.
  각 단계는 [자동] 또는 [사람]으로 표시한다. [사람] 단계는 UAC 동의 화면(또는 설치 마법사)을 사람이 눌러야 한다.

  1. [자동] 환경 기록          OS 빌드·에디션·관리자 여부
  2. [사람] 설치(선택)          -SetupExe 지정 시 Inno Setup 설치 파일을 /VERYSILENT 로 실행. UAC 1회.
  3. [자동] 설치 확인(선택)     %ProgramFiles%\Nimbus 의 필수 파일과 trust-manifest.json
  4. [자동] 사용자 범위 왕복    devcli startup roundtrip --scope user (UAC 없음)
  5. [사람] 시스템 범위 왕복    HKLM 더미 값 만들기(UAC) -> devcli startup roundtrip --scope machine(UAC) -> 정리(UAC)
  6. [자동] 결과 수집           로그·세션 JSON·summary.json 을 -ResultDir 에 모은다.

  DevCli 는 Debug 구성 전용이다(작업자가 빌드 출력 폴더의 DevCli 를 UI 로 받아들인다).
  따라서 -DevCliDir 은 호스트의 artifacts\bin\Nimbus.DevCli\debug 를 통째로 복사한 폴더여야 하고,
  작업자(Nimbus.Elevated.exe)도 같은 빌드 출력에서 찾는다. 설치 파일(Release)과는 별개 검증이다.
  종료 코드: 0 = 모두 통과, 1 = 하나 이상 실패, 2 = 사전 조건 오류.
.PARAMETER DevCliDir
  Nimbus.DevCli.exe 가 있는 폴더. 기본값: 이 스크립트가 있는 폴더 옆 devcli\
.PARAMETER SetupExe
  Nimbus-Setup-*.exe 경로. 생략하면 설치 단계(2·3)를 건너뛴다.
.PARAMETER ResultDir
  결과 폴더. 기본값: 이 스크립트 폴더의 results\<컴퓨터명>-<시각>
.PARAMETER DummyName
  HKLM 더미 Run 값 이름. 반드시 NimbusDevDummy. 로 시작해야 한다.
.PARAMETER SkipMachine
  시스템 범위(UAC) 단계를 건너뛴다. 자동 단계만 돌릴 때 쓴다.
.PARAMETER NoPause
  [사람] 단계 앞의 Enter 대기를 하지 않는다(Sandbox LogonCommand 같은 무인 실행용).
#>
[CmdletBinding()]
param(
    [string]$DevCliDir = (Join-Path $PSScriptRoot 'devcli'),
    [string]$SetupExe,
    [string]$ResultDir,
    [string]$DummyName = ('NimbusDevDummy.rt{0:HHmmss}' -f (Get-Date)),
    [switch]$SkipMachine,
    [switch]$NoPause
)

$ErrorActionPreference = 'Stop'

if ($DummyName -notlike 'NimbusDevDummy.*') {
    Write-Error "DummyName 은 'NimbusDevDummy.' 로 시작해야 합니다: $DummyName"; exit 2
}
$devcli = Join-Path $DevCliDir 'Nimbus.DevCli.exe'
if (-not (Test-Path -LiteralPath $devcli)) {
    Write-Error "Nimbus.DevCli.exe 를 찾지 못했습니다: $devcli (-DevCliDir 확인)"; exit 2
}
if ($SetupExe -and -not (Test-Path -LiteralPath $SetupExe)) {
    Write-Error "설치 파일이 없습니다: $SetupExe"; exit 2
}
if (-not $ResultDir) {
    $ResultDir = Join-Path $PSScriptRoot ('results\{0}-{1:yyyyMMdd-HHmmss}' -f $env:COMPUTERNAME, (Get-Date))
}
New-Item -ItemType Directory -Force -Path $ResultDir | Out-Null
Start-Transcript -Path (Join-Path $ResultDir 'transcript.txt') | Out-Null

$steps = [System.Collections.Generic.List[object]]::new()
function Add-Step([string]$Name, [string]$Kind, [string]$Status, [string]$Detail = '') {
    $steps.Add([pscustomobject]@{ step = $Name; kind = $Kind; status = $Status; detail = $Detail })
    $color = switch ($Status) { 'PASS' { 'Green' } 'FAIL' { 'Red' } default { 'Yellow' } }
    Write-Host ("{0,-6} [{1}] {2} {3}" -f $Status, $Kind, $Name, $Detail) -ForegroundColor $color
}
function Wait-Human([string]$Message) {
    Write-Host "`n>>> [사람] $Message" -ForegroundColor Cyan
    if (-not $NoPause) { [void](Read-Host '준비되면 Enter') }
}
# 관리자 권한으로 DevCli 를 실행한다(UAC 1회). 출력은 파일로 받아 돌려준다.
function Invoke-ElevatedDevCli([string[]]$CliArgs, [string]$LogName) {
    $log = Join-Path $ResultDir $LogName
    $cmd = "& '$devcli' $($CliArgs -join ' ') *> '$log'; exit `$LASTEXITCODE"
    $p = Start-Process -FilePath 'powershell.exe' -Verb RunAs -Wait -PassThru `
        -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $cmd
    if (Test-Path $log) { Get-Content $log | ForEach-Object { Write-Host "  | $_" } }
    return $p.ExitCode
}

try {
    # 1. [자동] 환경 기록
    $os = Get-CimInstance Win32_OperatingSystem
    $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')
    $env_ = [ordered]@{
        computer = $env:COMPUTERNAME; os = $os.Caption; build = $os.BuildNumber
        version = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion').DisplayVersion
        arch = $env:PROCESSOR_ARCHITECTURE; user = $env:USERNAME; processIsElevated = $isAdmin
    }
    $env_ | ConvertTo-Json | Set-Content (Join-Path $ResultDir 'environment.json') -Encoding UTF8
    Add-Step '환경 기록' '자동' 'PASS' "$($os.Caption) build $($os.BuildNumber)"
    if ($isAdmin) {
        Add-Step '비상승 프로세스 확인' '자동' 'SKIP' '관리자 터미널입니다. UAC 동의 화면이 뜨지 않아 6.2 확인이 무의미합니다. 일반 터미널에서 다시 실행하세요.'
    }

    # 2~3. 설치
    if ($SetupExe) {
        Wait-Human '설치 파일을 실행합니다. UAC 동의 화면(게시자: 알 수 없음)이 뜨면 [예]를 누르세요.'
        $p = Start-Process -FilePath $SetupExe -Wait -PassThru -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$(Join-Path $ResultDir 'setup.log')"
        Add-Step '설치 실행' '사람' ($(if ($p.ExitCode -eq 0) { 'PASS' } else { 'FAIL' })) "종료 코드 $($p.ExitCode)"

        $root = Join-Path $env:ProgramFiles 'Nimbus'
        $missing = @('Nimbus.Ui.exe', 'Nimbus.Elevated.exe', 'trust-manifest.json') | Where-Object { -not (Test-Path (Join-Path $root $_)) }
        Add-Step '설치 확인' '자동' ($(if ($missing) { 'FAIL' } else { 'PASS' })) ($(if ($missing) { "없음: $($missing -join ', ')" } else { $root }))
    } else {
        Add-Step '설치·설치 확인' '자동' 'SKIP' '-SetupExe 미지정'
    }

    # 4. [자동] 사용자 범위 왕복
    $out = & $devcli startup roundtrip --scope user 2>&1 | Tee-Object -FilePath (Join-Path $ResultDir 'roundtrip-user.txt')
    $out | ForEach-Object { Write-Host "  | $_" }
    Add-Step '사용자 범위 왕복' '자동' ($(if ($LASTEXITCODE -eq 0) { 'PASS' } else { 'FAIL' })) "종료 코드 $LASTEXITCODE"

    # 5. [사람] 시스템 범위 왕복
    if ($SkipMachine) {
        Add-Step '시스템 범위 왕복' '사람' 'SKIP' '-SkipMachine'
    } else {
        Wait-Human "HKLM 더미 값 '$DummyName' 을 만듭니다. UAC 동의 화면이 뜨면 [예]를 누르세요."
        $rc = Invoke-ElevatedDevCli @('startup', 'seed-machine', '--name', $DummyName) 'seed-machine.txt'
        Add-Step 'HKLM 더미 값 만들기' '사람' ($(if ($rc -eq 0) { 'PASS' } else { 'FAIL' })) "종료 코드 $rc"

        if ($rc -eq 0) {
            try {
                Wait-Human '시스템 범위 왕복을 시작합니다. DevCli 가 UAC 동의 화면을 1회 띄웁니다. [예]를 누르세요. (취소 경로를 보려면 [아니요])'
                $out = & $devcli startup roundtrip --scope machine --name $DummyName 2>&1 | Tee-Object -FilePath (Join-Path $ResultDir 'roundtrip-machine.txt')
                $code = $LASTEXITCODE
                $out | ForEach-Object { Write-Host "  | $_" }
                $pass = ($code -eq 0) -and ($out -match 'PASS')
                Add-Step '시스템 범위 왕복(UAC→파이프→변경→롤백)' '사람' ($(if ($pass) { 'PASS' } else { 'FAIL' })) "종료 코드 $code"
            } finally {
                Wait-Human "HKLM 더미 값을 정리합니다. UAC 동의 화면이 뜨면 [예]를 누르세요."
                $rc = Invoke-ElevatedDevCli @('startup', 'cleanup-machine', '--name', $DummyName) 'cleanup-machine.txt'
                Add-Step 'HKLM 더미 값 정리' '사람' ($(if ($rc -eq 0) { 'PASS' } else { 'FAIL' })) "종료 코드 $rc"
            }
        }
        # 작업자가 남아 있으면 실패(6.2 마지막 항목)
        $left = @(Get-Process -Name 'Nimbus.Elevated' -ErrorAction SilentlyContinue)
        Add-Step '작업자 프로세스 잔존 없음' '자동' ($(if ($left.Count -eq 0) { 'PASS' } else { 'FAIL' })) "$($left.Count)개"
    }
}
catch {
    Add-Step '스크립트 오류' '자동' 'FAIL' $_.Exception.Message
}
finally {
    # 6. [자동] 결과 수집
    foreach ($src in @(
            @{ Path = Join-Path $env:LOCALAPPDATA 'Nimbus\history'; Dest = 'user-history' },
            @{ Path = Join-Path $env:LOCALAPPDATA 'Nimbus\logs'; Dest = 'user-logs' },
            @{ Path = Join-Path $env:ProgramData 'Nimbus\logs'; Dest = 'machine-logs' })) {
        if (Test-Path $src.Path) {
            try { Copy-Item -LiteralPath $src.Path -Destination (Join-Path $ResultDir $src.Dest) -Recurse -Force -ErrorAction Stop }
            catch { Write-Host "수집 건너뜀: $($src.Path) ($($_.Exception.Message))" -ForegroundColor Yellow }
        }
    }
    # 시스템 범위 이력(%ProgramData%\Nimbus\history)은 관리자만 읽을 수 있어 자동 수집하지 않는다.
    # 관리자 터미널에서 docs/testing/elevation-manual-check.md 6.3 을 따라 확인하고 보고서에 적는다.
    $failed = @($steps | Where-Object status -eq 'FAIL').Count
    [ordered]@{ environment = $env_; failed = $failed; steps = $steps } | ConvertTo-Json -Depth 4 |
        Set-Content (Join-Path $ResultDir 'summary.json') -Encoding UTF8
    Write-Host "`n결과 폴더: $ResultDir  (실패 $failed 건)" -ForegroundColor Cyan
    Stop-Transcript | Out-Null
}
exit ([int]($failed -gt 0))
