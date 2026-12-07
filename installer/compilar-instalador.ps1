<#
.SYNOPSIS
  Publica a interface e o serviço e gera o Setup.exe com o Inno Setup. Execute no Windows.

.DESCRIPTION
  1) dotnet publish da interface (WinUI 3, autocontida) em artifacts\ui
  2) dotnet publish do serviço (autocontido) em artifacts\service
  3) ISCC.exe installer\Desinstalador.iss  ->  artifacts\instalador\Setup-Desinstalador-<versao>.exe

  Pré-requisitos: SDK do .NET 8, Visual Studio 2022 com a carga "Desenvolvimento para desktop com .NET" e o
  Inno Setup 6 (https://jrsoftware.org/isdl.php). Se o ISCC.exe não estiver no PATH, informe -CaminhoISCC.

.PARAMETER Versao
  Versão gravada no instalador. Padrão: 0.1.0.

.PARAMETER Runtime
  win-x64 (padrão) ou win-arm64.

.NOTES
  Este script AINDA NÃO foi executado em um Windows real.
#>
[CmdletBinding()]
param(
    [string] $Versao = '0.1.0',
    [ValidateSet('win-x64', 'win-arm64')] [string] $Runtime = 'win-x64',
    [string] $CaminhoISCC
)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$artefatos = Join-Path $raiz 'artifacts'

# Localiza o compilador do Inno Setup (PATH, depois as pastas padrão de instalação).
if (-not $CaminhoISCC) {
    $candidatos = @(
        (Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue | ForEach-Object Source),
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
    $CaminhoISCC = $candidatos | Select-Object -First 1
}
if (-not $CaminhoISCC) { throw 'Inno Setup não encontrado. Instale o Inno Setup 6 ou informe -CaminhoISCC.' }

# Começa de uma pasta limpa para não empacotar sobras de uma publicação anterior.
foreach ($pasta in 'ui', 'service') {
    $destino = Join-Path $artefatos $pasta
    if (Test-Path -LiteralPath $destino) { Remove-Item -LiteralPath $destino -Recurse -Force }
}

Write-Host '==> Publicando a interface...'
dotnet publish (Join-Path $raiz 'src\Desinstalador.UI\Desinstalador.UI.csproj') -c Release -r $Runtime --self-contained true -o (Join-Path $artefatos 'ui')
if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar a interface.' }

Write-Host '==> Publicando o serviço...'
dotnet publish (Join-Path $raiz 'src\Desinstalador.Service\Desinstalador.Service.csproj') -c Release -r $Runtime --self-contained true -o (Join-Path $artefatos 'service')
if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar o serviço.' }

Write-Host '==> Gerando o Setup.exe...'
& $CaminhoISCC "/DVersaoApp=$Versao" (Join-Path $PSScriptRoot 'Desinstalador.iss')
if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar o instalador.' }

Write-Host "Pronto: $(Join-Path $artefatos "instalador\Setup-Desinstalador-$Versao.exe")"
