; Markle Inno Setup スクリプト (777Labs)
; 注意: 日本語表示のため必ず UTF-8 (BOM付き: EF BB BF) + CRLF で保存すること

#define MyAppName "Markle"
#define MyAppVersion "1.1.0"
#define MyAppPublisher "777Labs"
#define MyAppExeName "Markle.exe"

[Setup]
; アプリ固有のGUID（公開後のバージョンアップでも絶対に変更しないこと。開き波括弧のみ二重 {{ にする）
AppId={{714D7CA7-3AAF-4244-805C-0799AC3809CF}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\777Labs\{#MyAppName}
DefaultGroupName=777Labs\{#MyAppName}
AllowNoIcons=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
AppMutex=Local\Markle.Windows.SingleInstance
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\dist
OutputBaseFilename=Markle_Setup_v{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Excludes: "*.pdb,createdump.exe"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{#MyAppName} をアンインストール"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  UserDataDir: string;
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
  begin
    UserDataDir := ExpandConstant('{localappdata}\777Labs\{#MyAppName}');
    if DirExists(UserDataDir) then
    begin
      if MsgBox(
        'ユーザー領域に保存されている設定ファイルおよびファイル履歴データ' + #13#10 +
        '（' + UserDataDir + '）も一緒に削除しますか？' + #13#10#13#10 +
        '※ 再インストール時に設定や履歴を引き継ぐ場合は「いいえ」を選択してください。',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      begin
        DelTree(UserDataDir, True, True, True);
      end;
    end;
  end;
end;
