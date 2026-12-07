<#
.SYNOPSIS
  Instala (ou atualiza) o serviço elevado do Desinstalador. Execute em um PowerShell COMO ADMINISTRADOR.

.DESCRIPTION
  O serviço roda como SYSTEM e executa backup/restauração/remoção a pedido da interface (usuário comum).
  Este script faz o único aviso de UAC necessário: depois dele, a interface não pede mais administrador a cada operação.

  Segurança:
   - Só os usuários listados em -UsuarioSid (padrão: quem está rodando o script), administradores elevados e o SYSTEM
     conseguem falar com o serviço (a lista é gravada no appsettings.json ao lado do executável).
   - Instale o serviço numa pasta que usuários comuns NÃO possam alterar (ex.: C:\Program Files\Desinstalador).
     Se um usuário comum puder trocar o .exe, ele passa a executar código como SYSTEM.

.PARAMETER Executavel
  Caminho completo do Desinstalador.Service.exe (publicado com "dotnet publish -c Release -r win-x64 --self-contained").

.PARAMETER UsuarioSid
  SIDs autorizados. Padrão: o usuário atual.

.NOTES
  Este script ainda NÃO foi executado em um Windows real. Teste primeiro em uma máquina virtual.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string] $Executavel,
    [string[]] $UsuarioSid = @([System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value)
)

$ErrorActionPreference = 'Stop'
$nome = 'DesinstaladorServico'

$ehAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $ehAdmin) { throw 'Execute este script como Administrador.' }
if (-not (Test-Path -LiteralPath $Executavel)) { throw "Executável não encontrado: $Executavel" }

$Executavel = (Resolve-Path -LiteralPath $Executavel).Path
$pasta = Split-Path -Parent $Executavel

# Grava quem pode usar o serviço (seção Elevado:UsuariosPermitidos do appsettings.json).
$arquivoConfig = Join-Path $pasta 'appsettings.json'
$config = if (Test-Path -LiteralPath $arquivoConfig) { Get-Content -LiteralPath $arquivoConfig -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
$config | Add-Member -NotePropertyName Elevado -NotePropertyValue ([pscustomobject]@{ UsuariosPermitidos = $UsuarioSid }) -Force
$config | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $arquivoConfig -Encoding UTF8

# Recria o serviço (atualização = para, apaga e cria de novo).
if (Get-Service -Name $nome -ErrorAction SilentlyContinue) {
    Stop-Service -Name $nome -Force -ErrorAction SilentlyContinue
    & sc.exe delete $nome | Out-Null
    Start-Sleep -Seconds 2
}

& sc.exe create $nome binPath= "`"$Executavel`"" start= auto obj= LocalSystem DisplayName= 'Desinstalador (serviço elevado)' | Out-Null
& sc.exe description $nome 'Executa backup, restauração e remoção de restos de programas a pedido do Desinstalador.' | Out-Null
& sc.exe failure $nome reset= 86400 actions= restart/5000/restart/5000/none/0 | Out-Null
Start-Service -Name $nome

Write-Host "Serviço '$nome' instalado e iniciado. Usuários autorizados: $($UsuarioSid -join ', ')"
