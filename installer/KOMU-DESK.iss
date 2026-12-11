#ifndef PublishDir
  #error PublishDir must point at verified self-contained publish files
#endif
#ifndef OutputDirPath
  #error OutputDirPath must be supplied
#endif
#define AppVersion "0.1.39"
#define AppLabel "0.1.39-preview"

[Setup]
AppId={{6C9F8A23-AB71-462E-93FA-AB38A913167C}
AppName=KOMU DESK
AppVersion={#AppLabel}
AppVerName=KOMU DESK {#AppLabel}
AppPublisher=KOMU DESK
AppPublisherURL=https://github.com/yama-books/komu-desk
AppUpdatesURL=https://github.com/yama-books/komu-desk/releases
AppSupportURL=https://github.com/yama-books/komu-desk/issues
DefaultDirName={localappdata}\Programs\KOMU DESK
DefaultGroupName=KOMU DESK
DisableProgramGroupPage=no
AllowNoIcons=no
DisableDirPage=no
AppendDefaultDirName=no
AllowRootDirectory=no
AllowNetworkDrive=no
AllowUNCPath=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
AppMutex=Local\KomuDesk.Desktop
SetupMutex=Local\KomuDesk.Setup
CloseApplications=no
RestartApplications=no
UninstallDisplayIcon={app}\KOMU-DESK.exe
SetupIconFile=..\src\KomuDesk.Desktop\Assets\Tray\cat-02.ico
OutputDir={#OutputDirPath}
OutputBaseFilename=KOMU-DESK-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
WizardResizable=yes
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=KOMU DESK Setup
VersionInfoProductName=KOMU DESK
VersionInfoProductVersion={#AppVersion}.0
VersionInfoProductTextVersion={#AppLabel}
#ifdef SignedBuild
SignTool=komu
SignedUninstaller=yes
#endif

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
japanese.Desktop=デスクトップにショートカットを作成する
japanese.Startup=Windowsにサインインしたときに自動起動する
japanese.Launch=KOMU DESK を起動する
japanese.SafePath=ローカル固定ドライブ上の専用の空フォルダーを指定してください。校務データ領域、システム領域、リンク先は使用できません。
japanese.ExistingInstall=既存のインストール先を使用してください。移動する場合はアプリを終了し、アンインストールしてから再インストールしてください。
japanese.NewerVersion=インストール先に新しい版または確認できない実行ファイルがあります。上書きしません。
japanese.UninstallNote=校務データ・設定・既存の更新版フォルダーは安全のため保持します。ショートカットと初回インストールのファイルを削除します。
english.Desktop=Create a desktop shortcut
english.Startup=Start KOMU DESK when I sign in
english.Launch=Launch KOMU DESK
english.SafePath=Choose a dedicated empty folder on a local fixed drive. Data, system paths and links are not allowed.
english.ExistingInstall=Use the registered installation folder. To move, uninstall first and reinstall.
english.NewerVersion=A newer or unrecognized executable is present. Setup will not overwrite it.
english.UninstallNote=School data, settings and existing update folders will be retained. Installed files and shortcuts will be removed.

[Tasks]
Name: "desktopicon"; Description: "{cm:Desktop}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "{cm:Startup}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\KOMU DESK"; Filename: "{app}\KOMU-DESK.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\KOMU DESK"; Filename: "{app}\KOMU-DESK.exe"; WorkingDir: "{app}"; Tasks: desktopicon
Name: "{userstartup}\KOMU DESK"; Filename: "{app}\KOMU-DESK.exe"; WorkingDir: "{app}"; Tasks: startup

[Registry]
Root: HKCU; Subkey: "Software\KOMU DESK\Installer"; ValueType: string; ValueName: "InstallDir"; ValueData: "{app}"; Flags: uninsdeletevalue uninsdeletekeyifempty

[Run]
Filename: "{app}\KOMU-DESK.exe"; Description: "{cm:Launch}"; Flags: nowait postinstall skipifsilent runasoriginaluser unchecked

[Code]
function GetFileAttributesW(Path: String): LongWord;
  external 'GetFileAttributesW@kernel32.dll stdcall';
function GetDriveTypeW(Path: String): Integer;
  external 'GetDriveTypeW@kernel32.dll stdcall';

function Canonical(Path: String): String;
begin
  Result := Lowercase(ExpandFileName(Path));
  while (Length(Result) > 3) and (Result[Length(Result)] = '\') do
    Delete(Result, Length(Result), 1);
end;

function InTree(Path, Root: String): Boolean;
begin
  Path := Canonical(Path);
  Root := Canonical(Root);
  Result := (Path = Root) or (Pos(AddBackslash(Root), Path) = 1);
end;

function Overlap(Path, Root: String): Boolean;
begin
  Result := InTree(Path, Root) or InTree(Root, Path);
end;

function NoLinks(Path: String): Boolean;
var
  Attr: LongWord;
  Parent: String;
begin
  Result := False;
  Path := Canonical(Path);
  while Length(Path) >= 3 do begin
    Attr := GetFileAttributesW(Path);
    if Attr <> $FFFFFFFF then begin
      if (Attr and $400) <> 0 then Exit;
      if (Attr and $10) = 0 then Exit;
    end;
    Parent := ExtractFileDir(Path);
    if (Parent = Path) or (Length(Parent) < 3) then Break;
    Path := Parent;
  end;
  Result := True;
end;

function EmptyDir(Path: String): Boolean;
var
  R: TFindRec;
begin
  Result := True;
  if not DirExists(Path) then Exit;
  if FindFirst(AddBackslash(Path) + '*', R) then begin
    try
      repeat
        if (R.Name <> '.') and (R.Name <> '..') then begin
          Result := False;
          Exit;
        end;
      until not FindNext(R);
    finally
      FindClose(R);
    end;
  end;
end;

function SafeTree(Path: String; Depth: Integer; var Count: Integer): Boolean;
var
  R: TFindRec;
  Child: String;
  Attr: LongWord;
begin
  Result := False;
  if Depth > 40 then Exit;
  if FindFirst(AddBackslash(Path) + '*', R) then begin
    try
      repeat
        if (R.Name <> '.') and (R.Name <> '..') then begin
          Count := Count + 1;
          if Count > 5000 then Exit;
          Child := AddBackslash(Path) + R.Name;
          Attr := GetFileAttributesW(Child);
          if (Attr = $FFFFFFFF) or ((Attr and $400) <> 0) then Exit;
          if ((Attr and $10) <> 0) then
            if not SafeTree(Child, Depth + 1, Count) then Exit;
        end;
      until not FindNext(R);
    finally
      FindClose(R);
    end;
  end;
  Result := True;
end;

function RegisteredDir(var Path: String): Boolean;
begin
  Result := RegQueryStringValue(HKCU, 'Software\KOMU DESK\Installer', 'InstallDir', Path);
end;

function CheckDestination(Path: String): String;
var
  Existing, Drive, Exe: String;
  V: Int64;
  Count: Integer;
begin
  Result := CustomMessage('SafePath');
  Path := Canonical(Path);
  Drive := ExtractFileDrive(Path);
  if (Length(Drive) <> 2) or (Length(Path) <= 3) then Exit;
  if GetDriveTypeW(AddBackslash(Drive)) <> 3 then Exit;
  if Overlap(Path, ExpandConstant('{localappdata}\KOMU DESK')) or
     Overlap(Path, ExpandConstant('{win}')) or
     Overlap(Path, ExpandConstant('{pf}')) or
     Overlap(Path, ExpandConstant('{localappdata}\Temp')) then Exit;
  if not NoLinks(Path) then Exit;
  if RegisteredDir(Existing) then begin
    if Canonical(Existing) <> Path then begin
      Result := CustomMessage('ExistingInstall');
      Exit;
    end;
    Count := 0;
    if DirExists(Path) and (not SafeTree(Path, 0, Count)) then Exit;
    Exe := AddBackslash(Path) + 'KOMU-DESK.exe';
    if FileExists(Exe) then begin
      if not GetPackedVersion(Exe, V) then begin
        Result := CustomMessage('NewerVersion');
        Exit;
      end;
      if ComparePackedVersion(V, PackVersionComponents(0,1,39,0)) > 0 then begin
        Log('Registered executable version exceeds installer version.');
        Result := CustomMessage('NewerVersion');
        Exit;
      end;
    end;
  end else if not EmptyDir(Path) then Exit;
  Result := '';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var S: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    S := CheckDestination(WizardDirValue);
    if S <> '' then begin
      Log('Destination validation refused: ' + S);
      if not WizardSilent then MsgBox(S, mbError, MB_OK);
      Result := False;
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := CheckDestination(WizardDirValue);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var Existing: String;
begin
  if (CurStep = ssInstall) and RegisteredDir(Existing) then begin
    if not WizardIsTaskSelected('startup') then
      DeleteFile(ExpandConstant('{userstartup}\KOMU DESK.lnk'));
    if not WizardIsTaskSelected('desktopicon') then
      DeleteFile(ExpandConstant('{userdesktop}\KOMU DESK.lnk'));
  end;
end;

procedure InitializeUninstallProgressForm;
begin
  if not UninstallSilent then
    MsgBox(CustomMessage('UninstallNote'), mbInformation, MB_OK);
end;
