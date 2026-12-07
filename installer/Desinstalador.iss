; Instalador (Setup.exe) do Desinstalador — script do Inno Setup 6 (https://jrsoftware.org/isinfo.php).
;
; Como gerar: execute installer\compilar-instalador.ps1 no Windows. Ele publica a interface e o serviço
; em "artifacts\" e chama o compilador do Inno Setup (ISCC.exe) com este arquivo.
;
; ATENÇÃO: este script AINDA NÃO foi compilado nem executado num Windows real. Teste o Setup.exe gerado
; em uma máquina virtual antes de distribuir.

#ifndef VersaoApp
  #define VersaoApp "0.1.0"
#endif
#define NomeApp "Desinstalador"
#define ExeApp "Desinstalador.exe"

[Setup]
; AppId identifica o programa nas atualizações e na desinstalação: NUNCA mude depois de publicar.
AppId={{A64E5630-CF4A-42CC-9A8D-55DDC9AB3269}
AppName={#NomeApp}
AppVersion={#VersaoApp}
DefaultDirName={autopf}\{#NomeApp}
DefaultGroupName={#NomeApp}
OutputDir=..\artifacts\instalador
OutputBaseFilename=Setup-Desinstalador-{#VersaoApp}
Compression=lzma2
SolidCompression=yes
; Precisa de administrador: instala em Program Files (pasta que usuários comuns NÃO podem alterar,
; requisito de segurança do serviço elevado) e, opcionalmente, registra o serviço.
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
UninstallDisplayIcon={app}\{#ExeApp}
; Fecha o app se estiver aberto durante a atualização.
CloseApplications=yes

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "atalhodesktop"; Description: "Criar um atalho na Área de Trabalho"; GroupDescription: "Atalhos:"; Flags: unchecked
; Desmarcado por padrão: o serviço roda como SYSTEM, então só deve ser instalado por quem quer essa conveniência.
Name: "servico"; Description: "Instalar o serviço elevado (evita um aviso do UAC a cada operação)"; GroupDescription: "Opcional:"; Flags: unchecked

[Files]
; Interface (WinUI 3, autocontida).
Source: "..\artifacts\ui\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Serviço elevado, em subpasta própria (também dentro de Program Files).
Source: "..\artifacts\service\*"; DestDir: "{app}\Servico"; Flags: ignoreversion recursesubdirs createallsubdirs
; Scripts de apoio usados pelo instalador e pelo desinstalador.
Source: "..\scripts\instalar-servico.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion
Source: "..\scripts\remover-servico.ps1"; DestDir: "{app}\scripts"; Flags: ignoreversion

[Icons]
Name: "{group}\{#NomeApp}"; Filename: "{app}\{#ExeApp}"
Name: "{group}\Desinstalar o {#NomeApp}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#NomeApp}"; Filename: "{app}\{#ExeApp}"; Tasks: atalhodesktop

[Run]
; Registra o serviço apontando para o executável JÁ instalado em Program Files.
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\scripts\instalar-servico.ps1"" -Executavel ""{app}\Servico\Desinstalador.Service.exe"""; StatusMsg: "Instalando o serviço elevado..."; Flags: runhidden waituntilterminated; Tasks: servico
Filename: "{app}\{#ExeApp}"; Description: "Abrir o {#NomeApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Remove o serviço ANTES de apagar os arquivos (o serviço mantém o executável em uso).
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\scripts\remover-servico.ps1"""; Flags: runhidden waituntilterminated; RunOnceId: "RemoverServico"

; Os backups (%ProgramData%\Desinstalador\Backups) e os perfis do monitor NÃO são apagados na desinstalação:
; são dados do usuário e o "Desfazer" depende deles.
