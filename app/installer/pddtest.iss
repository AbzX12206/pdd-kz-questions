; «ПДД тест» — Inno Setup 6 script.
; Per-user install (no administrator rights). One installer per architecture:
;   ISCC /DAppVersion=0.1.0 /DArch=x64 /DSourceDir=..\src\PddTest.App\bin\Release\net48\win-x64 /DOutputDir=out pddtest.iss
; The program makes no network requests; the installer does not download anything either.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef SourceDir
  #define SourceDir "..\src\PddTest.App\bin\Release\net48\win-" + Arch
#endif
#ifndef OutputDir
  #define OutputDir "out"
#endif
#ifndef OutputName
  #define OutputName "PddTest-" + AppVersion + "-win-" + Arch + "-setup"
#endif

; VersionInfoVersion takes numbers only: 0.5.0-pre1 -> 0.5.0.
#if Pos("-", AppVersion) > 0
  #define FileVersion Copy(AppVersion, 1, Pos("-", AppVersion) - 1)
#else
  #define FileVersion AppVersion
#endif
#define AppName "ПДД тест"
#define AppExe "PddTest.exe"
; Official offline installer of .NET Framework 4.8 (put it next to the setup file if the computer has no .NET 4.8).
#define NetOffline "ndp48-x86-x64-allos-enu.exe"

[Setup]
AppId={{C7F1E548-CEAF-4003-B654-750DA2BE58A7}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
VersionInfoVersion={#FileVersion}
DefaultDirName={autopf}\PDDTest
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
UsedUserAreasWarning=no
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
SetupIconFile=..\src\PddTest.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
MinVersion=10.0.18362
#if Arch == "x64"
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
CloseApplications=yes
RestartApplications=no

[Languages]
; Kazakh texts over the English defaults (a message missing from Kazakh.isl stays in English).
Name: "kk"; MessagesFile: "compiler:Default.isl,Kazakh.isl"

[CustomMessages]
kk.NetMissing=Бұл компьютерде .NET Framework 4.8 жоқ, онсыз «ПДД тест» іске қосылмайды.%n%nОрнату файлының жанына Microsoft ұсынатын офлайн орнатқышты ({#NetOffline}) қойып, орнатуды қайта бастаңыз. Оны интернеті бар басқа компьютерде мына беттен жүктеп алуға болады:%nhttps://dotnet.microsoft.com/download/dotnet-framework/net48
kk.NetRun=Бұл компьютерде .NET Framework 4.8 жоқ. Жанындағы {#NetOffline} файлы табылды. Оны қазір іске қосасыз ба? (Әкімші құқығы сұралуы мүмкін.)
kk.NetStillMissing=.NET Framework 4.8 әлі орнатылмаған. Оны орнатып (қажет болса компьютерді қайта іске қосып), «ПДД тест» орнатуын қайта бастаңыз.
kk.DesktopIcon=Жұмыс үстелінде белгіше жасау
kk.KeepData=Жеке деректер (прогресс, суреттер, өзгертілген сұрақтар) %APPDATA%\PDDTest қалтасында сақталады және жойылмайды.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,*.xml"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; User data in %APPDATA%\PDDTest (progress.db, media, edits) is never removed by the uninstaller.

[Code]
const
  Net48Release = 528040;

function IsNet48Installed(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
    and (Release >= Net48Release);
end;

function InitializeSetup(): Boolean;
var
  Offline: String;
  Code: Integer;
begin
  Result := True;
  if IsNet48Installed() then Exit;
  Offline := ExpandConstant('{src}\{#NetOffline}');
  if FileExists(Offline) then
  begin
    if SuppressibleMsgBox(CustomMessage('NetRun'), mbConfirmation, MB_YESNO, IDNO) = IDYES then
    begin
      ShellExec('', Offline, '', '', SW_SHOW, ewWaitUntilTerminated, Code);
      if IsNet48Installed() then Exit;
      SuppressibleMsgBox(CustomMessage('NetStillMissing'), mbError, MB_OK, IDOK);
    end;
    Result := False;
    Exit;
  end;
  SuppressibleMsgBox(CustomMessage('NetMissing'), mbError, MB_OK, IDOK);
  Result := False;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent() then
    MsgBox(CustomMessage('KeepData'), mbInformation, MB_OK);
end;
