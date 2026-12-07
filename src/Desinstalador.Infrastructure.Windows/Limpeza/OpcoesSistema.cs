namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>Onde o Windows guarda serviços e tarefas agendadas (configurável para os testes não tocarem o sistema real).</summary>
public sealed record OpcoesSistema
{
    /// <summary>Chave do registro com uma subchave por serviço/driver.</summary>
    public string ChaveServicos { get; init; } = @"HKLM\SYSTEM\CurrentControlSet\Services";

    /// <summary>
    /// Pasta onde o Agendador de Tarefas guarda o XML de cada tarefa (um arquivo por tarefa, sem extensão).
    /// Usamos esses arquivos como fonte do backup: já estão no formato que o "schtasks /create /xml" aceita de volta.
    /// </summary>
    public string? PastaTarefas { get; init; } = DoSistema();

    /// <summary>Quanto esperar por cada comando do sistema (sc.exe / schtasks.exe).</summary>
    public TimeSpan TempoLimiteComando { get; init; } = TimeSpan.FromSeconds(60);

    private static string? DoSistema()
    {
        var sistema = Environment.GetFolderPath(Environment.SpecialFolder.System);
        return string.IsNullOrWhiteSpace(sistema) ? null : Path.Combine(sistema, "Tasks");
    }
}
