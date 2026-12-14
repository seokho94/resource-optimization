<#
.SYNOPSIS
  publish된 Nimbus.Ui.exe를 실행해 주 창 핸들이 제한 시간 안에 생기는지 확인하고 종료한다(앱 시작 연기 검사).
.DESCRIPTION
  단위 테스트가 모두 통과해도 XAML 오류로 시작 직후 죽는 일을 잡는다(m1-report 위험 3).
  창 감지 방식은 scripts/measure-m1.ps1과 같다(MainWindowHandle 폴링). 창이 없거나 프로세스가 먼저 끝나면 종료 코드 1.
.PARAMETER AppPath
  Nimbus.Ui.exe 경로. 기본: artifacts\publish\Nimbus.Ui\release_win-x64\Nimbus.Ui.exe
.PARAMETER TimeoutSeconds
  주 창을 기다리는 시간. 기본 10초.
#>
[CmdletBinding()]
param(
    [string]$AppPath,
    [int]$TimeoutSeconds = 10
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $AppPath) { $AppPath = Join-Path $repoRoot 'artifacts\publish\Nimbus.Ui\release_win-x64\Nimbus.Ui.exe' }
if (-not (Test-Path -LiteralPath $AppPath)) { Write-Host "Nimbus.Ui.exe 를 찾지 못했습니다: $AppPath"; exit 1 }

$watch = [System.Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $AppPath -PassThru
$shown = $false
$exitedEarly = $false
try {
    while ($watch.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
        $p.Refresh()
        if ($p.HasExited) { $exitedEarly = $true; break }
        if ($p.MainWindowHandle -ne [IntPtr]::Zero) { $shown = $true; break }
        Start-Sleep -Milliseconds 20
    }
} finally {
    $p.Refresh()
    if (-not $p.HasExited) {
        $p.CloseMainWindow() | Out-Null
        if (-not $p.WaitForExit(5000)) { $p.Kill() }
    }
}

if ($shown) {
    Write-Host ("주 창 확인: {0} ms ({1})" -f [int]$watch.ElapsedMilliseconds, $AppPath)
    exit 0
}
if ($exitedEarly) { Write-Host "앱이 주 창 없이 종료되었습니다(종료 코드 $($p.ExitCode)). 시작 시 예외일 수 있습니다: $AppPath" }
else { Write-Host "$TimeoutSeconds 초 안에 주 창이 뜨지 않았습니다: $AppPath" }
exit 1
