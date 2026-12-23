; Instalator aplikacji WH-1000XM4 (Inno Setup 6). Buduj przez installer\build.ps1,
; który najpierw publikuje aplikację do dist\ i podaje wersję.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist"
#endif

#define AppName "WH-1000XM4"
#define AppExe "Wh1000Tray.exe"

[Setup]
; Stały identyfikator: dzięki niemu nowsza wersja instaluje się na miejsce starszej.
AppId={{6F1D8C2A-4B7E-4E7A-9A51-3C0B2E8D1A47}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Paweł Święcicki
AppPublisherURL=https://github.com/pawel-swiecicki/wh1000
AppSupportURL=https://github.com/pawel-swiecicki/wh1000/issues
VersionInfoVersion={#AppVersion}
; Instalacja dla bieżącego użytkownika, bez uprawnień administratora
; ({autopf} to wtedy %LOCALAPPDATA%\Programs).
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
LicenseFile=..\LICENSE
OutputDir=..\dist-installer
OutputBaseFilename=Wh1000-{#AppVersion}-setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Aplikację zamyka [Code] poniżej, bo działa tylko w zasobniku.
CloseApplications=no

[Languages]
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"

[CustomMessages]
pl.AutostartTask=Uruchamiaj razem z Windows
pl.LaunchApp=Uruchom aplikację

[Tasks]
Name: "autostart"; Description: "{cm:AutostartTask}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Wpis autostartu zapisuje sama aplikacja, żeby był w formacie, który rozpoznaje jej menu.
Filename: "{app}\{#AppExe}"; Parameters: "--autostart on"; Tasks: autostart; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Parameters: "--autostart off"; Tasks: not autostart; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchApp}"; Flags: postinstall nowait skipifsilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "--autostart off"; Flags: runhidden waituntilterminated; RunOnceId: "AutostartOff"

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Wh1000Tray"

[Code]
procedure StopApp();
var
  ResultCode: Integer;
begin
  // Aplikacja nie ma widocznego okna, więc nie reaguje na zwykłą prośbę o zamknięcie.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE,
    ewWaitUntilTerminated, ResultCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopApp();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  StopApp();
  Result := True;
end;
