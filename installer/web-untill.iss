; Inno Setup script. The release workflow builds it with:
;   ISCC /DAppTag=26.12.4 /DAppVersion=26.12.4 /DSourceDir=<dotnet publish folder> installer\web-untill.iss
; The installer lands in dist\web-untill-<tag>-setup.exe. The app downloads that same file from the
; GitHub release when it updates itself (see src/WebUntill/Platform/Updater.cs), so keep the name.

#ifndef AppTag
  #define AppTag "0.0.0"
#endif
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\out"
#endif

[Setup]
; Never change this: it is how a new installer finds and upgrades the old install.
AppId={{9CE5B47B-E08E-427D-82A5-B733D7A1CDA6}
AppName=web-untill
AppVersion={#AppTag}
AppVerName=web-untill {#AppTag}
AppPublisher=vinhdubaii
AppPublisherURL=https://github.com/vinhdubaii/web-untill
AppSupportURL=https://github.com/vinhdubaii/web-untill/issues
AppUpdatesURL=https://github.com/vinhdubaii/web-untill/releases
VersionInfoVersion={#AppVersion}.0
VersionInfoProductName=web-untill
DefaultDirName={autopf}\web-untill
DefaultGroupName=web-untill
DisableProgramGroupPage=yes
; Per user by default (no UAC, and the app can update itself silently); the wizard offers "all users".
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=web-untill-{#AppTag}-setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=no
UninstallDisplayIcon={app}\web-untill.exe
UninstallDisplayName=web-untill
; Closes a running copy (also when the app updates itself) before files are replaced.
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "vietnamese"; MessagesFile: "Vietnamese.isl"

[CustomMessages]
english.DeleteData=Also delete your data (web list, sign-ins, logs)?
vietnamese.DeleteData=Xóa luôn dữ liệu của bạn (danh sách web, đăng nhập, log)?

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\web-untill"; Filename: "{app}\web-untill.exe"
Name: "{autodesktop}\web-untill"; Filename: "{app}\web-untill.exe"; Tasks: desktopicon

[Registry]
; The app's own "start with Windows" setting writes this value; remove it with the app.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "web-untill"; Flags: dontcreatekey uninsdeletevalue

[Run]
Filename: "{app}\web-untill.exe"; Description: "{cm:LaunchProgram,web-untill}"; Flags: nowait postinstall skipifsilent
; Started by the in-app updater (/RELAUNCH=1) once the new files are in place.
Filename: "{app}\web-untill.exe"; Flags: nowait runasoriginaluser; Check: Relaunch

[Code]
function Relaunch: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // The data folder is not part of the install, so it survives updates and is only removed when asked.
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
    if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      DelTree(ExpandConstant('{localappdata}\web-untill'), True, True, True);
end;
