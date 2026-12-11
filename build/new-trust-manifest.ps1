<#
.SYNOPSIS
  publish 폴더의 실행 파일(.exe·.dll) SHA-256 허용 목록 trust-manifest.json을 만든다.
.DESCRIPTION
  HashAllowlistVerifier(ADR-001 3.1절)가 읽는 형식: { "schemaVersion": 1, "files": { "<설치 폴더 상대 경로>": "<SHA-256 hex>" } }.
  설치 시 이 파일을 %ProgramFiles%\Nimbus\에 함께 복사한다(관리자 전용 ACL).
.PARAMETER PublishDir
  publish 출력 폴더. 기본값은 artifacts\publish\Nimbus.Elevated\release_win-x64.
.PARAMETER OutputPath
  생성할 파일. 기본값은 <PublishDir>\trust-manifest.json.
.PARAMETER Include
  포함할 파일 패턴(상대 경로 기준). 기본: *.exe, *.dll.
#>
[CmdletBinding()]
param(
    [string]$PublishDir,
    [string]$OutputPath,
    [string[]]$Include = @('*.exe', '*.dll')
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $PublishDir) { $PublishDir = Join-Path $repoRoot 'artifacts\publish\Nimbus.Elevated\release_win-x64' }
if (-not (Test-Path -LiteralPath $PublishDir -PathType Container)) { throw "publish 폴더가 없습니다: $PublishDir" }

$root = (Resolve-Path -LiteralPath $PublishDir).Path.TrimEnd('\')
if (-not $OutputPath) { $OutputPath = Join-Path $root 'trust-manifest.json' }

$files = [ordered]@{}
Get-ChildItem -LiteralPath $root -Recurse -File -Include $Include |
    Where-Object { $_.Name -ne 'trust-manifest.json' } |
    Sort-Object FullName |
    ForEach-Object {
        $relative = $_.FullName.Substring($root.Length + 1)
        $files[$relative] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    }

if ($files.Count -eq 0) { throw "허용 목록에 넣을 파일이 없습니다: $root ($($Include -join ', '))" }

$manifest = [ordered]@{ schemaVersion = 1; files = $files }
$json = $manifest | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($OutputPath, $json, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "trust-manifest.json 생성: $OutputPath ($($files.Count)개 파일)"
