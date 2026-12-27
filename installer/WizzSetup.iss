; Wizz — Inno Setup 6 script
; Build with: installer\build-installer.ps1
; Requires: .NET 10 SDK (publish) + Inno Setup 6 (compile only). Result is self-contained.

#ifndef MyAppVersion
  #define MyAppVersion "0.6.56"
#endif

#define MyAppName "Wizz"
#define MyAppFullName "Wizz — نقطة البيع"
#define MyAppPublisher "Wizz"
#define MyAppExeName "Wizz.Presentation.exe"
#define MyAppURL "http://127.0.0.1:5183"
#define PublishDir "..\publish\win-x64-full"

[Setup]
; AppId must stay fixed across versions so upgrades reuse the same installation.
AppId={{E7C4B5A1-6D2F-4C8B-9F3A-2B6D8E1C4A77}
AppName={#MyAppFullName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppFullName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppSupportURL=https://github.com/habita73/wizz
AppUpdatesURL=https://github.com/habita73/wizz
DefaultDirName={autopf}\Wizz
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\publish\installer
OutputBaseFilename=Wizz-Setup-{#MyAppVersion}-win-x64
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppFullName} {#MyAppVersion}
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#MyAppVersion}.0
VersionInfoProductVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppFullName}
VersionInfoDescription=مثبت Wizz — نقطة البيع
SetupIconFile=..\src\Wizz.Presentation\Wizz.Presentation\app.ico
ShowLanguageDialog=auto

[Languages]
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; All application files: single-file self-contained .NET app, wwwroot, OCR models, appsettings, VC++ runtime DLLs.
; Excludes dev-only settings and any user database/backups that must never be overwritten or bundled.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "appsettings.Development.json,wizz.db,wizz.db-*,Backups\*"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "Start-Wizz.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "Start-Wizz.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Stop-Wizz.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "Stop-Wizz.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Wizz-PhoneUSB.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "Wizz-PhoneUSB.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "Wizz-Allow-Firewall.cmd"; DestDir: "{app}"; Flags: ignoreversion
Source: "Wizz-Allow-Firewall.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "README-AR.txt"; DestDir: "{app}"; DestName: "README-AR.txt"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\Start-Wizz.ps1"""; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"; Comment: "تشغيل Wizz — نقطة البيع"
Name: "{group}\إيقاف {#MyAppName}"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\Stop-Wizz.ps1"""; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"; Comment: "إيقاف خادم Wizz المحلي"
Name: "{group}\ربط ماسح الهاتف (USB)"; Filename: "{app}\Wizz-PhoneUSB.cmd"; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"; Comment: "إنشاء نفق USB لتطبيق ماسح الهاتف"
Name: "{group}\السماح لقارئ الباركود عبر الشبكة"; Filename: "{app}\Wizz-Allow-Firewall.cmd"; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"; Comment: "السماح بالاتصال الوارد على المنفذ 52000 في جدار الحماية"
Name: "{group}\إلغاء تثبيت {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\Start-Wizz.ps1"""; WorkingDir: "{app}"; IconFilename: "{app}\{#MyAppExeName}"; Comment: "تشغيل Wizz — نقطة البيع"; Tasks: desktopicon

[InstallDelete]
; إزالة مشغّلات VBS القديمة عند الترقية من إصدار سابق.
Type: files; Name: "{app}\Wizz.vbs"
Type: files; Name: "{app}\Stop-Wizz.vbs"

[UninstallRun]
; إيقاف الخادم المحلي (المخفي) قبل حذف الملفات حتى لا يبقى ملف مقفل.
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\Stop-Wizz.ps1"""; RunOnceId: "StopWizz"; Flags: runhidden waituntilterminated

[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""{app}\Start-Wizz.ps1"""; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: shellexec nowait postinstall skipifsilent
Filename: "{app}\README-AR.txt"; Description: "{cm:LaunchProgram,README-AR.txt}"; Flags: shellexec nowait postinstall skipifsilent unchecked
