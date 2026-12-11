<#
.SYNOPSIS
  PoC 2 측정: 설치 파일 크기, 콜드 스타트 시간, 대시보드 메모리(NFR-P8·P3·P5). 결과를 표로 출력한다.
.DESCRIPTION
  - 설치 파일 크기: artifacts\installer\Nimbus-Setup-*.exe (없으면 건너뜀) + 스테이징 폴더 합계(설치 후 디스크 사용 추정).
  - 시작 시간·메모리: 설치된(또는 -AppPath로 지정한) Nimbus.Ui.exe 를 -Runs 회 실행해
    프로세스 시작 → MainWindow 표시(MainWindowHandle 확보)까지 시간과, 안정화 후 작업 집합(WS)·개인 작업 집합을 잰다.
  콜드 스타트는 재부팅 직후 첫 실행이 가장 정확하다. 같은 세션에서 반복하면 웜 스타트 값이다.
  첫 번째 실행을 '콜드', 이후를 '웜'으로 표기한다. 기준 PC A에서 재부팅 후 실행하고 결과를 보고서에 옮긴다.
  ETW 마커 기반 '첫 타일 렌더' 측정이 아니라 '주 창 표시' 근사치다(M0에는 대시보드 타일이 없음).
.PARAMETER AppPath
  Nimbus.Ui.exe 경로. 기본 %ProgramFiles%\Nimbus\Nimbus.Ui.exe, 없으면 artifacts 스테이징 폴더.
.PARAMETER Runs
  실행 횟수(기본 5).
.PARAMETER SettleSeconds
  창 표시 후 메모리를 재기 전 대기 시간(기본 5초).
#>
[CmdletBinding()]
param(
    [string]$AppPath,
    [int]$Runs = 5,
    [int]$SettleSeconds = 5
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$mb = { param($b) [math]::Round($b / 1MB, 1) }

# --- 설치 파일 크기 (NFR-P8: 60MB 이하) ---
Write-Host "`n== 설치 파일 크기 (NFR-P8 <= 60MB) ==" -ForegroundColor Cyan
$setups = @(Get-ChildItem (Join-Path $repoRoot 'artifacts\installer') -Filter 'Nimbus-Setup-*.exe' -ErrorAction SilentlyContinue)
if ($setups.Count -eq 0) { Write-Host '설치 파일 없음: build\build.ps1 -Installer 를 먼저 실행하세요.' -ForegroundColor Yellow }
foreach ($s in $setups) {
    $size = & $mb $s.Length
    Write-Host ("{0}  {1} MB  {2}" -f $s.Name, $size, $(if ($size -le 60) { '통과' } else { '초과' }))
}
$stage = Join-Path $repoRoot 'artifacts\stage\win-x64'
if (Test-Path $stage) {
    $total = (Get-ChildItem $stage -Recurse -File | Measure-Object Length -Sum).Sum
    $size = & $mb $total
    Write-Host ("설치 후 디스크 사용(스테이징 합계)  {0} MB  (NFR-P8: 200MB 이하) {1}" -f $size, $(if ($size -le 200) { '통과' } else { '초과' }))
}

# --- 시작 시간·메모리 ---
if (-not $AppPath) {
    $installed = Join-Path $env:ProgramFiles 'Nimbus\Nimbus.Ui.exe'
    $AppPath = if (Test-Path $installed) { $installed } else { Join-Path $stage 'Nimbus.Ui.exe' }
}
if (-not (Test-Path -LiteralPath $AppPath)) { Write-Host "`nNimbus.Ui.exe 를 찾지 못해 시작·메모리 측정을 건너뜁니다: $AppPath" -ForegroundColor Yellow; exit 0 }
Write-Host "`n== 시작 시간·메모리: $AppPath ==" -ForegroundColor Cyan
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
        $priv = (Get-Process -Id $p.Id -ErrorAction SilentlyContinue | ForEach-Object { & $mb $_.PrivateMemorySize64 })
        # 개인 작업 집합은 성능 카운터로 읽는다(NFR-P5).
        try {
            $name = (Get-Process -Id $p.Id).ProcessName
            $c = (Get-Counter "\Process V2(${name}:$($p.Id))\Working Set - Private" -ErrorAction Stop).CounterSamples[0].CookedValue
            $priv = & $mb $c
        } catch { }
        $p.CloseMainWindow() | Out-Null
        if (-not $p.WaitForExit(5000)) { $p.Kill() }
    }
    [pscustomobject]@{ Run = $i; Kind = $(if ($i -eq 1) { 'cold?' } else { 'warm' }); WindowMs = $startMs; WorkingSetMB = $ws; PrivateMB = $priv }
}
$rows | Format-Table -AutoSize
Write-Host 'NFR-P3: 콜드 3000ms 이하 / 웜 1500ms 이하,  NFR-P5: 개인 작업 집합 150MB 이하'
