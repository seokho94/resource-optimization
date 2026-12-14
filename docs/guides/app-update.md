# 앱 업데이트 안내 (F-12)

이 앱은 다른 앱을 **업데이트하지 않습니다**. 업데이트가 있는 앱을 찾아 방법만 보여 주고, 실행은 사용자가 직접 합니다.

## 1. 업데이트 확인(winget upgrade)

터미널(PowerShell 또는 명령 프롬프트)에서 `winget upgrade`를 실행하면 업데이트가 있는 설치 앱 목록이 나옵니다. 이 앱은 같은 목록을 WinGet COM(Microsoft.Management.Deployment)으로 읽기 전용 조회해 이름, Id, 현재·새 버전, 출처(winget/msstore)를 보여 줍니다.

## 2. 개별/전체 업데이트 명령

- 개별: `winget upgrade --id <Id> -e` (화면의 '명령 복사')
- 전체: `winget upgrade --all`

## 3. 관리자 권한(UAC)이 뜨는 경우

컴퓨터 전체 범위로 설치된 앱은 각 앱의 설치 관리자가 UAC를 요청할 수 있습니다. 이 앱은 관리자 권한으로 업데이트를 실행하지 않으므로, 프롬프트가 뜨면 내용을 확인하고 직접 허용하거나 거부하세요.

## 4. Store 앱 업데이트

출처가 msstore인 앱은 Microsoft Store의 '라이브러리(다운로드 및 업데이트)'에서 업데이트합니다. 이 앱은 Store를 여는 링크(`ms-windows-store://downloadsandupdates`)를 안내합니다.

## 5. winget이 없을 때

WinGet(앱 설치 관리자)을 쓸 수 없으면 목록 대신 안내 상태를 보여 줍니다. Microsoft Store에서 '앱 설치 관리자'(App Installer)를 설치하거나 업데이트한 뒤 다시 확인하세요.

## 6. 출처

확인 날짜: 2026-12-11

- WinGet 개요: https://learn.microsoft.com/windows/package-manager/winget/
- upgrade 명령: https://learn.microsoft.com/windows/package-manager/winget/upgrade
- WinGet COM API: https://learn.microsoft.com/windows/package-manager/winget/api

## 7. COM 활성화 방식과 패키지 의존성 (구현 메모)

- 활성화: 앱 설치 관리자의 out-of-proc 서버를 `CoCreateInstance(CLSCTX_LOCAL_SERVER)`로 릴리스 CLSID로 만들고, CsWinRT 투영의 `MarshalInterface<T>.FromAbi`로 감싼다(`src/Nimbus.Ui/Services/ComWinGetCatalog.cs`). 만들 수 없으면(`REGDB_E_CLASSNOTREG` 등) 5절의 안내 상태로 돌아간다.
- 호출하는 API는 조회뿐이다: `GetPredefinedPackageCatalog`, `CreateCompositePackageCatalog`(LocalCatalogs), `ConnectAsync`, `FindPackagesAsync`, `CatalogPackage.IsUpdateAvailable` 등. 설치·업그레이드 API는 쓰지 않으며 AppUpdateReadOnlyTests가 AppUpdate 모듈 소스를 검사한다.
- 패키지: `Microsoft.WindowsPackageManager.ComInterop` 1.29.380(사전 생성된 CsWinRT 투영 포함)과 `Microsoft.Windows.CsWinRT` 2.2.0(WinRT.Runtime). 투영이 `net8.0-windows10.0.26100.0`용이라 저장소 TFM을 `net10.0-windows10.0.26100.0`으로 올리고 `TargetPlatformMinVersion`은 10.0.19041.0으로 유지했다. 네이티브 in-proc DLL은 쓰지 않아 `MicrosoftManagementDeployment-FactoryLinkage=none`으로 설정했다.
- 캐시: 조회 결과는 `%LocalAppData%\Nimbus\cache\winget.json`(확인 시각 + 패키지 목록)에 저장한다. 홈 updates 타일은 `CachingWinGetCatalog.TryRead`로 읽을 수 있다(타일 연결은 별도 작업).
- 실기 확인: 이 개발 PC에는 winget이 없어 실제 COM 조회는 자동 테스트로 확인하지 못했다(활성화 실패 시 null로 대체되는 것만 확인). winget이 있는 PC에서 사람 확인이 필요하다.

출처(확인 날짜 2026-12-13):
- https://learn.microsoft.com/windows/package-manager/winget/api
- https://github.com/microsoft/winget-cli/blob/master/src/Microsoft.Management.Deployment/ComClsids.h
- https://www.nuget.org/packages/Microsoft.WindowsPackageManager.ComInterop
