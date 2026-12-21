[Setup]
AppId={{1F0437F2-EE33-471D-9AE0-193C22079159}
AppName=Blackout
AppVersion=1.7.0
AppPublisher=Blackout
AppVerName=Blackout 1.7.0
DefaultDirName={localappdata}\Programs\Blackout
DefaultGroupName=Blackout
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
UninstallDisplayIcon={app}\Blackout.exe
SetupIconFile=src\Assets\Blackout.ico
OutputDir=out
OutputBaseFilename=Blackout-Setup
WizardStyle=modern dynamic
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
ChangesAssociations=no
DisableReadyPage=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "Start Blackout in the system tray when I sign in"; GroupDescription: "Startup"
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts"; Flags: unchecked

[Files]
Source: "out\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Blackout"; Filename: "{app}\Blackout.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Blackout"; Filename: "{app}\Blackout.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Blackout"; ValueData: """{app}\Blackout.exe"" --tray"; Flags: uninsdeletevalue; Tasks: autostart
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "Blackout"; Flags: deletevalue uninsdeletevalue; Tasks: not autostart

[Run]
Filename: "{app}\Blackout.exe"; Description: "Open Blackout"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\Blackout.exe"; Parameters: "--quit"; Flags: runhidden waituntilterminated skipifdoesntexist; RunOnceId: "QuitBlackout"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  if CheckForMutexes('Local\Blackout.3F79AF17') then begin
    if not FileExists(ExpandConstant('{app}\Blackout.exe')) then begin
      Result := 'Quit Blackout from the system tray and run setup again.';
      Exit;
    end;
    if not Exec(ExpandConstant('{app}\Blackout.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
      Result := 'Could not close Blackout. Quit it from the system tray.';
  end;
end;
