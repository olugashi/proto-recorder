; Creates one setup file from the folder that build/package.mjs makes.
; Usage: ISCC.exe /DAppVersion=0.1.0 build\installer.iss

#ifndef AppVersion
  #error Define AppVersion
#endif

[Setup]
; Never change the ID: Windows uses it to recognize an update.
AppId={{C81F4D6E-0A52-4E0F-8D1B-73B9E6A2F504}
AppName=proto-recorder
AppVersion={#AppVersion}
AppPublisher=proto-recorder contributors
AppPublisherURL=https://github.com/olugashi/proto-recorder
DefaultDirName={autopf}\ProtoRecorder
DisableProgramGroupPage=yes
; Installs for the current user, so it needs no administrator rights.
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
SourceDir=.
OutputDir=..\artifacts
OutputBaseFilename=ProtoRecorder-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\ProtoRecorder.exe

[Tasks]
Name: desktop; Description: "Create a desktop shortcut"

[InstallDelete]
; The folder contains only files of the program. Those of an older version that no longer exist must not stay.
Type: files; Name: "{app}\*.dll"
Type: filesandordirs; Name: "{app}\wwwroot"
Type: filesandordirs; Name: "{app}\licenses"

[Files]
Source: "..\artifacts\ProtoRecorder\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\proto-recorder\proto-recorder"; Filename: "{app}\ProtoRecorder.exe"
Name: "{autodesktop}\proto-recorder"; Filename: "{app}\ProtoRecorder.exe"; Tasks: desktop

[Run]
Filename: "{app}\ProtoRecorder.exe"; Description: "Start proto-recorder"; Flags: nowait postinstall skipifsilent
