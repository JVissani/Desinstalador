<# Remove o serviço elevado do Desinstalador. Execute como ADMINISTRADOR. Os backups em %ProgramData%\Desinstalador\Backups NÃO são apagados. #>
$ErrorActionPreference = 'Stop'
$nome = 'DesinstaladorServico'
if (Get-Service -Name $nome -ErrorAction SilentlyContinue) {
    Stop-Service -Name $nome -Force -ErrorAction SilentlyContinue
    & sc.exe delete $nome | Out-Null
    Write-Host "Serviço '$nome' removido."
} else {
    Write-Host "Serviço '$nome' não está instalado."
}
