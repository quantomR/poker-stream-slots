; Inno Setup скрипт за PokerStreamSlots
;   ISCC.exe /DAppVer=1.0.0 installer\setup.iss
#define AppName "PokerStreamSlots"
#ifndef AppVer
  #define AppVer "0.1.0"
#endif
#define AppExe  "PokerStreamSlots.exe"

[Setup]
AppId={{5370EF11-9886-4C6E-A405-98A7B78B0E04}
AppName={#AppName}
AppVersion={#AppVer}
AppPublisher=quantomR
AppPublisherURL=https://github.com/quantomR/poker-stream-slots
DefaultDirName={localappdata}\Programs\PokerStreamSlots
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\release
OutputBaseFilename=PokerStreamSlotsSetup
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "bg"; MessagesFile: "compiler:Languages\Bulgarian.isl"

[CustomMessages]
en.DesktopIcon=Desktop shortcut
bg.DesktopIcon=Иконка на десктопа
en.StartupIcon=Start with Windows
bg.StartupIcon=Стартирай с Windows
en.Extra=Additional:
bg.Extra=Допълнително:
en.HowTo=How to use (demo)
bg.HowTo=Как се ползва (демо)
en.Launch=Launch PokerStreamSlots
bg.Launch=Стартирай PokerStreamSlots
en.OpenDemo=Open the demo (how to use and set up OBS)
bg.OpenDemo=Отвори демото (как се ползва и как се настройва OBS)

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; GroupDescription: "{cm:Extra}"
Name: "startup"; Description: "{cm:StartupIcon}"; GroupDescription: "{cm:Extra}"; Flags: unchecked

[Files]
Source: "..\dist\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
; демото/туториалът (BG + EN) и снимката с OBS настройките
Source: "..\demo\PokerStreamSlots-demo.html"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\demo\PokerStreamSlots-demo-en.html"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\obs-capture-method.png"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{userprograms}\{#AppName} - {cm:HowTo}"; Filename: "{app}\PokerStreamSlots-demo.html"; Languages: bg
Name: "{userprograms}\{#AppName} - {cm:HowTo}"; Filename: "{app}\PokerStreamSlots-demo-en.html"; Languages: en
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon
Name: "{userstartup}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: startup

[Run]
; първа инсталация: по избор отваря демото и пуска програмата
Filename: "{app}\PokerStreamSlots-demo.html"; Description: "{cm:OpenDemo}"; Flags: postinstall shellexec skipifsilent; Languages: bg
Filename: "{app}\PokerStreamSlots-demo-en.html"; Description: "{cm:OpenDemo}"; Flags: postinstall shellexec skipifsilent; Languages: en
Filename: "{app}\{#AppExe}"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent
; при автоматично обновяване (тихо) – пуска програмата отново
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: WizardSilent
