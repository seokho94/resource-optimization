#requires -Version 7.0
<#
.SYNOPSIS
  정의 파일 서명용 ECDSA P-256 로컬 키 쌍을 만든다.
.DESCRIPTION
  개인 키(PKCS#8 PEM)는 keys\<KeyId>.private.pem에 저장한다. keys\ 폴더와 *.pem은 .gitignore 대상이며 저장소에 커밋하지 않는다.
  공개 키(SubjectPublicKeyInfo Base64)는 keys\<KeyId>.public.txt에 저장하고, 코드에 넣을 항목을 출력한다:
  src\Nimbus.Definitions\DefinitionKeyRing.cs의 Production 목록에 추가한다.
.PARAMETER KeyId
  키 식별자. 서명 파일(.sig)의 첫 줄과 코드의 keyId가 이 값이다. 기본값 defs-<연도>a.
.PARAMETER KeysDir
  키 저장 폴더. 기본값은 저장소 루트의 keys.
.PARAMETER Force
  같은 KeyId의 키가 이미 있어도 덮어쓴다(이전 개인 키는 사라진다).
#>
[CmdletBinding()]
param(
    [string]$KeyId = ('defs-{0}a' -f (Get-Date).Year),
    [string]$KeysDir,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $KeysDir) { $KeysDir = Join-Path $repoRoot 'keys' }
if ($KeyId -notmatch '^[A-Za-z0-9._-]+$') { throw "KeyId는 영문·숫자·.·_·-만 쓸 수 있습니다: $KeyId" }

New-Item -ItemType Directory -Force -Path $KeysDir | Out-Null
$privatePath = Join-Path $KeysDir "$KeyId.private.pem"
$publicPath = Join-Path $KeysDir "$KeyId.public.txt"
if ((Test-Path -LiteralPath $privatePath) -and -not $Force) { throw "이미 있습니다: $privatePath (덮어쓰려면 -Force)" }

$ecdsa = [System.Security.Cryptography.ECDsa]::Create([System.Security.Cryptography.ECCurve]::CreateFromFriendlyName('nistP256'))
try {
    [System.IO.File]::WriteAllText($privatePath, $ecdsa.ExportPkcs8PrivateKeyPem())
    $publicBase64 = [Convert]::ToBase64String($ecdsa.ExportSubjectPublicKeyInfo())
    [System.IO.File]::WriteAllText($publicPath, $publicBase64)
}
finally { $ecdsa.Dispose() }

Write-Host "개인 키: $privatePath (커밋 금지, 안전한 곳에 백업)"
Write-Host "공개 키: $publicPath"
Write-Host ''
Write-Host 'DefinitionKeyRing.Production에 추가:'
Write-Host "    [`"$KeyId`"] = `"$publicBase64`","
