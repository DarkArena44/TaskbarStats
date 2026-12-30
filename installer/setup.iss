; The installer, dist\TaskbarStats-Setup.exe. build.ps1 gives the version and the folders.
; Installs for the current user only, so Windows does not ask for administrator rights.
#ifndef Version
  #error Run build.ps1
#endif
#define Id "{A6A0B5B2-5C9B-4F0E-8E35-7C6E0C9A2D14}"

[Setup]
AppId={{#Id}
AppName=TaskbarStats
AppVersion={#Version}
AppVerName=TaskbarStats
AppPublisher=DarkArena44
AppPublisherURL=https://github.com/DarkArena44/TaskbarStats
VersionInfoVersion={#Version}
DefaultDirName={code:DefaultFolder}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SourceDir=..
OutputDir={#Output}
OutputBaseFilename=TaskbarStats-Setup
; The exe is already compressed.
Compression=lzma2/fast
SetupIconFile=installer\app.ico
UninstallDisplayIcon={app}\TaskbarStats.exe
WizardStyle=modern dark
WizardImageFile=installer\images\side-*.png
WizardSmallImageFile=installer\images\logo-*.png
WizardSmallImageBackColor=none
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes
DisableReadyPage=yes
DirExistsWarning=no
; PrepareToInstall closes the app.
CloseApplications=no

[Languages]
Name: fr; MessagesFile: compiler:Languages\French.isl

[Messages]
SetupWindowTitle=Installation de %1
UninstallAppFullTitle=Désinstallation de %1
WelcomeLabel1=Installe TaskbarStats
WelcomeLabel2=TaskbarStats s'installe sur ton PC en quelques étapes. S'il est ouvert, il se ferme tout seul le temps de l'installation.
ClickNext=Clique sur Suivant pour commencer.
WizardSelectDir=Choisis le dossier d'installation
SelectDirDesc=Choisis où installer TaskbarStats.
SelectDirLabel3=TaskbarStats va s'installer dans le dossier ci-dessous.
SelectDirBrowseLabel=Pour en choisir un autre, clique sur Parcourir. Clique sur Installer pour lancer l'installation.
DiskSpaceMBLabel=Espace requis : [mb] Mo
WizardPreparing=Préparation
PreparingDesc=Encore un instant.
WizardInstalling=Installation en cours
InstallingLabel=TaskbarStats s'installe sur ton PC, patiente quelques instants.
FinishedHeadingLabel=TaskbarStats est installé
FinishedLabel=Tes stats s'affichent à gauche de la barre des tâches. Clique sur une valeur pour ouvrir son panneau.
FinishedLabelNoIcons=Tes stats s'affichent à gauche de la barre des tâches. Clique sur une valeur pour ouvrir son panneau.
ClickFinish=
ExitSetupMessage=L'installation n'est pas terminée. Si tu quittes maintenant, TaskbarStats ne sera pas installé.%n%nQuitter quand même ?
ConfirmUninstall=Désinstaller %1 ?
UninstallStatusLabel=%1 se désinstalle de ton PC, patiente quelques instants.
UninstalledAll=%1 est désinstallé.

[Files]
Source: dist\TaskbarStats.exe; DestDir: {app}; Flags: ignoreversion
Source: dist\THIRD-PARTY-NOTICES.txt; DestDir: {app}; Flags: ignoreversion
Source: LICENSE; DestDir: {app}; DestName: LICENSE.txt; Flags: ignoreversion

[Icons]
Name: {autoprograms}\TaskbarStats; Filename: {app}\TaskbarStats.exe; Comment: CPU, RAM, disque, réseau et GPU dans la barre des tâches

[Run]
; With the windows, the last page starts the app.
Filename: {app}\TaskbarStats.exe; Flags: nowait; Check: WizardSilent

[UninstallDelete]
Type: files; Name: {autodesktop}\TaskbarStats.lnk

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';

var
  Updating, HadAutostart: Boolean;
  StartNow, StartWithWindows, DesktopShortcut: TNewCheckBox;

function MsiEnumRelatedProducts(UpgradeCode: String; Reserved, Index: Cardinal; Product: String): Cardinal;
  external 'MsiEnumRelatedProductsW@msi.dll stdcall';

function DefaultFolder(Param: String): String;
begin
  { Versions 1.1 and 1.2 were installed by a .msi, which left the folder here. }
  if not RegQueryStringValue(HKCU, 'Software\TaskbarStats', 'Folder', Result) or (Result = '') then
    Result := ExpandConstant('{localappdata}\Programs\TaskbarStats');
  Result := RemoveBackslashUnlessRoot(Result);
end;

function InitializeSetup: Boolean;
begin
  Updating := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}_is1');
  HadAutostart := RegValueExists(HKCU, RunKey, 'TaskbarStats');
  Result := True;
end;

function AddCheckBox(Caption: String; Checked: Boolean): TNewCheckBox;
begin
  Result := TNewCheckBox.Create(WizardForm);
  Result.Parent := WizardForm.FinishedPage;
  Result.Left := WizardForm.FinishedLabel.Left;
  Result.Width := WizardForm.FinishedLabel.Width;
  Result.Height := ScaleY(20);
  Result.Caption := Caption;
  Result.Checked := Checked;
end;

procedure InitializeWizard;
var
  OldInstall: String;
begin
  RegQueryStringValue(HKCU, 'Software\TaskbarStats', 'Folder', OldInstall);
  StartNow := AddCheckBox('Lancer TaskbarStats', True);
  StartWithWindows := AddCheckBox('Lancer au démarrage de Windows', HadAutostart or not (Updating or (OldInstall <> '')));
  DesktopShortcut := AddCheckBox('Créer un raccourci sur le bureau',
    not Updating or FileExists(ExpandConstant('{autodesktop}\TaskbarStats.lnk')));
end;

procedure CurPageChanged(Page: Integer);
var
  Top: Integer;
begin
  if Page = wpSelectDir then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall)
  else if Page = wpFinished then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonFinish)
  else
    WizardForm.NextButton.Caption := SetupMessage(msgButtonNext);

  if Page = wpFinished then begin
    Top := WizardForm.FinishedLabel.Top + WizardForm.FinishedLabel.Height + ScaleY(20);
    StartNow.Top := Top;
    StartWithWindows.Top := Top + ScaleY(28);
    DesktopShortcut.Top := Top + ScaleY(56);
  end;
end;

procedure SetAutostart(Enabled: Boolean);
begin
  if Enabled then
    RegWriteStringValue(HKCU, RunKey, 'TaskbarStats', '"' + ExpandConstant('{app}\TaskbarStats.exe') + '"')
  else
    RegDeleteValue(HKCU, RunKey, 'TaskbarStats');
end;

{ True when no copy runs any more. A copy with administrator rights cannot be closed from here. }
function CloseApp: Boolean;
var
  I, Code: Integer;
begin
  Result := False;
  for I := 1 to 20 do begin
    if not Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TaskbarStats.exe', '', SW_HIDE, ewWaitUntilTerminated, Code) then
      Exit;
    if Code = 128 then begin
      Result := True;
      Exit;
    end;
    Sleep(250);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Product: String;
  Code: Integer;
begin
  Result := '';
  if not CloseApp then begin
    Result := 'TaskbarStats est encore ouvert. Ferme-le (clic droit sur la barre, puis « Quitter »), puis relance l''installation.';
    Exit;
  end;
  { The .msi of versions 1.1 and 1.2 would stay next to this one in the installed apps. }
  Product := StringOfChar(' ', 39);
  if MsiEnumRelatedProducts('{7D0B6C0E-5B0C-4C39-9C1E-3E1B8E0F5A47}', 0, 0, Product) = 0 then begin
    Exec(ExpandConstant('{sys}\msiexec.exe'), '/x ' + Copy(Product, 1, 38) + ' /qn /norestart', '', SW_HIDE, ewWaitUntilTerminated, Code);
    Log('Removing the old version ended with code ' + IntToStr(Code));
    if (Code <> 0) and (Code <> 1605) and (Code <> 3010) then
      Result := 'L''ancienne version n''a pas pu être retirée. Désinstalle-la dans Paramètres > Applications, puis relance l''installation.';
  end;
end;

procedure CurStepChanged(Step: TSetupStep);
begin
  { Removing the old version forgets it, and the folder may have changed. }
  if (Step = ssPostInstall) and HadAutostart then
    SetAutostart(True);
end;

function NextButtonClick(Page: Integer): Boolean;
var
  Shortcut: String;
  Code: Integer;
begin
  Result := True;
  if (Page = wpSelectDir) and ((Pos(Lowercase(ExpandConstant('{commonpf64}')), Lowercase(WizardDirValue)) = 1)
    or (Pos(Lowercase(ExpandConstant('{commonpf32}')), Lowercase(WizardDirValue)) = 1)) then begin
    MsgBox('Ce dossier demande les droits administrateur. Choisis-en un à toi, par exemple :' + #13#10#13#10
      + ExpandConstant('{localappdata}\Programs\TaskbarStats'), mbError, MB_OK);
    Result := False;
  end;
  if (Page = wpFinished) and not WizardSilent then begin
    SetAutostart(StartWithWindows.Checked);
    Shortcut := ExpandConstant('{autodesktop}\TaskbarStats.lnk');
    if DesktopShortcut.Checked then
      CreateShellLink(Shortcut, '', ExpandConstant('{app}\TaskbarStats.exe'), '', ExpandConstant('{app}'), '', 0, SW_SHOWNORMAL)
    else
      DeleteFile(Shortcut);
    if StartNow.Checked then
      ExecAsOriginalUser(ExpandConstant('{app}\TaskbarStats.exe'), '', ExpandConstant('{app}'), SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then begin
    CloseApp;
    SetAutostart(False);
  end;
end;
