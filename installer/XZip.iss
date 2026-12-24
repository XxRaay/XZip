; XZip installer script (Inno Setup 6).
; Compiled by scripts/build-installer.ps1, which passes:
;   /DAppVersion=<x.y.z> /DAppVersion4=<x.y.z.w> /DSourceDir=<published app dir>
; and writes the result to installer/output/XZip-Setup-<version>.exe.

#ifndef AppVersion
  #define AppVersion "0.3.0"
#endif
#ifndef AppVersion4
  #define AppVersion4 "0.3.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish\app"
#endif

#define MyAppName "XZip"
#define MyAppExeName "XZip.App.exe"
#define MyAppPublisher "XZip"
#define MyAppURL "https://github.com/XxRaay/XZip"
#define MyAppId "{{8B6C4F3E-2F4B-4C16-9D1A-7A9B2F5D3C01}"
#define ShellExtClsid "{{3E5B8C12-1B4D-4A77-9A78-3F0B2D8B9C10}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#AppVersion}
AppVerName={#MyAppName} {#AppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
VersionInfoVersion={#AppVersion4}
VersionInfoProductVersion={#AppVersion4}
VersionInfoProductName={#MyAppName}
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} Setup
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
DisableWelcomePage=no
AllowNoIcons=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=output
OutputBaseFilename=XZip-Setup-{#AppVersion}
SetupIconFile=..\src\XZip.App\XZip.ico
UninstallDisplayIcon={app}\XZip.ico
UninstallDisplayName={#MyAppName} {#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ChangesAssociations=yes
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
english.IntegrationGroup=Explorer integration
russian.IntegrationGroup=Интеграция с Проводником
english.ContextMenuTask=Add "XZip" to the Explorer context menu
russian.ContextMenuTask=Добавить «XZip» в контекстное меню Проводника
english.AssociateTask=Open archive types with XZip (.zip, .7z, .rar, .tar, .gz, .bz2)
russian.AssociateTask=Открывать архивы в XZip (.zip, .7z, .rar, .tar, .gz, .bz2)

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "contextmenu"; Description: "{cm:ContextMenuTask}"; GroupDescription: "{cm:IntegrationGroup}"
Name: "associate"; Description: "{cm:AssociateTask}"; GroupDescription: "{cm:IntegrationGroup}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\XZip.ico"; Comment: "{#MyAppName} - modern archive manager"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; IconFilename: "{app}\XZip.ico"; Comment: "{#MyAppName} - modern archive manager"; Tasks: desktopicon

[Registry]
; --- xzip:// protocol (used by the Explorer context menu) -----------------
Root: HKCU; Subkey: "Software\Classes\xzip"; ValueType: string; ValueName: ""; ValueData: "URL:XZip Protocol"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\xzip"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\xzip"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "XZip Protocol"
Root: HKCU; Subkey: "Software\Classes\xzip\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\XZip.ico"
Root: HKCU; Subkey: "Software\Classes\xzip\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""

; --- Explorer context menu (IExplorerCommand shell extension) -------------
Root: HKCU; Subkey: "Software\Classes\CLSID\{#ShellExtClsid}"; ValueType: string; ValueName: ""; ValueData: "XZip Shell Extension"; Flags: uninsdeletekey; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\CLSID\{#ShellExtClsid}\InprocServer32"; ValueType: string; ValueName: ""; ValueData: "{app}\XZip.ShellExt.dll"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\CLSID\{#ShellExtClsid}\InprocServer32"; ValueType: string; ValueName: "ThreadingModel"; ValueData: "Apartment"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\*\shell\XZip"; ValueType: string; ValueName: ""; ValueData: "XZip"; Flags: uninsdeletekey; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\*\shell\XZip"; ValueType: string; ValueName: "ExplorerCommandHandler"; ValueData: "{#ShellExtClsid}"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\*\shell\XZip"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\Directory\shell\XZip"; ValueType: string; ValueName: ""; ValueData: "XZip"; Flags: uninsdeletekey; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\Directory\shell\XZip"; ValueType: string; ValueName: "ExplorerCommandHandler"; ValueData: "{#ShellExtClsid}"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\Directory\shell\XZip"; ValueType: string; ValueName: "MultiSelectModel"; ValueData: "Player"; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\Directory\Background\shell\XZip"; ValueType: string; ValueName: ""; ValueData: "XZip"; Flags: uninsdeletekey; Tasks: contextmenu
Root: HKCU; Subkey: "Software\Classes\Directory\Background\shell\XZip"; ValueType: string; ValueName: "ExplorerCommandHandler"; ValueData: "{#ShellExtClsid}"; Tasks: contextmenu

; --- File associations -----------------------------------------------------
Root: HKCU; Subkey: "Software\Classes\XZip.Archive"; ValueType: string; ValueName: ""; ValueData: "XZip Archive"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\XZip.Archive\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\XZip.ico"; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\XZip.Archive\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.zip"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.7z"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.rar"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.tar"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.gz"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.tgz"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.bz2"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\.tbz2"; ValueType: string; ValueName: ""; ValueData: "XZip.Archive"; Flags: uninsdeletevalue; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\XZip.ico"; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".zip"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".7z"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".rar"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tar"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".gz"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tgz"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".bz2"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: ".tbz2"; ValueData: ""; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "{#MyAppName}"; Flags: uninsdeletekey; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Modern archive manager for Windows"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".zip"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".7z"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".rar"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tar"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".gz"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tgz"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".bz2"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\XZip\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tbz2"; ValueData: "XZip.Archive"; Tasks: associate
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "XZip"; ValueData: "Software\XZip\Capabilities"; Flags: uninsdeletevalue; Tasks: associate

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
