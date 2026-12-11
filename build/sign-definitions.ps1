#requires -Version 7.0
<#
.SYNOPSIS
  정의 파일에 ECDSA P-256 분리 서명(.sig)을 만든다.
.DESCRIPTION
  <파일>.sig는 두 줄이다: 첫 줄 KeyId, 둘째 줄 서명(Base64, SHA-256 + IEEE P1363 r||s 64바이트). 서명 대상은 파일 바이트 그대로다.
  로더(Nimbus.Definitions.DefinitionLoader)가 이 형식을 읽는다. 서명 후 SHA-256도 출력한다(매니페스트 definitions[].sha256 값).
.PARAMETER Path
  서명할 정의 파일(들). 기본값은 data\definitions\*.json.
.PARAMETER KeyId
  사용할 키 식별자. 기본값은 KeysDir에서 가장 최근에 만든 *.private.pem의 이름.
.PARAMETER PrivateKeyPath
  개인 키 PEM 경로. 지정하면 KeysDir·KeyId 검색 대신 이 파일을 쓰며, KeyId는 필수다.
.PARAMETER KeysDir
  키 폴더. 기본값은 저장소 루트의 keys.
#>
[CmdletBinding()]
param(
    [string[]]$Path,
    [string]$KeyId,
    [string]$PrivateKeyPath,
    [string]$KeysDir
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $KeysDir) { $KeysDir = Join-Path $repoRoot 'keys' }
if (-not $Path) { $Path = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'data\definitions') -Filter '*.json' | ForEach-Object FullName) }
if ($Path.Count -eq 0) { throw '서명할 파일이 없습니다.' }

if (-not $PrivateKeyPath) {
    if ($KeyId) {
        $PrivateKeyPath = Join-Path $KeysDir "$KeyId.private.pem"
    }
    else {
        $latest = Get-ChildItem -LiteralPath $KeysDir -Filter '*.private.pem' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if (-not $latest) { throw "개인 키가 없습니다. 먼저 build\new-definition-key.ps1를 실행하세요 ($KeysDir)." }
        $PrivateKeyPath = $latest.FullName
        $KeyId = $latest.Name -replace '\.private\.pem$', ''
    }
}
elseif (-not $KeyId) { throw '-PrivateKeyPath를 쓸 때는 -KeyId도 지정해야 합니다.' }
if (-not (Test-Path -LiteralPath $PrivateKeyPath)) { throw "개인 키 파일이 없습니다: $PrivateKeyPath" }

$ecdsa = [System.Security.Cryptography.ECDsa]::Create()
try {
    $ecdsa.ImportFromPem([System.IO.File]::ReadAllText($PrivateKeyPath))
    foreach ($file in $Path) {
        $full = (Resolve-Path -LiteralPath $file).Path
        $bytes = [System.IO.File]::ReadAllBytes($full)
        $signature = $ecdsa.SignData(
            $bytes,
            [System.Security.Cryptography.HashAlgorithmName]::SHA256,
            [System.Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)
        [System.IO.File]::WriteAllText("$full.sig", "$KeyId`n$([Convert]::ToBase64String($signature))`n")
        $sha = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
        Write-Host "서명: $full.sig (keyId=$KeyId, sha256=$sha)"
    }
}
finally { $ecdsa.Dispose() }
