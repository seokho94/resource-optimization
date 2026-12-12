; Nimbus 최소 설치 스크립트 (PoC 2). 서명하지 않는다(개인용, ADR-001).
; build\build.ps1 -Installer 가 스테이징 폴더(StageDir)와 출력 폴더(OutDir)를 /D 로 넘긴다.
;   ISCC /DStageDir=<경로> /DOutDir=<경로> /DAppVersion=<버전> /DArch=x64|arm64 installer\setup.iss

#ifndef StageDir
  #error StageDir 을 /DStageDir=<스테이징 폴더> 로 지정하세요 (build.ps1 -Installer 사용 권장).
#endif
#ifndef OutDir
  #define OutDir "..\artifacts\installer"
#endif
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif

[Setup]
AppId={{6F1D8B52-4C3A-4E7B-9A21-5D0C7E3B91A4}
AppName=Nimbus
AppVersion={#AppVersion}
AppPublisher=Nimbus
; 컴퓨터 범위 설치만 지원: 작업자는 %ProgramFiles%\Nimbus 에만 둔다(ADR-001).
DefaultDirName={autopf}\Nimbus
DisableDirPage=yes
DefaultGroupName=Nimbus
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
OutputDir={#OutDir}
OutputBaseFilename=Nimbus-Setup-{#AppVersion}-{#Arch}
Compression=lzma2/ultra64
SolidCompression=yes
UninstallDisplayIcon={app}\Nimbus.Ui.exe
WizardStyle=modern
; 서명 없음: SignTool 을 지정하지 않는다.

[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
; 프로그램 파일만 설치한다. 사용자 데이터 폴더(%LocalAppData%\Nimbus, %ProgramData%\Nimbus)는 만들지 않는다.
; Inno 는 기본적으로 {app} 에 상속 ACL(Administrators·SYSTEM 쓰기, Users 읽기·실행)을 적용한다.
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Nimbus"; Filename: "{app}\Nimbus.Ui.exe"

[Run]
Filename: "{app}\Nimbus.Ui.exe"; Description: "Nimbus 실행"; Flags: nowait postinstall skipifsilent

[Code]
// 제거: 프로그램 파일만 지운다. 이력 폴더는 사용자가 정한 경우에만 지운다.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  HistoryDir: String;
  ResultCode: Integer;
begin
  // 프로그램 파일을 지우기 전에 '설정 되돌린 뒤 제거'를 묻는다. 자동(무음) 제거에서는 묻지 않고 되돌리지 않는다.
  // Nimbus.Ui.exe --revert-all 은 창 없이 이력의 모든 변경을 되돌리고 종료 코드(0=완료, 2=일부 실패)를 돌려준다.
  // 실패해도 제거는 계속한다. 실측은 사람 확인 목록(docs/testing/uninstall-revert-manual-check.md).
  if CurUninstallStep = usUninstall then
  begin
    if (not UninstallSilent) and FileExists(ExpandConstant('{app}\Nimbus.Ui.exe')) then
      if MsgBox('Nimbus가 바꾼 설정을 먼저 원래대로 되돌린 뒤 제거할까요?' + #13#10 +
                '아니요를 고르면 설정은 현재 상태로 남습니다.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON1) = IDYES then
        Exec(ExpandConstant('{app}\Nimbus.Ui.exe'), '--revert-all', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    HistoryDir := ExpandConstant('{commonappdata}\Nimbus');
    if DirExists(HistoryDir) then
    begin
      // 자동(무음) 제거에서는 묻지 않고 보존한다.
      if not UninstallSilent then
        if MsgBox('Nimbus 이력(되돌리기 정보)을 함께 삭제할까요?' + #13#10 +
                  '삭제하면 이전 정리를 되돌릴 수 없습니다.' + #13#10#13#10 + HistoryDir,
                  mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
          DelTree(HistoryDir, True, True, True);
    end;
  end;
end;
