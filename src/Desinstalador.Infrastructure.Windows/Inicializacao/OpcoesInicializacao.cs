namespace Desinstalador.Infrastructure.Windows.Inicializacao;

/// <summary>Onde ficam as entradas de inicialização. Parametrizado para testar sem tocar o Windows de verdade.</summary>
public sealed record OpcoesInicializacao
{
    private const string Base = @"SOFTWARE\Microsoft\Windows\CurrentVersion";

    public string ChaveRunUsuario { get; init; } = $@"HKCU\{Base}\Run";

    public string ChaveRunMaquina { get; init; } = $@"HKLM\{Base}\Run";

    public string ChaveRunMaquina32 { get; init; } = $@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>O Gerenciador de Tarefas guarda "ativado/desativado" aqui, em subchaves Run, Run32 e StartupFolder.</summary>
    public string AprovadoUsuario { get; init; } = $@"HKCU\{Base}\Explorer\StartupApproved";

    public string AprovadoMaquina { get; init; } = $@"HKLM\{Base}\Explorer\StartupApproved";

    public string? PastaUsuario { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.Startup);

    public string? PastaComum { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
}
