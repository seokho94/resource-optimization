<#
.SYNOPSIS
  Release 산출물에 Debug 개발 모드(DevelopmentTrustVerifier)가 없음을 확인한다.
.DESCRIPTION
  Nimbus.Platform.Windows·Nimbus.Ui를 Release로 빌드하고 Nimbus.Elevated를 AOT publish한 뒤,
  산출물 바이트에 개발 모드 형식 이름이 있으면 실패한다. -SkipPublish이면 AOT publish는 건너뛴다.
#>
[CmdletBinding()]
param([switch]$SkipPublish)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$marker = 'DevelopmentTrustVerifier'

# ILCompiler가 링커를 찾을 때 vswhere.exe를 PATH에서 찾는다.
$installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (Test-Path $installer) { $env:PATH = "$installer;$env:PATH" }

Push-Location $repoRoot
try {
    dotnet build src/Nimbus.Platform.Windows -c Release -nologo -v q; if ($LASTEXITCODE) { throw '빌드 실패: Nimbus.Platform.Windows' }
    dotnet build src/Nimbus.Ui -c Release -nologo -v q; if ($LASTEXITCODE) { throw '빌드 실패: Nimbus.Ui' }
    $targets = @(
        Join-Path $repoRoot 'artifacts\bin\Nimbus.Platform.Windows\release\Nimbus.Platform.Windows.dll'
        Join-Path $repoRoot 'artifacts\bin\Nimbus.Ui\release\Nimbus.Ui.dll'
    )
    if (-not $SkipPublish) {
        dotnet publish src/Nimbus.Elevated -c Release -r win-x64 -nologo -v q; if ($LASTEXITCODE) { throw 'publish 실패: Nimbus.Elevated' }
        $targets += Join-Path $repoRoot 'artifacts\publish\Nimbus.Elevated\release_win-x64\Nimbus.Elevated.exe'
    }
} finally { Pop-Location }

$ascii = [System.Text.Encoding]::ASCII.GetBytes($marker)
$utf16 = [System.Text.Encoding]::Unicode.GetBytes($marker)
function Test-Contains([byte[]]$data, [byte[]]$needle) {
    $text = [System.Text.Encoding]::Latin1.GetString($data)
    $pattern = [System.Text.Encoding]::Latin1.GetString($needle)
    return $text.Contains($pattern)
}

$failed = $false
foreach ($file in $targets) {
    if (-not (Test-Path $file)) { throw "산출물이 없습니다: $file" }
    $bytes = [System.IO.File]::ReadAllBytes($file)
    if ((Test-Contains $bytes $ascii) -or (Test-Contains $bytes $utf16)) {
        Write-Host "실패: $file 에 개발 모드 코드($marker)가 있습니다." -ForegroundColor Red
        $failed = $true
    } else {
        Write-Host "통과: $file"
    }
}
if ($failed) { exit 1 }
