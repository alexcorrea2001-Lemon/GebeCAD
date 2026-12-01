; Instalador de GEBECAD Professional (Inno Setup 6).
; Se compila en GitHub Actions:  iscc /DMyVersion=0.2.0 /DPkgDir=..\out\pkg /DOutDir=..\out installer\GebeCAD.iss
; Instala solo para el usuario actual, sin permisos de administrador, en la misma
; carpeta que usa el botón de actualizar (%LocalAppData%\GebeCAD).

#ifndef MyVersion
  #error Falta /DMyVersion
#endif
#ifndef PkgDir
  #define PkgDir "..\out\pkg"
#endif
#ifndef OutDir
  #define OutDir "..\out"
#endif

[Setup]
AppId={{77323DC9-F7C6-4B34-A62D-7FAE50398B4A}
AppName=GEBECAD Professional
AppVersion={#MyVersion}
AppVerName=GEBECAD Professional {#MyVersion}
AppPublisher=GEBECAD
AppPublisherURL=https://github.com/alexcorrea2001-Lemon/GebeCAD
AppCopyright=Todos los derechos reservados.
DefaultDirName={localappdata}\GebeCAD
DisableDirPage=yes
DefaultGroupName=GEBECAD Professional
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutDir}
OutputBaseFilename=GebeCAD-Setup-{#MyVersion}
SetupIconFile=..\src\GebeCAD.App\Assets\gebecad.ico
UninstallDisplayIcon={app}\GebeCAD.exe
UninstallDisplayName=GEBECAD Professional
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "Crear un icono en el escritorio"; GroupDescription: "Iconos:"

[Files]
Source: "{#PkgDir}\GebeCAD.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PkgDir}\LEEME.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#PkgDir}\versions\{#MyVersion}\*"; DestDir: "{app}\versions\{#MyVersion}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\GEBECAD Professional"; Filename: "{app}\GebeCAD.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\GEBECAD Professional"; Filename: "{app}\GebeCAD.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\GebeCAD.exe"; Description: "Abrir GEBECAD Professional"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\versions"
Type: files; Name: "{app}\current.txt"
Type: files; Name: "{app}\previous.txt"

[Code]
// Activa la versión instalada. Si había otra activa, queda como anterior (Mayús al abrir).
// Si la activa es más nueva (llegó por el botón de actualizar), no se toca.
function VersionToInt(S: String): Int64;
var
  Parts: TArrayOfString;
  I: Integer;
  P: String;
begin
  Result := -1;
  S := Trim(S);
  for I := 0 to 2 do
  begin
    if I < 2 then
    begin
      if Pos('.', S) = 0 then Exit;
      P := Copy(S, 1, Pos('.', S) - 1);
      Delete(S, 1, Pos('.', S));
    end
    else
      P := S;
    if StrToIntDef(P, -1) < 0 then Exit;
    if I = 0 then Result := StrToInt(P) else Result := Result * 100000 + StrToInt(P);
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Current: AnsiString;
  CurrentFile: String;
begin
  if CurStep <> ssPostInstall then Exit;
  CurrentFile := ExpandConstant('{app}\current.txt');
  if LoadStringFromFile(CurrentFile, Current) then
  begin
    if VersionToInt(Current) > VersionToInt('{#MyVersion}') then Exit;
    if (Trim(Current) <> '{#MyVersion}') and (VersionToInt(Current) >= 0) then
      SaveStringToFile(ExpandConstant('{app}\previous.txt'), Trim(Current), False);
  end;
  SaveStringToFile(CurrentFile, '{#MyVersion}', False);
end;
