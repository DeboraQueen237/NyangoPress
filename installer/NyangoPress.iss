; Script Inno Setup optionnel pour NyangoPress Desktop 2.0 (100 % Pur Desktop + MySQL 8.0 direct)
#define MyAppName "NyangoPress Desktop"
#define MyAppVersion "2.0.0"
#define MyAppPublisher "NyangoPress"
#define MyAppExeName "NyangoPress.Desktop.exe"

[Setup]
AppId={{8E9A3F4B-7435-4E21-9A55-7D2868D3E101}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\NyangoPress
DefaultGroupName=NyangoPress
SetupIconFile=..\assets\branding\app.ico
UninstallDisplayIcon={app}\Desktop\{#MyAppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
OutputDir=..\dist
OutputBaseFilename=NyangoPress-InnoSetup-win-x64

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\src\NyangoPress.Desktop\bin\Release\net10.0-windows\win-x64\publish\*"; DestDir: "{app}\Desktop"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\NyangoPress Desktop"; Filename: "{app}\Desktop\{#MyAppExeName}"; IconFilename: "{app}\Desktop\Assets\app.ico"
Name: "{autodesktop}\NyangoPress Desktop"; Filename: "{app}\Desktop\{#MyAppExeName}"; IconFilename: "{app}\Desktop\Assets\app.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\Desktop\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
