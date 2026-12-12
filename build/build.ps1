<#
.SYNOPSIS
  로컬 빌드 파이프라인: restore → build(Release, 경고=오류) → test(trx) → publish → trust-manifest → (선택) SBOM → 요약.
.DESCRIPTION
  원격 CI 대신 쓰는 스크립트다. 결과물은 artifacts\ 아래에만 만들며 커밋하지 않는다.
    artifacts\test-results\   테스트 결과(trx)
    artifacts\publish\<프로젝트>\release_<rid>\   publish 결과 (+ trust-manifest.json)
    artifacts\sbom\           -Sbom 지정 시 CycloneDX SBOM
  단계가 하나라도 실패하면(테스트 실패 포함) 0이 아닌 종료 코드를 반환한다.

  Authenticode 서명 단계는 두지 않는다(개인용, 서명 안 함). 나중에 넣는다면 publish 직후·trust-manifest 생성 '전'이
  자리다(서명하면 해시가 바뀌므로). 근거와 절차는 docs/design 의 서명 결정 문서(T2) 5장을 참고한다.
.PARAMETER Arm64
  x64 대신 win-arm64로 교차 publish한다. 테스트는 실행할 수 없으므로 건너뛴다(빌드 가능 여부만 확인).
.PARAMETER Sbom
  CycloneDX(dotnet tool)로 SBOM을 만든다. 도구는 artifacts\tools에 설치한다.
.PARAMETER Installer
  Inno Setup(ISCC)로 설치 파일을 만든다(artifacts\installer). 세 publish 결과를 artifacts\stage\<rid>에 합치고
  설치 루트용 trust-manifest.json을 새로 만들어 넣는다. ISCC가 없으면 안내 후 이 단계만 건너뛴다.
.PARAMETER Smoke
  publish 후 Nimbus.Ui.exe를 실행해 주 창이 10초 안에 뜨는지 확인한다(기본 켬, build/smoke-app.ps1). 끄려면 -Smoke:$false.
  x64에서만 실행한다(ARM64 교차 publish 결과는 실행할 수 없다). 창이 뜨지 않으면 빌드가 실패한다.
.PARAMETER SkipTests
  테스트 단계를 건너뛴다.
.PARAMETER Clean
  시작 전에 artifacts\ 를 지운다.
.PARAMETER Configuration
  빌드 구성. 기본 Release.
#>
[CmdletBinding()]
param(
    [switch]$Arm64,
    [switch]$Sbom,
    [switch]$Installer,
    [switch]$SkipTests,
    [bool]$Smoke = $true,
    [switch]$Clean,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$artifacts = Join-Path $repoRoot 'artifacts'
$rid = if ($Arm64) { 'win-arm64' } else { 'win-x64' }
$cfg = $Configuration.ToLowerInvariant()
$solution = 'Nimbus.slnx'
$summary = [System.Collections.Generic.List[string]]::new()

# ILCompiler(AOT)가 링커를 찾을 때 vswhere.exe를 PATH에서 찾는다.
$vsInstallerDir = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
if (Test-Path $vsInstallerDir) { $env:PATH = "$vsInstallerDir;$env:PATH" }

function Invoke-Step([string]$Name, [scriptblock]$Body) {
    Write-Host "`n== $Name ==" -ForegroundColor Cyan
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    & $Body
    if ($LASTEXITCODE -ne 0) { throw "$Name 실패 (종료 코드 $LASTEXITCODE)" }
    $summary.Add(('{0,-10} 성공 ({1:n1}s)' -f $Name, $watch.Elapsed.TotalSeconds))
}

# 게시 대상: 이름, 자체 포함 여부(false면 AOT 프로젝트 설정을 따른다)
$publishTargets = @(
    @{ Name = 'Nimbus.Ui';        SelfContained = $true }
    @{ Name = 'Nimbus.Elevated';  SelfContained = $false }
    @{ Name = 'Nimbus.Scheduled'; SelfContained = $false }
)

Push-Location $repoRoot
try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'dotnet SDK를 찾을 수 없습니다 (.NET 10 SDK 필요).' }
    if ($Clean -and (Test-Path $artifacts)) { Remove-Item -LiteralPath $artifacts -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

    Invoke-Step 'restore' { dotnet restore $solution --nologo }

    Invoke-Step 'build' { dotnet build $solution -c $Configuration --no-restore --nologo -warnaserror }

    if ($SkipTests -or $Arm64) {
        $reason = if ($Arm64) { 'ARM64 교차 빌드' } else { '-SkipTests' }
        $summary.Add(('{0,-10} 건너뜀 ({1})' -f 'test', $reason))
    } else {
        $results = Join-Path $artifacts 'test-results'
        if (Test-Path $results) { Remove-Item -LiteralPath $results -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $results | Out-Null
        Invoke-Step 'test' {
            dotnet test --solution $solution -c $Configuration --no-build `
                --report-xunit-trx --results-directory $results
        }
        $trx = @(Get-ChildItem -LiteralPath $results -Recurse -Filter *.trx -ErrorAction SilentlyContinue)
        if ($trx.Count -eq 0) { throw "테스트 결과(trx)가 $results 에 없습니다." }
        $summary.Add("           trx $($trx.Count)개: $results")
    }

    # --- Authenticode 서명 자리: 서명하지 않는다(위 .DESCRIPTION 참고) ---

    Invoke-Step 'publish' {
        foreach ($t in $publishTargets) {
            $out = Join-Path $artifacts "publish\$($t.Name)\release_$rid"
            if (Test-Path $out) { Remove-Item -LiteralPath $out -Recurse -Force }
            $pubArgs = @("src/$($t.Name)", '-c', $Configuration, '-r', $rid, '--nologo', '-o', $out)
            if ($t.SelfContained) { $pubArgs += '--self-contained' }
            Write-Host "publish $($t.Name) ($rid)"
            dotnet publish @pubArgs
            if ($LASTEXITCODE -ne 0) { throw "publish 실패: $($t.Name)" }
        }
        $global:LASTEXITCODE = 0
    }

    Invoke-Step 'pe-flags' {
        # O-3: AOT exe의 DependentLoadFlags(0x800) 검사
        & (Join-Path $PSScriptRoot 'verify-pe-flags.ps1') -PublishRoot (Join-Path $artifacts 'publish') -Rid $rid
        if ($LASTEXITCODE -ne 0) { throw 'DependentLoadFlags 검사 실패' }
    }

    Invoke-Step 'manifest' {
        foreach ($t in $publishTargets) {
            & (Join-Path $PSScriptRoot 'new-trust-manifest.ps1') -PublishDir (Join-Path $artifacts "publish\$($t.Name)\release_$rid")
        }
        $global:LASTEXITCODE = 0
    }

    if ($Smoke -and -not $Arm64) {
        Invoke-Step 'smoke' {
            # 앱 시작 연기 검사: 주 창이 10초 안에 뜨는지 확인한다(실패하면 종료 코드 1)
            & (Join-Path $PSScriptRoot 'smoke-app.ps1') -AppPath (Join-Path $artifacts "publish\Nimbus.Ui\release_$rid\Nimbus.Ui.exe")
            if ($LASTEXITCODE -ne 0) { throw '앱 시작 연기 검사 실패(주 창이 뜨지 않음)' }
        }
    } else {
        $reason = if ($Arm64) { 'ARM64 교차 빌드' } else { '-Smoke:$false' }
        $summary.Add(('{0,-10} 건너뜀 ({1})' -f 'smoke', $reason))
    }

    if ($Sbom) {
        Invoke-Step 'sbom' {
            $tools = Join-Path $artifacts 'tools'
            $sbomDir = Join-Path $artifacts 'sbom'
            New-Item -ItemType Directory -Force -Path $sbomDir | Out-Null
            dotnet tool update CycloneDX --tool-path $tools
            if ($LASTEXITCODE -ne 0) { throw 'CycloneDX 설치 실패' }
            foreach ($t in $publishTargets) {
                & (Join-Path $tools 'dotnet-CycloneDX.exe') "src/$($t.Name)/$($t.Name).csproj" -o $sbomDir -fn "$($t.Name).bom.json" -F Json
                if ($LASTEXITCODE -ne 0) { throw "SBOM 생성 실패: $($t.Name)" }
            }
        }
    }

    if ($Installer) {
        $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
        if (-not $iscc) {
            $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
                      "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
        }
        if (-not $iscc) {
            Write-Host "`n== installer ==" -ForegroundColor Yellow
            Write-Host 'ISCC.exe(Inno Setup 6)를 찾지 못해 설치 파일 만들기를 건너뜁니다.' -ForegroundColor Yellow
            Write-Host '설치: winget install JRSoftware.InnoSetup  (또는 https://jrsoftware.org/isdl.php) 후 다시 실행하세요.' -ForegroundColor Yellow
            $summary.Add(('{0,-10} 건너뜀 (ISCC 없음)' -f 'installer'))
        } else {
            Invoke-Step 'installer' {
                # 세 publish 결과를 한 폴더에 합치고, 설치 루트 기준 trust-manifest.json을 새로 만든다.
                $stage = Join-Path $artifacts "stage\$rid"
                if (Test-Path $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
                New-Item -ItemType Directory -Force -Path $stage | Out-Null
                foreach ($t in $publishTargets) {
                    $src = Join-Path $artifacts "publish\$($t.Name)\release_$rid"
                    Get-ChildItem -LiteralPath $src -File -Recurse | Where-Object { $_.Name -ne 'trust-manifest.json' } | ForEach-Object {
                        $rel = $_.FullName.Substring($src.Length + 1)
                        $dest = Join-Path $stage $rel
                        New-Item -ItemType Directory -Force -Path (Split-Path $dest) | Out-Null
                        if ((Test-Path $dest) -and ((Get-FileHash $dest).Hash -ne (Get-FileHash $_.FullName).Hash)) {
                            throw "스테이징 충돌(같은 경로, 다른 내용): $rel"
                        }
                        Copy-Item -LiteralPath $_.FullName -Destination $dest -Force
                    }
                }
                & (Join-Path $PSScriptRoot 'new-trust-manifest.ps1') -PublishDir $stage
                $ver = (Get-Item (Join-Path $stage 'Nimbus.Ui.exe')).VersionInfo.ProductVersion
                if (-not $ver) { $ver = '0.0.0' }
                $ver = ($ver -split '[+-]')[0]
                $outDir = Join-Path $artifacts 'installer'
                New-Item -ItemType Directory -Force -Path $outDir | Out-Null
                $arch = if ($Arm64) { 'arm64' } else { 'x64' }
                & $iscc "/DStageDir=$stage" "/DOutDir=$outDir" "/DAppVersion=$ver" "/DArch=$arch" (Join-Path $repoRoot 'installer\setup.iss')
            }
            $setup = Get-ChildItem (Join-Path $artifacts 'installer') -Filter 'Nimbus-Setup-*.exe' | Sort-Object LastWriteTime | Select-Object -Last 1
            if ($setup) { $summary.Add(('           {0} ({1:n1} MB)' -f $setup.FullName, ($setup.Length / 1MB))) }
        }
    }

    Write-Host "`n== 요약 ($rid, $Configuration) ==" -ForegroundColor Green
    $summary | ForEach-Object { Write-Host $_ }
    foreach ($t in $publishTargets) {
        $dir = Join-Path $artifacts "publish\$($t.Name)\release_$rid"
        $count = (Get-ChildItem -LiteralPath $dir -Recurse -File).Count
        Write-Host ("{0,-18} {1} ({2}개 파일, trust-manifest.json 포함)" -f $t.Name, $dir, $count)
    }
    if ($Sbom) { Write-Host "SBOM               $(Join-Path $artifacts 'sbom')" }
    exit 0
} catch {
    Write-Host "`n빌드 실패: $($_.Exception.Message)" -ForegroundColor Red
    $summary | ForEach-Object { Write-Host $_ }
    exit 1
} finally { Pop-Location }
