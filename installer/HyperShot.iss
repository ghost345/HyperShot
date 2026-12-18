; Inno Setup 6 script for HyperShot.
; Built by .github/workflows/installer.yml after build.bat /ci; run locally with
;   "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" installer\HyperShot.iss
; Expects in the repository root: HyperShot.exe, onnxruntime.dll, models\, and vcrt\ (the Visual C++
; runtime DLLs that onnxruntime.dll needs, copied next to the exe so no separate redistributable is needed).

#define AppName "HyperShot"
#define AppExe "HyperShot.exe"
#define AppVersion GetEnv("HS_VERSION")
#if AppVersion == ""
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{FD343CCF-7A42-4982-AD16-B0BBE3A086D3}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
AppPublisherURL=https://github.com/ghost345/HyperShot
AppSupportURL=https://github.com/ghost345/HyperShot/issues
AppUpdatesURL=https://github.com/ghost345/HyperShot/releases
VersionInfoVersion={#AppVersion}
; Per-user install by default (no administrator rights needed); the first page lets you install for all users.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=HyperShot-Setup-{#AppVersion}
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Ask for the language at start; the choice also becomes the interface language of HyperShot.
ShowLanguageDialog=yes

; Languages that ship with Inno Setup are added when the compiler has their .isl file (Korean and Chinese
; only come with newer Inno Setup versions); a missing one just leaves that language out of the installer.
#define LangFile(str Name) FileExists(AddBackslash(CompilerPath) + "Languages\" + Name + ".isl")

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
#if LangFile("Ukrainian")
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"
#endif
#if LangFile("German")
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
#endif
#if LangFile("French")
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
#endif
#if LangFile("Spanish")
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
#endif
#if LangFile("Italian")
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
#endif
#if LangFile("BrazilianPortuguese")
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
#endif
#if LangFile("Polish")
Name: "polish"; MessagesFile: "compiler:Languages\Polish.isl"
#endif
#if LangFile("Dutch")
Name: "dutch"; MessagesFile: "compiler:Languages\Dutch.isl"
#endif
#if LangFile("Turkish")
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
#endif
#if LangFile("Japanese")
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
#endif
#if LangFile("Korean")
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
#endif
#if LangFile("ChineseSimplified")
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#endif

[CustomMessages]
AutoStart=Start HyperShot with Windows
LaunchApp=Start HyperShot now
russian.AutoStart=Запускать HyperShot вместе с Windows
russian.LaunchApp=Запустить HyperShot
#if LangFile("Ukrainian")
ukrainian.AutoStart=Запускати HyperShot разом із Windows
ukrainian.LaunchApp=Запустити HyperShot
#endif
#if LangFile("German")
german.AutoStart=HyperShot mit Windows starten
german.LaunchApp=HyperShot jetzt starten
#endif
#if LangFile("French")
french.AutoStart=Démarrer HyperShot avec Windows
french.LaunchApp=Lancer HyperShot maintenant
#endif
#if LangFile("Spanish")
spanish.AutoStart=Iniciar HyperShot con Windows
spanish.LaunchApp=Iniciar HyperShot ahora
#endif
#if LangFile("Italian")
italian.AutoStart=Avvia HyperShot con Windows
italian.LaunchApp=Avvia HyperShot ora
#endif
#if LangFile("BrazilianPortuguese")
brazilianportuguese.AutoStart=Iniciar o HyperShot com o Windows
brazilianportuguese.LaunchApp=Iniciar o HyperShot agora
#endif
#if LangFile("Polish")
polish.AutoStart=Uruchamiaj HyperShot z Windows
polish.LaunchApp=Uruchom HyperShot teraz
#endif
#if LangFile("Dutch")
dutch.AutoStart=HyperShot starten met Windows
dutch.LaunchApp=HyperShot nu starten
#endif
#if LangFile("Turkish")
turkish.AutoStart=HyperShot'ı Windows ile başlat
turkish.LaunchApp=HyperShot'ı şimdi başlat
#endif
#if LangFile("Japanese")
japanese.AutoStart=Windows の起動時に HyperShot を開始
japanese.LaunchApp=HyperShot を今すぐ起動
#endif
#if LangFile("Korean")
korean.AutoStart=Windows 시작 시 HyperShot 실행
korean.LaunchApp=지금 HyperShot 실행
#endif
#if LangFile("ChineseSimplified")
chinesesimplified.AutoStart=随 Windows 启动 HyperShot
chinesesimplified.LaunchApp=立即启动 HyperShot
#endif

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\HyperShot.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\onnxruntime.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\vcrt\*.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\models\*"; DestDir: "{app}\models"; Flags: ignoreversion recursesubdirs
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; The same value the tray menu's "Start with Windows" item reads and writes.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[Code]
// HyperShot lives in the tray, so close it before files are replaced or removed.
procedure CloseHyperShot();
var
  rc: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM {#AppExe} /F', '', SW_HIDE, ewWaitUntilTerminated, rc);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseHyperShot();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  CloseHyperShot();
  Result := True;
end;

// Remove the autostart entry on uninstall if it points to this copy (it may also have been set from the tray menu).
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  v: String;
begin
  if CurUninstallStep = usPostUninstall then
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}', v) then
      if Pos(Lowercase(ExpandConstant('{app}')), Lowercase(v)) > 0 then
        RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppName}');
end;

// The language chosen in the installer becomes HyperShot's interface language (UiLanguage in settings.ini).
procedure SetUiLanguage();
var
  path, lang: String;
  lines: TArrayOfString;
  i, n: Integer;
  found: Boolean;
begin
  // English in the installer on a non-English Windows keeps the Windows language (HyperShot has more
  // interface languages than this installer may have).
  lang := 'auto';
  if (ActiveLanguage() = 'english') and ((GetUILanguage() and $3FF) = $09) then lang := 'en';
  if ActiveLanguage() = 'russian' then lang := 'ru';
  if ActiveLanguage() = 'ukrainian' then lang := 'uk';
  if ActiveLanguage() = 'german' then lang := 'de';
  if ActiveLanguage() = 'french' then lang := 'fr';
  if ActiveLanguage() = 'spanish' then lang := 'es';
  if ActiveLanguage() = 'italian' then lang := 'it';
  if ActiveLanguage() = 'brazilianportuguese' then lang := 'pt';
  if ActiveLanguage() = 'polish' then lang := 'pl';
  if ActiveLanguage() = 'dutch' then lang := 'nl';
  if ActiveLanguage() = 'turkish' then lang := 'tr';
  if ActiveLanguage() = 'japanese' then lang := 'ja';
  if ActiveLanguage() = 'korean' then lang := 'ko';
  if ActiveLanguage() = 'chinesesimplified' then lang := 'zh';
  path := ExpandConstant('{userappdata}\HyperShot\settings.ini');
  ForceDirectories(ExtractFileDir(path));
  found := False;
  if LoadStringsFromFile(path, lines) then
  begin
    n := GetArrayLength(lines);
    for i := 0 to n - 1 do
      if Pos('uilanguage=', Lowercase(Trim(lines[i]))) = 1 then
      begin
        lines[i] := 'UiLanguage=' + lang;
        found := True;
      end;
  end
  else
    n := 0;
  if not found then
  begin
    SetArrayLength(lines, n + 1);
    lines[n] := 'UiLanguage=' + lang;
  end;
  SaveStringsToUTF8File(path, lines, False);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then SetUiLanguage();
end;
