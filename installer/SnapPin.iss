; SnapPin Windows 安装程序
; 使用 Inno Setup 6 编译：
;   ISCC.exe installer\SnapPin.iss
; 产物默认输出到 dist\SnapPin-Setup-{#AppVersion}.exe

#define AppName "SnapPin"
#define AppVersion "2.6.2"
#define AppPublisher "MYY114"
#define AppURL "https://github.com/MYY114/SnapPin"

[Setup]
AppId={{47A7993B-6C11-4F7D-A707-B7B774ADA4FF}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
ArchitecturesAllowed=x64compatible
MinVersion=10.0
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}
AppUpdatesURL={#AppURL}/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
AllowNoIcons=yes
LicenseFile=..\LICENSE
OutputDir=..\dist
OutputBaseFilename=SnapPin-Setup-{#AppVersion}-Compatible
SetupIconFile=..\Assets\app.ico
UninstallDisplayIcon={app}\SnapPin.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
AppMutex=SnapPin.SingleInstance.v1
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AppVersion}.0
VersionInfoCompany={#AppPublisher}
VersionInfoDescription={#AppName} 安装程序
VersionInfoCopyright=MIT License
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "附加图标："; Flags: unchecked

[Files]
Source: "..\bin\Release\net48\SnapPin.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net48\SnapPin.exe.config"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\bin\Release\net48\tools\ocr\*"; DestDir: "{app}\tools\ocr"; Flags: ignoreversion
Source: "..\tools\ffmpeg.exe"; DestDir: "{app}\tools"; Flags: ignoreversion
Source: "..\tools\FFmpeg.md"; DestDir: "{app}\tools"; Flags: ignoreversion
Source: "..\tools\COPYING.GPLv3"; DestDir: "{app}\tools"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\Assets\app.ico"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "runtime\ndp48-x86-x64-allos-enu.exe"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: not IsDotNet48Installed

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\SnapPin.exe"; WorkingDir: "{app}"
Name: "{group}\卸载 {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\SnapPin.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{tmp}\ndp48-x86-x64-allos-enu.exe"; Parameters: "/q /norestart"; StatusMsg: "正在安装 .NET Framework 4.8 运行环境，请稍候…"; Flags: waituntilterminated; Check: not IsDotNet48Installed
Filename: "{app}\SnapPin.exe"; Description: "运行 {#AppName}"; Flags: nowait postinstall skipifsilent; Check: IsDotNet48Installed

[Code]
function IsDotNet48Installed: Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM,
    'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and
    (Release >= 528040);
  if not Result then
    Result := RegQueryDWordValue(HKCU,
      'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and
      (Release >= 528040);
end;

function InitializeSetup: Boolean;
begin
  Result := True;
end;

