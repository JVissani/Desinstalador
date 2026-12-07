namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>
/// Ações sobre o Gerenciador de Serviços e o Agendador de Tarefas. É uma interface para que a lógica de backup/remoção
/// seja testada sem executar nada no Windows de verdade.
/// </summary>
public interface IGerenciadorSistema
{
    /// <summary>Para o serviço (se estiver rodando) e o exclui. Idempotente: serviço inexistente não é erro.</summary>
    Task ExcluirServicoAsync(string nome, CancellationToken cancelamento = default);

    /// <summary>Exclui uma tarefa pelo caminho ("\Pasta\Tarefa").</summary>
    Task ExcluirTarefaAsync(string caminho, CancellationToken cancelamento = default);

    /// <summary>Recria uma tarefa a partir do XML guardado no backup.</summary>
    Task CriarTarefaDeXmlAsync(string caminho, string arquivoXml, CancellationToken cancelamento = default);
}
