; Установщик приложения "Заметки". Собирается через build.cmd (или ISCC.exe installer\NotesApp.iss).
#define AppName "Заметки"
#define AppExe "NotesApp.exe"
#ifndef AppVersion
  #define AppVersion "1.1.0"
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
; Проводник сразу узнаёт о новых способах открытия файлов.
ChangesAssociations=yes
; Не даёт обновлять или удалять запущенное приложение. Имя совпадает с мьютексом в SingleInstance.cs.
AppMutex=NotesApp.SingleInstance

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "contextmenu"; Description: "Добавить пункт «Открыть в Заметках» в меню файлов"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs
#ifexist AddBackslash(SourcePath) + "redist\" + WebView2Setup
Source: "redist\{#WebView2Setup}"; DestDir: "{tmp}"; Flags: deleteafterinstall; Check: NeedsWebView2
#endif

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Приложение только добавляется в "Открыть с помощью". Программы по умолчанию не меняются.
Root: HKA; Subkey: "Software\Classes\NotesApp.File"; ValueType: string; ValueData: "Текстовый файл"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\NotesApp.File\DefaultIcon"; ValueType: string; ValueData: "{app}\{#AppExe},0"
Root: HKA; Subkey: "Software\Classes\NotesApp.File\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExe}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.txt\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.md\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.log\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.csv\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.json\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.xml\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.ini\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.cfg\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.conf\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.yaml\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.yml\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.srt\OpenWithProgids"; ValueType: string; ValueName: "NotesApp.File"; ValueData: ""; Flags: uninsdeletevalue
; Выбор приложения для любого другого типа файла.
Root: HKA; Subkey: "Software\Classes\Applications\{#AppExe}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#AppName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\{#AppExe}\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExe}"" ""%1"""
; Пункт в контекстном меню (в Windows 11 он находится в "Показать дополнительные параметры").
Root: HKA; Subkey: "Software\Classes\*\shell\NotesApp"; ValueType: string; ValueData: "Открыть в Заметках"; Flags: uninsdeletekey; Tasks: contextmenu
Root: HKA; Subkey: "Software\Classes\*\shell\NotesApp"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\{#AppExe}"; Tasks: contextmenu
Root: HKA; Subkey: "Software\Classes\*\shell\NotesApp\command"; ValueType: string; ValueData: """{app}\{#AppExe}"" ""%1"""; Tasks: contextmenu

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
