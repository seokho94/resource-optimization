<#
.SYNOPSIS
  Nimbus.Scheduled(Native AOT)의 작업 집합 최대값을 반복 측정해 중앙값을 낸다(NFR-P6: 50MB 이하, tech-stack.md 8.4절 4번).
.DESCRIPTION
  publish 폴더의 Nimbus.Scheduled.exe를 Runs회 실행하고, 종료 직후 프로세스 핸들로 PeakWorkingSetSize(= Process.PeakWorkingSet64)를 읽는다.
  이력과 설정은 임시 폴더로 돌려 실제 %LocalAppData%·%ProgramData%를 건드리지 않는다.
  -Publish를 주면 측정 전에 AOT publish를 먼저 수행한다. 결과는 콘솔에 출력하며 보고서(docseportspoc-4-scheduled.md)에는 사람이 옮겨 적는다.
  F-19 이후에는 실제 정리를 돌려 최대 작업 집합을 잰다: 임시 폴더(TEMP·LOCALAPPDATA·APPDATA)를 샌드박스로 돌리고 오래된 파일 -FileCount개를 채운 뒤 정리시킨다.
  Release 빌드는 설치 경로 밖에서 무결성 검사(ADR-001)에 걸려 아무것도 하지 않으므로, 측정은 Debug 빌드(-Configuration Debug, 기본값)로 하며 --ignore-conditions로 전원·유휴 검사를 건너뛴다.
  -Json으로 JSON 요약을 파일에 저장할 수 있다.
.PARAMETER ExePath
  측정할 실행 파일. 기본값은 artifacts\publish\Nimbus.Scheduled\release_<Rid>\Nimbus.Scheduled.exe.
.PARAMETER Runs
  반복 횟수(기본 5).
.PARAMETER LimitMB
  NFR-P6 목표(기본 50MB).
#>
[CmdletBinding()]
param(
    [string]$ExePath,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [int]$FileCount = 3000,
    [string]$Rid = 'win-x64',
    [int]$Runs = 5,
    [double]$LimitMB = 50,
    [switch]$Publish,
    [string]$Json
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

if ($Publish) {
    # ILCompiler(AOT)가 링커를 찾을 때 vswhere.exe를 PATH에서 찾는다(build.ps1과 같음).
    $vsInstallerDir = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    if (Test-Path $vsInstallerDir) { $env:PATH = "$vsInstallerDir;$env:PATH" }
    & dotnet publish (Join-Path $repoRoot 'src\Nimbus.Scheduled') -c $Configuration -r $Rid
    if ($LASTEXITCODE -ne 0) { throw "publish 실패 (exit $LASTEXITCODE)" }
}
if (-not $ExePath) { $ExePath = Join-Path $repoRoot "artifacts\publish\Nimbus.Scheduled\$($Configuration.ToLowerInvariant())_$Rid\Nimbus.Scheduled.exe" }
if (-not (Test-Path -LiteralPath $ExePath)) { throw "실행 파일이 없습니다: $ExePath (-Publish로 먼저 빌드하세요)" }

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class PeakMem {
    [StructLayout(LayoutKind.Sequential)]
    struct PMC { public uint cb, PageFaultCount; public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
        QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage; }
    [DllImport("psapi.dll", SetLastError = true)]
    static extern bool GetProcessMemoryInfo(IntPtr h, out PMC c, uint cb);
    public static long PeakWorkingSet(IntPtr h) {
        PMC c; c.cb = (uint)Marshal.SizeOf(typeof(PMC));
        if (!GetProcessMemoryInfo(h, out c, c.cb)) throw new System.ComponentModel.Win32Exception();
        return (long)c.PeakWorkingSetSize;
    }
}
'@

$tmp = Join-Path ([IO.Path]::GetTempPath()) ("nimbus-measure-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tmp | Out-Null
try {
    $samples = @()
    for ($i = 1; $i -le $Runs; $i++) {
        # 샌드박스: 실제 사용자 폴더를 건드리지 않도록 TEMP·LOCALAPPDATA·APPDATA를 돌리고 오래된 파일을 채운다(매 회차 새로).
        $box = Join-Path $tmp "box$i"
        $boxTemp = Join-Path $box 'temp'
        New-Item -ItemType Directory -Path $boxTemp, (Join-Path $box 'local'), (Join-Path $box 'roaming') -Force | Out-Null
        $old = (Get-Date).AddDays(-30)
        $payload = [byte[]]::new(16KB)
        for ($f = 0; $f -lt $FileCount; $f++) {
            $dir = Join-Path $boxTemp ('d' + ($f % 50))
            if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
            $file = Join-Path $dir "f$f.tmp"
            [IO.File]::WriteAllBytes($file, $payload)
            (Get-Item -LiteralPath $file).LastWriteTime = $old
        }

        $psi = [Diagnostics.ProcessStartInfo]::new($ExePath)
        $psi.ArgumentList.Add('--settings'); $psi.ArgumentList.Add((Join-Path $tmp 'scheduler.json'))
        $psi.ArgumentList.Add('--history-root'); $psi.ArgumentList.Add((Join-Path $tmp "history$i"))
        if ($Configuration -eq 'Debug') { $psi.ArgumentList.Add('--ignore-conditions') }
        $psi.Environment['TEMP'] = $boxTemp; $psi.Environment['TMP'] = $boxTemp
        $psi.Environment['LOCALAPPDATA'] = Join-Path $box 'local'; $psi.Environment['APPDATA'] = Join-Path $box 'roaming'
        $psi.UseShellExecute = $false
        $psi.RedirectStandardOutput = $true
        $p = [Diagnostics.Process]::Start($psi)
        $out = $p.StandardOutput.ReadToEnd().Trim()
        $p.WaitForExit()
        if ($p.ExitCode -ne 0) { throw "실행 $i 실패 (exit $($p.ExitCode))" }
        $peak = [PeakMem]::PeakWorkingSet($p.Handle)
        $p.Dispose()
        $samples += $peak
        '{0}회차: {1:N2} MB ({2})' -f $i, ($peak / 1MB), $out
    }
}
finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}

$sorted = $samples | Sort-Object
$mid = [int][math]::Floor($sorted.Count / 2)
$median = if ($sorted.Count % 2 -eq 1) { $sorted[$mid] } else { ($sorted[$mid - 1] + $sorted[$mid]) / 2 }
$medianMB = $median / 1MB
$verdict = if ($medianMB -le $LimitMB) { '통과' } else { '실패' }
$size = (Get-Item -LiteralPath $ExePath).Length
$os = Get-CimInstance Win32_OperatingSystem
$cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
$summary = [ordered]@{
    exe = $ExePath; exeSizeMB = [math]::Round($size / 1MB, 2); runs = $Runs
    peakWorkingSetMB = @($samples | ForEach-Object { [math]::Round($_ / 1MB, 2) })
    minMB = [math]::Round($sorted[0] / 1MB, 2); medianMB = [math]::Round($medianMB, 2); maxMB = [math]::Round($sorted[-1] / 1MB, 2)
    limitMB = $LimitMB; verdict = $verdict
    os = "$($os.Caption) $($os.Version)"; cpu = $cpu; ramGB = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
    measuredAt = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss zzz')
}
'중앙값 {0:N2} MB / 목표 {1} MB 이하 → {2}' -f $medianMB, $LimitMB, $verdict
if ($Json) { $summary | ConvertTo-Json | Set-Content -LiteralPath $Json -Encoding utf8 }
$summary
