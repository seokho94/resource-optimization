<#
.SYNOPSIS
  AOT 산출 exe의 PE Load Config에서 DependentLoadFlags가 0x800(LOAD_LIBRARY_SEARCH_SYSTEM32)인지 검사한다(O-3).
.PARAMETER PublishRoot
  publish 결과 루트(기본 artifacts\publish).
.PARAMETER Rid
  런타임 식별자 폴더 접미사(기본 win-x64 → release_win-x64).
.PARAMETER Expected
  기대 값. 기본 0x800.
.PARAMETER Path
  publish 폴더 대신 검사할 exe 경로 목록.
#>
[CmdletBinding()]
param(
    [string]$PublishRoot = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\publish'),
    [string]$Rid = 'win-x64',
    [int]$Expected = 0x800,
    [string[]]$Path
)

$ErrorActionPreference = 'Stop'

function Get-DependentLoadFlags([string]$File) {
    $b = [System.IO.File]::ReadAllBytes($File)
    if ($b.Length -lt 0x40 -or $b[0] -ne 0x4D -or $b[1] -ne 0x5A) { throw "PE 파일이 아닙니다: $File" }
    $pe = [BitConverter]::ToInt32($b, 0x3C)
    if ([BitConverter]::ToUInt32($b, $pe) -ne 0x00004550) { throw "PE 서명이 없습니다: $File" }
    $numSections = [BitConverter]::ToUInt16($b, $pe + 6)
    $optSize = [BitConverter]::ToUInt16($b, $pe + 20)
    $opt = $pe + 24
    $magic = [BitConverter]::ToUInt16($b, $opt)
    $is64 = $magic -eq 0x20B
    if (-not $is64 -and $magic -ne 0x10B) { throw "알 수 없는 optional header: $File" }
    $ddBase = $opt + $(if ($is64) { 112 } else { 96 })
    $lcRva = [BitConverter]::ToUInt32($b, $ddBase + 10 * 8)   # IMAGE_DIRECTORY_ENTRY_LOAD_CONFIG
    if ($lcRva -eq 0) { return $null }
    # RVA → 파일 오프셋
    $sec = $opt + $optSize
    $off = $null
    for ($i = 0; $i -lt $numSections; $i++) {
        $s = $sec + 40 * $i
        $vsize = [BitConverter]::ToUInt32($b, $s + 8); $va = [BitConverter]::ToUInt32($b, $s + 12)
        $raw = [BitConverter]::ToUInt32($b, $s + 20)
        if ($lcRva -ge $va -and $lcRva -lt $va + [Math]::Max($vsize, 1)) { $off = [int]($lcRva - $va + $raw); break }
    }
    if ($null -eq $off) { throw "Load Config RVA를 구역에서 찾지 못했습니다: $File" }
    $size = [BitConverter]::ToUInt32($b, $off)
    $dlfOffset = if ($is64) { 0x4E } else { 0x3A }   # DependentLoadFlags 필드 위치(Load Config 시작 기준)
    if ($size -lt $dlfOffset + 2) { return $null }
    return [int][BitConverter]::ToUInt16($b, $off + $dlfOffset)
}

if (-not $Path) {
    $Path = foreach ($n in 'Nimbus.Elevated', 'Nimbus.Scheduled') {
        Join-Path $PublishRoot "$n\release_$Rid\$n.exe"
    }
}

$failed = $false
foreach ($f in $Path) {
    if (-not (Test-Path -LiteralPath $f)) { Write-Host "없음: $f" -ForegroundColor Red; $failed = $true; continue }
    $v = Get-DependentLoadFlags $f
    if ($v -eq $Expected) {
        Write-Host ('통과  {0}  DependentLoadFlags=0x{1:X}' -f $f, $v) -ForegroundColor Green
    } else {
        $shown = if ($null -eq $v) { '(필드 없음)' } else { '0x{0:X}' -f $v }
        Write-Host ('실패  {0}  DependentLoadFlags={1} (기대 0x{2:X})' -f $f, $shown, $Expected) -ForegroundColor Red
        $failed = $true
    }
}
if ($failed) { exit 1 }
exit 0
