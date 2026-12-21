<#
.SYNOPSIS
  M2 성능 측정: 대용량 파일 탐색(NFR-P2), 예약 정리기 최대 작업 집합(NFR-P6), 앱 시작·메모리(NFR-P3·P5),
  앱 안 원클릭 스캔 시간(NFR-P1)을 재서 표로 출력한다.
.DESCRIPTION
  읽기 전용 측정이다. 시스템 설정을 바꾸지 않고 파일을 지우지 않는다(예약 정리기 측정만 임시 샌드박스 폴더에서 돌린다).
  결과는 docs/reports/m2-report.md 4절에 옮긴다. 각 측정은 -Skip* 스위치로 끌 수 있고, 전제(빌드 결과·UI 자동화)가
  없으면 그 항목은 오류 없이 '미측정(이유)'로 기록한다.

  1. 대용량 파일 탐색(NFR-P2): -LargeFileRoot(기본 사용자 프로필)를 읽기 전용으로 열거해 '첫 결과'(첫 -FirstResultFiles개 파일을
     본 시각)와 전체 시간, 파일 수, 측정 프로세스의 개인 메모리 증가를 잰다. 앱의 F-14 모듈이 쓰는 열거와 같은 방식(재분석 지점
     제외, 접근 불가 무시)의 근사치이며 앱 자체 값이 아니다. 기준(기준 PC A, 파일 30만 개): 총 60초 이하, 첫 결과 5초 이내.
  2. 예약 정리기(NFR-P6): build/measure-scheduled.ps1을 불러 최대 작업 집합 중앙값을 낸다(Debug AOT, 샌드박스 TEMP).
     기준 50MB 이하. Nimbus.Scheduled.exe가 없으면 -PublishScheduled로 먼저 publish한다.
  3. 앱 웜 시작·메모리(NFR-P3·P5): scripts/measure-m1.ps1과 같은 방식(프로세스 시작 → 주 창 핸들, -SettleSeconds 뒤 메모리).
     첫 회는 cold?, 이후는 warm. 기준: 웜 1500ms 이하, 콜드 3000ms 이하(재부팅 직후만 진짜 콜드), 개인 작업 집합 150MB 이하.
  4. 앱 안 원클릭 스캔(NFR-P1): 앱을 띄워 UI 자동화로 홈의 [지금 스캔] 버튼을 눌러 결과 머리글('정리 가능 …' / '… can be cleaned up', Flow_ResultsHeadline)이 나타날 때까지 잰다.
     스캔은 읽기 전용이다(적용 버튼은 누르지 않는다). 버튼·결과를 찾지 못하거나 -ScanTimeoutSeconds 안에 끝나지 않으면 '미측정'.
     기준(기준 PC A): 중앙값 30초 이하.
.PARAMETER AppPath
  Nimbus.Ui.exe 경로. 기본: artifacts\publish\Nimbus.Ui\release_win-x64, 없으면 %ProgramFiles%\Nimbus.
.PARAMETER ScheduledExe
  Nimbus.Scheduled.exe 경로(기본: measure-scheduled.ps1 기본값, Debug).
.PARAMETER LargeFileRoot
  대용량 탐색 측정 대상 폴더(기본 사용자 프로필).
.PARAMETER FirstResultFiles
  '첫 결과'로 보는 열거 파일 수(기본 100).
.PARAMETER Runs
  시작 시간·스캔 측정 횟수(기본 5).
.PARAMETER SettleSeconds
  창 표시 뒤 메모리를 재기 전 대기(기본 5초).
.PARAMETER ScanTimeoutSeconds
  원클릭 스캔 한 회 제한 시간(기본 120초).
.PARAMETER PublishScheduled
  예약 정리기 측정 전에 Debug AOT publish를 먼저 한다.
.PARAMETER CompleteOnboarding
  첫 실행 온보딩(S-01)이 떠 있으면 [건너뛰기]로 넘긴다. 앱 자신의 설정 파일(%LocalAppData%\Nimbus\settings.json)에 '온보딩 완료'가
  저장되는 유일한 쓰기이며 텔레메트리 동의는 켜지 않는다(기본 꺼짐). 기본은 끔: 온보딩이 떠 있으면 NFR-P1을 '미측정'으로 기록한다.
.PARAMETER OutFile
  결과를 JSON으로도 저장할 경로(선택).
#>
[CmdletBinding()]
param(
    [string]$AppPath,
    [string]$ScheduledExe,
    [string]$LargeFileRoot = $env:USERPROFILE,
    [int]$FirstResultFiles = 100,
    [int]$Runs = 5,
    [int]$SettleSeconds = 5,
    [int]$ScanTimeoutSeconds = 120,
    [switch]$PublishScheduled,
    [switch]$SkipLargeFile,
    [switch]$SkipScheduled,
    [switch]$SkipStartup,
    [switch]$SkipScan,
    [switch]$CompleteOnboarding,
    [string]$OutFile
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$mb = { param($b) [math]::Round($b / 1MB, 1) }
$median = {
    param($values)
    $s = @($values | Where-Object { $null -ne $_ } | Sort-Object)
    if ($s.Count -eq 0) { return $null }
    $s[[int][math]::Floor(($s.Count - 1) / 2)]
}
$os = Get-CimInstance Win32_OperatingSystem
$cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
$result = [ordered]@{
    measuredAt = (Get-Date).ToString('s')
    os = [Environment]::OSVersion.VersionString
    pc = [ordered]@{ computer = $env:COMPUTERNAME; cpu = $cpu; ramGB = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1); referencePcA = $false }
    largeFile = $null; scheduled = $null; startup = $null; scan = $null
}
Write-Host ("측정 시각 {0}, {1}, {2}, RAM {3}GB (기준 PC A 아님: 값은 참고용)" -f $result.measuredAt, $result.os, $cpu, $result.pc.ramGB)

if (-not $AppPath) {
    $published = Join-Path $repoRoot 'artifacts\publish\Nimbus.Ui\release_win-x64\Nimbus.Ui.exe'
    $installed = Join-Path $env:ProgramFiles 'Nimbus\Nimbus.Ui.exe'
    $AppPath = if (Test-Path $published) { $published } else { $installed }
}
$appFound = Test-Path -LiteralPath $AppPath

# --- 1. 대용량 파일 탐색 (NFR-P2) -------------------------------------------------
Write-Host "`n== 대용량 파일 탐색 (NFR-P2: 총 60초, 첫 결과 5초, 개인 메모리 300MB 이하) ==" -ForegroundColor Cyan
if ($SkipLargeFile) {
    $result.largeFile = [ordered]@{ status = '미측정'; reason = '-SkipLargeFile' }
} elseif (-not (Test-Path -LiteralPath $LargeFileRoot)) {
    $result.largeFile = [ordered]@{ status = '미측정'; reason = "대상 폴더 없음: $LargeFileRoot" }
} else {
    [GC]::Collect()
    $before = [Diagnostics.Process]::GetCurrentProcess().PrivateMemorySize64
    $opt = [IO.EnumerationOptions]@{ RecurseSubdirectories = $true; IgnoreInaccessible = $true; AttributesToSkip = [IO.FileAttributes]::ReparsePoint }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $count = 0; $bytes = 0L; $firstMs = $null; $peak = $before
    foreach ($f in ([IO.DirectoryInfo]$LargeFileRoot).EnumerateFiles('*', $opt)) {
        $count++; $bytes += $f.Length
        if ($null -eq $firstMs -and $count -ge $FirstResultFiles) { $firstMs = [int]$watch.ElapsedMilliseconds }
        if (($count % 20000) -eq 0) { $peak = [math]::Max($peak, [Diagnostics.Process]::GetCurrentProcess().PrivateMemorySize64) }
    }
    $watch.Stop()
    if ($null -eq $firstMs) { $firstMs = [int]$watch.ElapsedMilliseconds }
    $result.largeFile = [ordered]@{
        status = '측정'; root = $LargeFileRoot; files = $count; sizeGB = [math]::Round($bytes / 1GB, 2)
        firstResultMs = $firstMs; totalMs = [int]$watch.ElapsedMilliseconds; privateMemoryGrowthMB = (& $mb ($peak - $before))
        note = '열거만 잰 근사치(앱의 상위 N 선별·점진 전송 제외). 30만 개 미만이면 NFR-P2 데이터 세트와 다르다'
    }
    Write-Host ("{0}: {1}개, {2}GB, 첫 결과({3}개) {4}ms, 전체 {5}ms, 개인 메모리 증가 {6}MB" -f $LargeFileRoot, $count,
        $result.largeFile.sizeGB, $FirstResultFiles, $firstMs, $result.largeFile.totalMs, $result.largeFile.privateMemoryGrowthMB)
}

# --- 2. 예약 정리기 (NFR-P6) -----------------------------------------------------
Write-Host "`n== 예약 정리기 최대 작업 집합 (NFR-P6: 50MB 이하) ==" -ForegroundColor Cyan
if ($SkipScheduled) {
    $result.scheduled = [ordered]@{ status = '미측정'; reason = '-SkipScheduled' }
} else {
    try {
        $json = Join-Path ([IO.Path]::GetTempPath()) ("measure-scheduled-" + [Guid]::NewGuid().ToString('N') + '.json')
        $args2 = @{ Runs = $Runs; Json = $json }
        if ($ScheduledExe) { $args2.ExePath = $ScheduledExe }
        if ($PublishScheduled) { $args2.Publish = $true }
        & (Join-Path $repoRoot 'build\measure-scheduled.ps1') @args2 | Out-Host
        $s = Get-Content -LiteralPath $json -Raw | ConvertFrom-Json
        Remove-Item -LiteralPath $json -Force -ErrorAction SilentlyContinue
        $result.scheduled = [ordered]@{ status = '측정'; medianMB = $s.medianMB; minMB = $s.minMB; maxMB = $s.maxMB; limitMB = $s.limitMB; verdict = $s.verdict; exe = $s.exe; runs = $s.runs }
    } catch {
        $result.scheduled = [ordered]@{ status = '미측정'; reason = $_.Exception.Message }
        Write-Host "미측정: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

# --- 3. 앱 시작·메모리 (NFR-P3·P5) -----------------------------------------------
Write-Host "`n== 앱 시작 시간·메모리 (NFR-P3 콜드 3000ms/웜 1500ms, NFR-P5 150MB) ==" -ForegroundColor Cyan
if ($SkipStartup) {
    $result.startup = [ordered]@{ status = '미측정'; reason = '-SkipStartup' }
} elseif (-not $appFound) {
    $result.startup = [ordered]@{ status = '미측정'; reason = "Nimbus.Ui.exe 없음: $AppPath (먼저 pwsh build/build.ps1)" }
    Write-Host $result.startup.reason -ForegroundColor Yellow
} else {
    Write-Host $AppPath
    $rows = for ($i = 1; $i -le $Runs; $i++) {
        $watch = [Diagnostics.Stopwatch]::StartNew()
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
    $rows | Format-Table -AutoSize | Out-Host
    $warmMedian = & $median ($rows | Where-Object { $_.Kind -eq 'warm' } | ForEach-Object { $_.WindowMs })
    $privMax = ($rows | Where-Object { $null -ne $_.PrivateMB } | Measure-Object PrivateMB -Maximum).Maximum
    $result.startup = [ordered]@{ status = '측정'; app = $AppPath; runs = @($rows); warmMedianMs = $warmMedian; maxPrivateMB = $privMax }
    Write-Host "웜 시작 중앙값: ${warmMedian}ms (기준 1500ms 이하), 개인 작업 집합 최대 ${privMax}MB (기준 150MB 이하)"
}

# --- 4. 앱 안 원클릭 스캔 (NFR-P1) -----------------------------------------------
Write-Host "`n== 원클릭 스캔 시간 (NFR-P1: 중앙값 30초 이하, 기준 PC A) ==" -ForegroundColor Cyan
if ($SkipScan) {
    $result.scan = [ordered]@{ status = '미측정'; reason = '-SkipScan' }
} elseif (-not $appFound) {
    $result.scan = [ordered]@{ status = '미측정'; reason = "Nimbus.Ui.exe 없음: $AppPath" }
    Write-Host $result.scan.reason -ForegroundColor Yellow
} else {
    try {
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
        $scanNames = @('지금 스캔', 'Scan now')          # Home_ScanButton (ko/en)
        $skipNames = @('건너뛰기', 'Skip')                # 온보딩 [건너뛰기] (ko/en)
        $resultText = { param($root) $cond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty, [Windows.Automation.ControlType]::Text); foreach ($t in $root.FindAll([Windows.Automation.TreeScope]::Descendants, $cond)) { $n = $t.Current.Name; if ($n -like '정리 가능*' -or $n -like '*can be cleaned up') { return $true } }; return $false }   # Flow_ResultsHeadline (ko/en)
        $findByName = {
            param($root, $names)
            foreach ($n in $names) {
                $cond = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $n)
                $e = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $cond)
                if ($e) { return $e }
            }
            return $null
        }
        $times = @()
        $failures = @()
        for ($i = 1; $i -le $Runs; $i++) {
            $p = Start-Process -FilePath $AppPath -PassThru
            try {
                $wait = [Diagnostics.Stopwatch]::StartNew()
                $win = $null
                while ($wait.Elapsed.TotalSeconds -lt 30 -and -not $win) {
                    $p.Refresh()
                    if ($p.HasExited) { break }
                    if ($p.MainWindowHandle -ne [IntPtr]::Zero) { $win = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle) } else { Start-Sleep -Milliseconds 50 }
                }
                if (-not $win) { $failures += "[$i회차] " + '주 창을 얻지 못함'; continue }
                $btn = $null
                $skipped = $false
                while ($wait.Elapsed.TotalSeconds -lt 30 -and -not $btn) {
                    $btn = & $findByName $win $scanNames
                    if (-not $btn -and $CompleteOnboarding -and -not $skipped) {
                        $skip = & $findByName $win $skipNames
                        if ($skip) { $skip.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke(); $skipped = $true }
                    }
                    if (-not $btn) { Start-Sleep -Milliseconds 100 }
                }
                if (-not $btn) {
                    $seen = @($win.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.Name } | Select-Object -First 8 | ForEach-Object { $_.Current.Name })
                    Write-Host ("[{0}회차] 창 요소(앞 8개): {1}" -f $i, ($seen -join ' | '))
                }
                if (-not $btn) { $failures += "[$i회차] " + '홈의 [지금 스캔] 버튼을 UI 자동화로 찾지 못함(첫 실행 온보딩 화면이 떠 있으면 -CompleteOnboarding, 안전 모드일 수도 있음)'; continue }
                $watch = [Diagnostics.Stopwatch]::StartNew()
                $btn.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
                $done = $false
                while ($watch.Elapsed.TotalSeconds -lt $ScanTimeoutSeconds) {
                    if (& $resultText $win) { $done = $true; break }
                    Start-Sleep -Milliseconds 50
                }
                if (-not $done) { $failures += "[$i회차] " + "스캔이 ${ScanTimeoutSeconds}초 안에 끝나지 않았거나 결과 화면을 찾지 못함"; continue }
                $times += [int]$watch.ElapsedMilliseconds
            } finally {
                $p.Refresh()
                if (-not $p.HasExited) { $p.CloseMainWindow() | Out-Null; if (-not $p.WaitForExit(5000)) { $p.Kill() } }
            }
        }
        if ($times.Count -eq 0) {
            $reason = if ($failures.Count) { $failures -join ' / ' } else { '측정 회차 없음' }
            $result.scan = [ordered]@{ status = '미측정'; reason = $reason; completedRuns = 0; scanMs = $times }
            Write-Host "미측정: $reason" -ForegroundColor Yellow
        } else {
            $m = & $median $times
            $result.scan = [ordered]@{ status = '측정'; scanMs = $times; medianMs = $m; note = '[지금 스캔] 클릭 → 결과 머리글 표시까지. 읽기 전용, 적용 안 함'; failedRuns = @($failures) }
            Write-Host ("스캔 {0}회: {1} ms, 중앙값 {2}ms (기준 30000ms 이하)" -f $times.Count, ($times -join ', '), $m)
        }
    } catch {
        $result.scan = [ordered]@{ status = '미측정'; reason = $_.Exception.Message }
        Write-Host "미측정: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

if ($OutFile) { $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $OutFile -Encoding UTF8; Write-Host "저장: $OutFile" }
