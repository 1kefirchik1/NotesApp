; Установщик приложения "Заметки". Собирается через build.cmd (или ISCC.exe installer\NotesApp.iss).
#define AppName "Заметки"
#define AppExe "NotesApp.exe"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define PublishDir "..\dist\publish"
#define WebView2Setup "MicrosoftEdgeWebview2Setup.exe"

#ifnexist AddBackslash(SourcePath) + PublishDir + "\" + AppExe
  #error Сначала соберите приложение: запустите build.cmd в корне проекта.
#endif

[Setup]
AppId={{7B1F4C52-9D0A-4E7E-9C36-2A5E8F41B6D3}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=NotesApp
DefaultDirName={autopf}\NotesApp
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=NotesApp-Setup-{#AppVersion}
SetupIconFile=..\src\NotesApp.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; Без прав администратора по умолчанию; "для всех пользователей" можно выбрать в диалоге.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
; Не даёт обновлять или удалять запущенное приложение. Имя совпадает с мьютексом в App.xaml.cs.
AppMutex=NotesApp.SingleInstance

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifexist AddBackslash(SourcePath) + "redist\" + WebView2Setup
Source: "redist\{#WebView2Setup}"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: NeedsWebView2
#endif

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
#ifexist AddBackslash(SourcePath) + "redist\" + WebView2Setup
Filename: "{tmp}\{#WebView2Setup}"; Parameters: "/silent /install"; StatusMsg: "Устанавливается Microsoft Edge WebView2..."; Check: NeedsWebView2; Flags: waituntilterminated
#endif
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; Заметки в %APPDATA%\NotesApp при удалении программы намеренно сохраняются.

[Code]
const
  WebView2Key = 'Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function HasRuntime(Root: Integer; Key: String): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(Root, Key, 'pv', Version) and (Version <> '') and (Version <> '0.0.0.0');
end;

function NeedsWebView2: Boolean;
begin
  Result := not (HasRuntime(HKLM32, 'SOFTWARE\' + WebView2Key) or HasRuntime(HKCU, 'Software\' + WebView2Key));
end;
