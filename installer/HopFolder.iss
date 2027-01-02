#define AppName "HopFolder"
#define AppVersion "0.8.0"
#define AppFileName "HopFolder.exe"
; Names used up to 0.6.0. An upgrade replaces what an earlier setup created under them.
#define OldName "Klasör Geçiş"
#define OldFileName "KlasorGecis.exe"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
; The app reads and writes the same value (StartupSettings.ValueName).
#define RunValue "KlasorGecis"
; The app holds this while it runs, whatever its version or folder (Program.cs).
#define SessionMutex "Local\KlasorGecis.UserSession"
#define RootDir AddBackslash(SourcePath) + ".."
#define OutputFolder RootDir + "\release\setup"
#ifndef PayloadDir
  #define PayloadDir RootDir + "\release\win-x64"
#endif
#if GetVersionNumbersString(PayloadDir + "\" + AppFileName) != AppVersion + ".0"
  #error Installer payload version does not match AppVersion; build the current source and specify PayloadDir.
#endif

[Setup]
; Never change: this is how setup recognizes an earlier installation.
AppId=KlasorGecis.FolderQuickSwitch
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=HopFolder
DefaultDirName={localappdata}\Programs\HopFolder
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
UsePreviousGroup=no
PrivilegesRequired=lowest
UsePreviousPrivileges=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile={#RootDir}\src\HopFolder\app.ico
UninstallDisplayIcon={app}\{#AppFileName}
OutputDir={#OutputFolder}
OutputBaseFilename=HopFolder_Setup_{#AppVersion}_x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=yes
; Versions up to 0.6.0 stay running when Restart Manager asks them to close, which
; aborted an upgrade over a running copy. Close it once that request times out.
CloseApplications=force
RestartApplications=no
; The app and the user can change what the tasks once created. Repeating the choices of an
; earlier setup turned "Start with Windows" back on after it was switched off in Settings.
UsePreviousTasks=no
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=HopFolder Windows x64 Setup
VersionInfoProductName={#AppName}
VersionInfoProductVersion={#AppVersion}

[Languages]
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "chinesesimplified"; MessagesFile: "Languages\ChineseSimplified.isl"
Name: "hindi"; MessagesFile: "Languages\Hindi.islu"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"

[CustomMessages]
turkish.DesktopShortcut=Masaüstü kısayolu oluştur
english.DesktopShortcut=Create a desktop shortcut
chinesesimplified.DesktopShortcut=创建桌面快捷方式
hindi.DesktopShortcut=डेस्कटॉप शॉर्टकट बनाएँ
spanish.DesktopShortcut=Crear un acceso directo en el escritorio
arabic.DesktopShortcut=إنشاء اختصار على سطح المكتب
turkish.ExtraOptions=Ek seçenekler:
english.ExtraOptions=Additional options:
chinesesimplified.ExtraOptions=其他选项：
hindi.ExtraOptions=अतिरिक्त विकल्प:
spanish.ExtraOptions=Opciones adicionales:
arabic.ExtraOptions=خيارات إضافية:
turkish.StartWithWindows=Windows ile başlat (mevcut kullanıcı)
english.StartWithWindows=Start with Windows (current user)
chinesesimplified.StartWithWindows=随 Windows 启动（当前用户）
hindi.StartWithWindows=Windows के साथ शुरू करें (वर्तमान उपयोगकर्ता)
spanish.StartWithWindows=Iniciar con Windows (usuario actual)
arabic.StartWithWindows=التشغيل مع Windows (المستخدم الحالي)
turkish.LaunchApp=%1 uygulamasını başlat
english.LaunchApp=Launch %1
chinesesimplified.LaunchApp=启动 %1
hindi.LaunchApp=%1 शुरू करें
spanish.LaunchApp=Iniciar %1
arabic.LaunchApp=تشغيل %1
turkish.OldStillOpen=Klasör Geçiş (HopFolder'ın eski sürümü) hâlâ açık ve kaldırılamadı.%n%nSaatin yanındaki simgesine sağ tıklayıp Çıkış'ı seçin, sonra buradan yeniden deneyin.
english.OldStillOpen=Klasör Geçiş, the earlier version of HopFolder, is still open and could not be removed.%n%nRight-click its icon next to the clock, choose Exit, and then retry here.
chinesesimplified.OldStillOpen=HopFolder 的旧版本 Klasör Geçiş 仍在运行，无法删除。%n%n请右键单击时钟旁的图标并选择“退出”，然后在此重试。
hindi.OldStillOpen=HopFolder का पुराना संस्करण Klasör Geçiş अभी भी खुला है और हटाया नहीं जा सका।%n%nघड़ी के पास उसके आइकन पर राइट-क्लिक करके “बाहर निकलें” चुनें, फिर यहाँ पुनः प्रयास करें।
spanish.OldStillOpen=Klasör Geçiş, la versión anterior de HopFolder, sigue abierta y no se pudo quitar.%n%nHaga clic con el botón derecho en su icono junto al reloj, elija Salir y vuelva a intentarlo aquí.
arabic.OldStillOpen=لا يزال Klasör Geçiş، وهو الإصدار السابق من HopFolder، مفتوحًا وتعذرت إزالته.%n%nانقر بزر الماوس الأيمن على رمزه بجوار الساعة واختر «خروج»، ثم أعد المحاولة هنا.

[Tasks]
Name: "desktopicon"; Description: "{cm:DesktopShortcut}"; GroupDescription: "{cm:ExtraOptions}"; Flags: unchecked
Name: "autostart"; Description: "{cm:StartWithWindows}"; GroupDescription: "{cm:ExtraOptions}"; Flags: unchecked; Check: not StartsWithWindows

[Files]
Source: "{#PayloadDir}\{#AppFileName}"; DestDir: "{app}"; Flags: ignoreversion

Source: "{#PayloadDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PayloadDir}\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppFileName}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppFileName}"; Tasks: desktopicon
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppFileName}"; Check: ReplacesOldShortcut and not WizardIsTaskSelected('desktopicon')

[Registry]
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "{#RunValue}"; ValueData: """{app}\{#AppFileName}"""; Tasks: autostart

[Run]
Filename: "{app}\{#AppFileName}"; Description: "{cm:LaunchApp,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
function IsStartupProfilePath(Path: String): Boolean;
var
  I, ShareStart: Integer;
  Drive: Boolean;
begin
  Result := False;
  if Length(Path) < 3 then Exit;
  Drive := (((Path[1] >= 'A') and (Path[1] <= 'Z')) or
    ((Path[1] >= 'a') and (Path[1] <= 'z'))) and
    (Path[2] = ':') and ((Path[3] = '\') or (Path[3] = '/'));
  if not Drive then
  begin
    // Require an unambiguous UNC server and share, never a device namespace.
    if (Copy(Path, 1, 2) <> '\\') or (Path[3] = '\') or
      (Copy(Path, 1, 4) = '\\.\') or (Copy(Path, 1, 4) = '\\?\') then Exit;
    ShareStart := 3;
    while ShareStart <= Length(Path) do
    begin
      if Path[ShareStart] = '\' then Break;
      ShareStart := ShareStart + 1;
    end;
    if ShareStart >= Length(Path) then Exit;
    if Path[ShareStart + 1] = '\' then Exit;
  end;
  for I := 1 to Length(Path) do
  begin
    if (Ord(Path[I]) < 32) or ((Ord(Path[I]) >= 127) and (Ord(Path[I]) <= 159)) or
      (Pos(Path[I], '*?"<>|') > 0) then Exit;
    if (Path[I] = ':') and not (Drive and (I = 2)) then Exit;
  end;
  Result := True;
end;

function OwnsStartupCommand(Command, InstalledExe: String): Boolean;
var
  ExeCommand, Tail, Profile, ProfilePrefix: String;
  I, Slashes: Integer;
begin
  Result := False;
  ExeCommand := '"' + InstalledExe + '"';
  if CompareText(Command, ExeCommand) = 0 then
  begin
    Result := True;
    Exit;
  end;
  // Only accept the canonical command emitted by StartupSettings.CommandFor.
  // The complete quoted EXE and exact flag delimit the optional single argument.
  if CompareText(Copy(Command, 1, Length(ExeCommand)), ExeCommand) <> 0 then Exit;
  Tail := Copy(Command, Length(ExeCommand) + 1, Length(Command));
  ProfilePrefix := ' --profile-dir "';
  if Copy(Tail, 1, Length(ProfilePrefix)) <> ProfilePrefix then Exit;
  if Length(Tail) <= Length(ProfilePrefix) then Exit;
  if Tail[Length(Tail)] <> '"' then Exit;
  Profile := Copy(Tail, Length(ProfilePrefix) + 1, Length(Tail) - Length(ProfilePrefix) - 1);
  if Pos('"', Profile) <> 0 then Exit;
  Slashes := 0;
  I := Length(Profile);
  while I > 0 do
  begin
    if Profile[I] <> '\' then Break;
    Slashes := Slashes + 1;
    I := I - 1;
  end;
  // Closing quotes preceded by an odd number of slashes are literal quotes.
  if (Slashes mod 2) <> 0 then Exit;
  Delete(Profile, Length(Profile) - (Slashes div 2) + 1, Slashes div 2);
  Result := IsStartupProfilePath(Profile);
end;

// Offer the task only while this installation does not start with Windows. An unticked box
// would otherwise contradict an entry that setup keeps as it is.
function StartsWithWindows: Boolean;
var
  Command: String;
begin
  Result := RegQueryStringValue(HKCU, '{#RunKey}', '{#RunValue}', Command) and
    (OwnsStartupCommand(Command, AddBackslash(WizardDirValue) + '{#AppFileName}') or
     OwnsStartupCommand(Command, AddBackslash(WizardDirValue) + '{#OldFileName}'));
end;

var
  OldShortcut: Boolean;

function OldShortcutPath: String;
begin
  Result := ExpandConstant('{autodesktop}\{#OldName}.lnk');
end;

// True when the desktop shortcut made by an earlier setup still opens this installation.
function OwnsOldShortcut: Boolean;
var
  Shell, Item: Variant;
begin
  Result := False;
  if not FileExists(OldShortcutPath) then Exit;
  try
    // Shell.Application reads names outside the ANSI code page; WScript.Shell does not.
    Shell := CreateOleObject('Shell.Application');
    Item := Shell.NameSpace(ExtractFileDir(OldShortcutPath)).ParseName(ExtractFileName(OldShortcutPath));
    Result := CompareText(Item.GetLink.Path, ExpandConstant('{app}\{#OldFileName}')) = 0;
  except
    Log('The old desktop shortcut could not be read: ' + GetExceptionMessage);
  end;
end;

function ReplacesOldShortcut: Boolean;
begin
  Result := OldShortcut;
end;

// Point a startup entry of this installation to the renamed program; keep its profile option.
procedure RenameStartupProgram;
var
  Command, OldExe: String;
begin
  OldExe := ExpandConstant('{app}\{#OldFileName}');
  if RegQueryStringValue(HKCU, '{#RunKey}', '{#RunValue}', Command) and OwnsStartupCommand(Command, OldExe) then
    RegWriteStringValue(HKCU, '{#RunKey}', '{#RunValue}',
      '"' + ExpandConstant('{app}\{#AppFileName}') + '"' + Copy(Command, Length(OldExe) + 3, Length(Command)));
end;

// Setup installs under a new file name, so it has to be told to close the old program.
procedure RegisterExtraCloseApplicationsResources;
begin
  RegisterExtraCloseApplicationsResource(False, ExpandConstant('{app}\{#OldFileName}'));
end;

// Runs after the new files are in place: a cancelled upgrade keeps the old program usable.
procedure RemoveOldProgram;
var
  OldExe, OldGroup: String;
  Search: TFindRec;
begin
  OldExe := ExpandConstant('{app}\{#OldFileName}');
  while FileExists(OldExe) and not DeleteFile(OldExe) do
    if SuppressibleMsgBox(CustomMessage('OldStillOpen'), mbError, MB_RETRYCANCEL, IDCANCEL) <> IDRETRY then
    begin
      Log('The old program is still in use and was not removed: ' + OldExe);
      Break;
    end;
  OldGroup := ExpandConstant('{userprograms}\{#OldName}');
  if FindFirst(OldGroup + '\*{#OldName}*.lnk', Search) then
  try
    repeat
      DeleteFile(OldGroup + '\' + Search.Name);
    until not FindNext(Search);
  finally
    FindClose(Search);
  end;
  RemoveDir(OldGroup);
end;

var
  WasRunning: Boolean;

// Called before setup closes the program.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  WasRunning := CheckForMutexes('{#SessionMutex}');
  Result := '';
end;

// A silent upgrade, for example by winget, has no last page that offers to start the program.
// Nothing is started when it was not running before, or when a copy that setup did not close still runs.
procedure RestartProgram;
var
  Exe, Command, Options: String;
  Code: Integer;
begin
  if not WizardSilent or not WasRunning or CheckForMutexes('{#SessionMutex}') then Exit;
  Exe := ExpandConstant('{app}\{#AppFileName}');
  if RegQueryStringValue(HKCU, '{#RunKey}', '{#RunValue}', Command) and OwnsStartupCommand(Command, Exe) then
    Options := Trim(Copy(Command, Length(Exe) + 3, Length(Command)));
  if not ExecAsOriginalUser(Exe, Options, '', SW_SHOWNORMAL, ewNoWait, Code) then
    Log('The program could not be started again: ' + SysErrorMessage(Code));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then OldShortcut := OwnsOldShortcut;
  if CurStep = ssPostInstall then
  begin
    if OldShortcut then DeleteFile(OldShortcutPath);
    RenameStartupProgram;
    RemoveOldProgram;
    RestartProgram;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  AutoRunValue, InstalledExe: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    InstalledExe := ExpandConstant('{app}\{#AppFileName}');
    if RegQueryStringValue(HKCU, '{#RunKey}', '{#RunValue}', AutoRunValue) then
    begin
      // Remove ONLY the startup entry associated with this installation.
      // Preserve a user's independent portable copy or another installation.
      if OwnsStartupCommand(AutoRunValue, InstalledExe) then
        RegDeleteValue(HKCU, '{#RunKey}', '{#RunValue}');
    end;
  end;
end;
