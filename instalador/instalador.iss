#ifndef Version
  #define Version "2.0.0"
#endif
#define Exe "Telemetria-Canopolis.exe"
[Setup]
AppId={{7C1B6B0E-5B0B-4E0B-9F6C-3D9C7E2A41C7}
AppName=Telemetría Canópolis
AppVersion={#Version}
AppVerName=Telemetría Canópolis {#Version}
AppPublisher=Canópolis
AppPublisherURL=https://github.com/canopolis/Telemetria-Canopolis
VersionInfoVersion={#Version}
DefaultDirName={autopf}\Telemetria Canopolis
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=admin
MinVersion=10.0
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
SetupIconFile=..\src\icono.ico
UninstallDisplayIcon={app}\{#Exe}
UninstallDisplayName=Telemetría Canópolis
OutputDir=..\salida
OutputBaseFilename=Telemetria-Canopolis-Instalador-{#Version}
Compression=lzma2
SolidCompression=yes
CloseApplications=no
[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
[Tasks]
Name: "inicio"; Description: "Iniciar con Windows (vigila desde que enciendes la PC)"
Name: "escritorio"; Description: "Crear un acceso directo en el Escritorio"
[Files]
Source: "..\salida\{#Exe}"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{autoprograms}\Telemetría Canópolis"; Filename: "{app}\{#Exe}"
Name: "{autodesktop}\Telemetría Canópolis"; Filename: "{app}\{#Exe}"; Tasks: escritorio
[Run]
Filename: "{app}\{#Exe}"; Parameters: "--registrar {code:Inicio}"; Flags: runhidden waituntilterminated; StatusMsg: "Preparando la vigilancia..."
Filename: "{app}\{#Exe}"; Description: "Abrir Telemetría Canópolis"; Flags: postinstall nowait skipifsilent
[Code]
var Deshacer: Boolean;
function Inicio(P: String): String;
begin
  if WizardIsTaskSelected('inicio') then Result := '1' else Result := '0';
end;
function InitializeSetup: Boolean;
var R: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', R) and (R >= 528040);
  if not Result then SuppressibleMsgBox('Hace falta .NET Framework 4.8, que viene con Windows 10 versión 1903 o posterior.', mbError, MB_OK, IDOK);
end;
function PrepareToInstall(var N: Boolean): String;
var C: Integer;
begin
  if FileExists(ExpandConstant('{app}\{#Exe}')) then Exec(ExpandConstant('{app}\{#Exe}'), '--salir', '', SW_HIDE, ewWaitUntilTerminated, C);
  Result := '';
end;
function InitializeUninstall: Boolean;
var R: Integer;
begin
  R := SuppressibleMsgBox('¿Quieres deshacer también los bloqueos?' + #13#10#13#10 + 'Sí: todo vuelve a como estaba antes.' + #13#10 + 'No: se quita el programa y los bloqueos se quedan puestos.', mbConfirmation, MB_YESNOCANCEL, IDYES);
  Deshacer := R = IDYES; Result := R <> IDCANCEL;
end;
procedure CurUninstallStepChanged(P: TUninstallStep);
var C: Integer; E: String;
begin
  E := ExpandConstant('{app}\{#Exe}');
  if P = usUninstall then begin
    Exec(E, '--salir', '', SW_HIDE, ewWaitUntilTerminated, C);
    if Deshacer then begin
      if (not Exec(E, '--deshacer-todo', '', SW_HIDE, ewWaitUntilTerminated, C)) or (C <> 0) then begin
        Deshacer := False;
        SuppressibleMsgBox('No pude deshacer todos los bloqueos. Guardo los datos para que puedas instalar el programa otra vez y repetirlo.', mbError, MB_OK, IDOK);
      end;
    end;
    Exec(E, '--quitar', '', SW_HIDE, ewWaitUntilTerminated, C);
  end;
  if (P = usPostUninstall) and Deshacer then begin
    DelTree(ExpandConstant('{commonappdata}\Telemetria Canopolis'), True, True, True);
    RegDeleteKeyIncludingSubkeys(HKLM64, 'SOFTWARE\Canopolis\Telemetria');
    RegDeleteKeyIfEmpty(HKLM64, 'SOFTWARE\Canopolis');
  end;
end;
; Se compila y se prueba en GitHub Actions; ver .github/workflows/compilar.yml
