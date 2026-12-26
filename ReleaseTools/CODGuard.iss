#ifndef Publisher
  #error Define Publisher with the release script.
#endif
#ifndef PublishDir
  #error Define PublishDir with the release script.
#endif
#ifndef InstallerDir
  #error Define InstallerDir with the release script.
#endif
#ifndef ProductIcon
  #error Define ProductIcon with the release script.
#endif
#ifndef ReleaseVersion
  #error Define ReleaseVersion with the release script.
#endif

[Setup]
AppId={{04115198-7A63-4637-8626-F8BC4C97E33B}
AppName=CODGuard LK
AppVersion={#ReleaseVersion}
AppPublisher={#Publisher}
VersionInfoVersion={#ReleaseVersion}.0
VersionInfoProductName=CODGuard LK
VersionInfoCompany={#Publisher}
DefaultDirName={localappdata}\Programs\CODGuard LK
DefaultGroupName=CODGuard LK
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible and not arm64
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19045
OutputDir={#InstallerDir}
OutputBaseFilename=CODGuard_LK_Setup_v{#ReleaseVersion}
SetupIconFile={#ProductIcon}
UninstallDisplayIcon={app}\CODGuard LK.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
AppMutex=Local\CODGuardLK
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\CODGuard LK"; Filename: "{app}\CODGuard LK.exe"
Name: "{autodesktop}\CODGuard LK"; Filename: "{app}\CODGuard LK.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\CODGuard LK.exe"; Description: "Launch CODGuard LK"; Flags: nowait postinstall skipifsilent
