#ifndef OutputDirPath
  #error OutputDirPath must be supplied
#endif
#ifndef FullSetupSHA256
  #error FullSetupSHA256 must be the verified full installer hash
#endif
#if Len(FullSetupSHA256) != 64
  #error Expected a 64-character SHA256
#endif
#define AppVersion "0.1.38"
#define AppLabel "0.1.38-preview"
#define FullSetupURL "https://github.com/yama-books/komu-desk/releases/download/v" + AppLabel + "/KOMU-DESK-Setup.exe"

[Setup]
AppId={{B45CCB73-07B2-48B9-B953-266AFD6C0651}
AppName=KOMU DESK Web Setup
AppVersion={#AppLabel}
AppVerName=KOMU DESK {#AppLabel}
AppPublisher=KOMU DESK
AppPublisherURL=https://github.com/yama-books/komu-desk
DefaultDirName={localappdata}\Programs\KOMU DESK
CreateAppDir=no
Uninstallable=no
DisableWelcomePage=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0
SetupMutex=Local\KomuDesk.WebSetup
CloseApplications=no
RestartApplications=no
SetupIconFile=..\src\KomuDesk.Desktop\Assets\Tray\cat-02.ico
OutputDir={#OutputDirPath}
OutputBaseFilename=KOMU-DESK-Web-Setup
Compression=lzma2
WizardStyle=modern
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=KOMU DESK Web Setup
VersionInfoProductName=KOMU DESK
VersionInfoProductVersion={#AppVersion}.0
VersionInfoProductTextVersion={#AppLabel}
#ifdef SignedBuild
SignTool=komu
#endif

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Code]
var
  DownloadPage: TDownloadWizardPage;
  ChildSucceeded: Boolean;

function InitializeSetup(): Boolean;
begin
  { This is an interactive launcher, not an unattended installer. }
  Result := not WizardSilent;
end;

procedure InitializeWizard();
begin
  ChildSucceeded := False;
  DownloadPage := CreateDownloadPage('KOMU DESK を取得',
    '署名未取得の評価版です。照合済みのインストーラーを取得します。', nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
  WizardForm.WelcomeLabel2.Caption :=
    '次へを押すと、この版の正式配布ファイルを取得・SHA-256照合し、通常のインストーラーを開きます。' + #13#10 +
    'インターネット接続が必要です。校務端末の規則に従ってください。';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  ExitCode: Integer;
  FileName: String;
begin
  Result := True;
  if CurPageID <> wpWelcome then exit;
  if ChildSucceeded then exit;
  Result := False;
  DownloadPage.Clear;
  DownloadPage.Add('{#FullSetupURL}', 'KOMU-DESK-Setup.exe', '{#FullSetupSHA256}');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      FileName := ExpandConstant('{tmp}\KOMU-DESK-Setup.exe');
      if CompareText(GetSHA256OfFile(FileName), '{#FullSetupSHA256}') <> 0 then
        RaiseException('SHA-256 mismatch');
    except
      MsgBox('ダウンロードまたは照合に失敗しました。通常のオフライン版を利用するか、接続を確認してください。', mbError, MB_OK);
      exit;
    end;
  finally
    DownloadPage.Hide;
  end;
  if not Exec(FileName, '', ExpandConstant('{tmp}'), SW_SHOW, ewWaitUntilTerminated, ExitCode) then begin
    MsgBox('インストーラーを起動できませんでした。', mbError, MB_OK);
    exit;
  end;
  if ExitCode <> 0 then begin
    MsgBox('インストールが取り消されたか、完了しませんでした。', mbInformation, MB_OK);
    exit;
  end;
  ChildSucceeded := True;
  Result := True;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not ChildSucceeded then Result := '通常のインストーラーによる導入が完了していません。';
end;
