; Packages dist\HolyBrowser.exe for the current Windows account. Build instructions are in README.md.
; Tests can override Name and Id to stay clear of a real installation.
#ifndef Name
  #define Name "Holy Browser"
#endif
#ifndef Id
  #define Id "HolyBrowser"
#endif
#define Exe "..\dist\HolyBrowser.exe"

[Setup]
AppId={#Id}
AppName={#Name}
; The app updates itself, so a version recorded here would go stale in Windows Settings.
AppVerName={#Name}
AppPublisher=Vulnix
AppPublisherURL=https://github.com/vulnix0x4/holy-browser
VersionInfoVersion={#GetVersionNumbersString(Exe)}
; Automatic updates need a folder that this account can edit.
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#Name}
DisableDirPage=yes
DisableProgramGroupPage=yes
AppMutex=HolyBrowserRunning
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SetupIconFile=..\assets\holy.ico
UninstallDisplayIcon={app}\HolyBrowser.exe
WizardStyle=modern dynamic
Compression=lzma2
OutputDir=..\dist
OutputBaseFilename=HolyBrowser-Setup

[Messages]
ConfirmUninstall=Remove %1?%n%nYour containers, logins and Firefox copies stay in AppData\Local\Holy Browser.

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[InstallDelete]
; Version 1.0.0 was set up by hand on some PCs, with its own uninstaller.
Type: files; Name: "{app}\Uninstall.ps1"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}"; ValueType: none; Flags: deletekey

[Files]
Source: "{#Exe}"; DestDir: "{app}"

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\HolyBrowser.exe"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\HolyBrowser.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\HolyBrowser.exe"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; An interrupted update can leave this beside the app.
Type: files; Name: "{app}\HolyBrowser.exe.new"
; Setup otherwise keeps a folder that existed before it ran.
Type: dirifempty; Name: "{app}"
