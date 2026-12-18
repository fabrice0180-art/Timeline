; Installateur Windows de Timeline — Fabrice M.
; Fabriqué automatiquement par GitHub (voir .github/workflows/build.yml).
; Le même AppId à chaque version : une mise à jour remplace l'ancienne installation, raccourcis compris.

#ifndef AppVersion
  #define AppVersion "0.9.0"
#endif
#ifndef AppEdition
  #define AppEdition "2027"
#endif
#define AppName "Timeline " + AppEdition

[Setup]
AppId={{6F1B2C3D-7A44-4E7C-9C2B-1D0E7C86A027}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} v{#AppVersion}
AppPublisher=Fabrice M.
VersionInfoVersion={#AppVersion}
VersionInfoCompany=Fabrice M.
VersionInfoProductName={#AppName}
DefaultDirName={autopf}\Timeline
DefaultGroupName=Timeline
DisableProgramGroupPage=yes
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\Timeline.exe
SetupIconFile=..\..\src\Timeline\Assets\timeline.ico
OutputDir=..\..\installers
OutputBaseFilename=Timeline-{#AppEdition}-Setup-{#AppVersion}-Windows
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "Créer un raccourci sur le Bureau"; GroupDescription: "Raccourcis :"

[Files]
Source: "..\..\publish\win\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; Nettoie les fichiers d'une ancienne version avant de copier la nouvelle
Type: filesandordirs; Name: "{app}\*.dll"
; Retire les raccourcis de l'édition précédente (ex. « Timeline 2027 » quand arrive « Timeline 2028 »)
Type: files; Name: "{autodesktop}\Timeline 20*.lnk"
Type: files; Name: "{autoprograms}\Timeline 20*.lnk"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Timeline.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\Timeline.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Timeline.exe"; Description: "Lancer {#AppName}"; Flags: nowait postinstall skipifsilent
