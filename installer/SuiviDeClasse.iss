#ifndef Arch
  #define Arch "x64"
#endif
#ifndef AppSource
  #define AppSource "..\dist\app"
#endif
#ifndef DepsDir
  #define DepsDir "..\deps"
#endif

[Setup]
AppId={{6B0F3C1E-2D7A-4B8E-9C11-5A2F7E0D4A21}
AppName=Suivi de classe
AppVersion=1.0.0
AppPublisher=Suivi de classe
DefaultDirName={autopf}\Suivi de classe
DefaultGroupName=Suivi de classe
OutputDir=..\output
OutputBaseFilename=SuiviDeClasse-Setup-{#Arch}
Compression=lzma2/max
SolidCompression=yes
PrivilegesRequired=admin
WizardStyle=modern
#if Arch == "x64"
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
#endif

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer une icône sur le bureau"; GroupDescription: "Raccourcis :"

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "{#DepsDir}\WebView2Runtime\*"; DestDir: "{app}\WebView2Runtime"; Flags: recursesubdirs createallsubdirs ignoreversion; Check: IsWindows7
Source: "{#DepsDir}\dotnet48.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: NeedsDotNet48
Source: "{#DepsDir}\vc_redist.{#Arch}.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall

[Icons]
Name: "{group}\Suivi de classe"; Filename: "{app}\SuiviDeClasse.exe"
Name: "{autodesktop}\Suivi de classe"; Filename: "{app}\SuiviDeClasse.exe"; Tasks: desktopicon

[Run]
Filename: "{tmp}\dotnet48.exe"; Parameters: "/q /norestart"; StatusMsg: "Installation de .NET Framework 4.8 (peut être long)..."; Flags: waituntilterminated; Check: NeedsDotNet48
Filename: "{tmp}\vc_redist.{#Arch}.exe"; Parameters: "/install /quiet /norestart"; StatusMsg: "Installation des composants Visual C++..."; Flags: waituntilterminated
Filename: "{app}\SuiviDeClasse.exe"; Description: "Lancer Suivi de classe"; Flags: nowait postinstall skipifsilent

[Code]
function IsWindows7: Boolean;
var
  version: Cardinal;
begin
  version := GetWindowsVersion;
  Result := (((version shr 24) and $FF) = 6) and (((version shr 16) and $FF) = 1);
end;

function NeedsDotNet48: Boolean;
var
  release: Cardinal;
begin
  Result := True;
  if RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', release) then
    Result := release < 528040;
end;

function InitializeSetup: Boolean;
begin
  Result := True;
#if Arch == "x86"
  if IsWin64 then
  begin
    MsgBox('Ce Windows est en 64 bits : utilisez SuiviDeClasse-Setup-x64.exe.', mbError, MB_OK);
    Result := False;
  end;
#endif
end;
