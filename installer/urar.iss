; Builds URAR-Setup.exe from artifacts\publish. Needs Inno Setup 6 (winget install JRSoftware.InnoSetup).
;   iscc /DAppVersion=0.1.0-alpha.3 installer\urar.iss

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{ce1c62ee-992e-44b0-8529-525a6584cfd3}
AppName=URAR
AppVersion={#AppVersion}
AppVerName=URAR {#AppVersion}
AppPublisher=URAR
AppPublisherURL=https://github.com/BUG-INCLUDED/urar
AppSupportURL=https://github.com/BUG-INCLUDED/urar/issues
; Per user: no admin prompt, installs to %LOCALAPPDATA%\Programs\URAR.
PrivilegesRequired=lowest
DefaultDirName={autopf}\URAR
DefaultGroupName=URAR
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=URAR-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
SetupIconFile=..\src\Urar.Desktop\Assets\urar.ico
WizardImageFile=wizard-side.bmp
WizardSmallImageFile=wizard-small.bmp
UninstallDisplayName=URAR
UninstallDisplayIcon={app}\Urar.Desktop.exe
; Ask to close a running URAR instead of failing on a locked file.
AppMutex=URAR-7c1f3a52-single-instance
CloseApplications=yes

[Files]
Source: "..\artifacts\publish\Urar.Desktop.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\URAR"; Filename: "{app}\Urar.Desktop.exe"
Name: "{autodesktop}\URAR"; Filename: "{app}\Urar.Desktop.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Run]
Filename: "{app}\Urar.Desktop.exe"; Description: "Start URAR"; Flags: nowait postinstall skipifsilent

; Uninstalling removes the program only. The library in %LOCALAPPDATA%\UrarData is never deleted.
