; Inno Setup 6 installer script for ModDeck (Windows x86_64 single-file setup .exe).
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0-beta.2"
#endif
#ifndef SourceDir
  #define SourceDir "..\target\release"
#endif
#ifndef RepoRoot
  #define RepoRoot ".."
#endif
#ifndef OutDir
  #define OutDir "..\dist"
#endif

[Setup]
AppId={{8E74A2E3-1D6F-4D5A-9A91-7C64E8E0B101}
AppName=ModDeck
AppVersion={#MyAppVersion}
AppVerName=ModDeck {#MyAppVersion}
AppPublisher=ModDeck
AppPublisherURL=https://github.com/alyxdeburca/moddeck
DefaultDirName={autopf}\ModDeck
DefaultGroupName=ModDeck
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#OutDir}
OutputBaseFilename=ModDeck-{#MyAppVersion}-windows-x86_64-setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#ifdef IconFile
SetupIconFile={#IconFile}
UninstallDisplayIcon={app}\moddeck.exe
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\moddeck.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\moddeck-cli.exe"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#RepoRoot}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#RepoRoot}\LICENSE-UPSTREAM.md"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{group}\ModDeck"; Filename: "{app}\moddeck.exe"
Name: "{group}\{cm:UninstallProgram,ModDeck}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ModDeck"; Filename: "{app}\moddeck.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\moddeck.exe"; Description: "{cm:LaunchProgram,ModDeck}"; Flags: nowait postinstall skipifsilent
