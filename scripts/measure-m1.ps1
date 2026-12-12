<#
.SYNOPSIS
  M1 성능 측정: 앱 시작 시간(NFR-P3), UI 메모리(NFR-P5), 스캔 시간(NFR-P1)을 재서 표로 출력한다.
.DESCRIPTION
  읽기 전용 측정이다. 시스템 설정을 바꾸지 않는다. 결과는 docs/reports/m1-report.md 5장에 옮긴다.

  1. 시작 시간·메모리: Nimbus.Ui.exe를 -Runs 회 실행해 '프로세스 시작 → 주 창 표시'까지 시간과,
     -SettleSeconds 뒤의 작업 집합(WS)·개인 작업 집합을 잰다. 첫 실행을 cold?, 이후를 warm으로 표기한다
     (재부팅 직후 첫 실행이 진짜 콜드 스타트다). 주 창 표시는 '대시보드 첫 타일 렌더'의 근사치다.
  2. 스캔 시간: UI 앱이 실제 모듈 레지스트리에 연결되기 전에는(App.xaml.cs의 EmptyModuleOrchestrator) 앱 안의
     원클릭 스캔(F-01)을 외부에서 잴 방법이 없다. 그래서 -ScanProxy로 참고용 대리 값만 낸다:
     F-02 사용자 TEMP 대상 폴더를 읽기 전용으로 열거한 시간(파일 수·크기 합계 포함). NFR-P1 판정 값이 아니다.
  3. 판정 기준(feature-spec.md 4.1절): 콜드 시작 3000ms 이하, 웜 1500ms 이하, 개인 작업 집합 150MB 이하,
     스캔 중앙값 30초 이하(기준 PC A).
.PARAMETER AppPath
  Nimbus.Ui.exe 경로. 기본: artifacts\publish\Nimbus.Ui\release_win-x64, 없으면 %ProgramFiles%\Nimbus.
.PARAMETER Runs
  시작 시간 측정 횟수(기본 5).
.PARAMETER SettleSeconds
  창 표시 뒤 메모리를 재기 전 대기(기본 5초).
.PARAMETER ScanProxy
  스캔 대리 값(사용자 TEMP 열거)도 잰다.
.PARAMETER OutFile
  결과를 JSON으로도 저장할 경로(선택).
#>
[CmdletBinding()]
param(
    [string]$AppPath,
    [int]$Runs = 5,
    [int]$SettleSeconds = 5,
    [switch]$ScanProxy,
    [string]$OutFile
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$mb = { param($b) [math]::Round($b / 1MB, 1) }
$result = [ordered]@{ measuredAt = (Get-Date).ToString('s'); os = [Environment]::OSVersion.VersionString; runs = @(); scanProxy = $null }

if (-not $AppPath) {
    $published = Join-Path $repoRoot 'artifacts\publish\Nimbus.Ui\release_win-x64\Nimbus.Ui.exe'
    $installed = Join-Path $env:ProgramFiles 'Nimbus\Nimbus.Ui.exe'
    $AppPath = if (Test-Path $published) { $published } else { $installed }
}

Write-Host "`n== 시작 시간·메모리 (NFR-P3 콜드 3000ms/웜 1500ms, NFR-P5 150MB) ==" -ForegroundColor Cyan
if (-not (Test-Path -LiteralPath $AppPath)) {
    Write-Host "Nimbus.Ui.exe 를 찾지 못했습니다: $AppPath  (먼저 pwsh build/build.ps1)" -ForegroundColor Yellow
} else {
    Write-Host $AppPath
    $rows = for ($i = 1; $i -le $Runs; $i++) {
        $watch = [System.Diagnostics.Stopwatch]::StartNew()
        $p = Start-Process -FilePath $AppPath -PassThru
        $shown = $false
        while ($watch.Elapsed.TotalSeconds -lt 30) {
            $p.Refresh()
            if ($p.HasExited) { break }
            if ($p.MainWindowHandle -ne [IntPtr]::Zero) { $shown = $true; break }
            Start-Sleep -Milliseconds 20
        }
        $startMs = if ($shown) { [int]$watch.ElapsedMilliseconds } else { $null }
        Start-Sleep -Seconds $SettleSeconds
        $p.Refresh()
        $ws = $null; $priv = $null
        if (-not $p.HasExited) {
            $ws = & $mb $p.WorkingSet64
            try {
                $name = (Get-Process -Id $p.Id).ProcessName
                $c = (Get-Counter "\Process V2(${name}:$($p.Id))\Working Set - Private" -ErrorAction Stop).CounterSamples[0].CookedValue
                $priv = & $mb $c
            } catch { $priv = $null }
            $p.CloseMainWindow() | Out-Null
            if (-not $p.WaitForExit(5000)) { $p.Kill() }
        }
        [pscustomobject]@{ Run = $i; Kind = $(if ($i -eq 1) { 'cold?' } else { 'warm' }); WindowMs = $startMs; WorkingSetMB = $ws; PrivateMB = $priv }
    }
    $rows | Format-Table -AutoSize
    $result.runs = @($rows)
    $warm = @($rows | Where-Object { $_.Kind -eq 'warm' -and $_.WindowMs } | ForEach-Object { $_.WindowMs } | Sort-Object)
    if ($warm.Count -gt 0) {
        $median = $warm[[int][math]::Floor(($warm.Count - 1) / 2)]
        Write-Host "웜 시작 중앙값: ${median}ms (기준 1500ms 이하)"
        $result['warmMedianMs'] = $median
    }
}

Write-Host "`n== 스캔 시간 (NFR-P1 중앙값 30초 이하) ==" -ForegroundColor Cyan
if ($ScanProxy) {
    $temp = [IO.Path]::GetTempPath()
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $count = 0; $bytes = 0L
    $opt = [IO.EnumerationOptions]@{ RecurseSubdirectories = $true; IgnoreInaccessible = $true; AttributesToSkip = [IO.FileAttributes]::ReparsePoint }
    foreach ($f in ([IO.DirectoryInfo]$temp).EnumerateFiles('*', $opt)) { $count++; $bytes += $f.Length }
    $watch.Stop()
    $result.scanProxy = [ordered]@{ target = $temp; files = $count; sizeMB = (& $mb $bytes); ms = [int]$watch.ElapsedMilliseconds }
    Write-Host ("[대리 값, NFR-P1 판정 아님] 사용자 TEMP 열거: {0}개, {1}MB, {2}ms" -f $count, (& $mb $bytes), [int]$watch.ElapsedMilliseconds)
} else {
    Write-Host '앱 안의 원클릭 스캔(F-01)은 UI에 실제 모듈이 연결되기 전이라 외부에서 잴 수 없습니다. -ScanProxy로 참고용 대리 값을 낼 수 있습니다.' -ForegroundColor Yellow
}

if ($OutFile) { $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutFile -Encoding UTF8; Write-Host "저장: $OutFile" }
