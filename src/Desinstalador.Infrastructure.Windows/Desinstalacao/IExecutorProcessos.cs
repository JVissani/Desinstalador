namespace Desinstalador.Infrastructure.Windows.Desinstalacao;

/// <summary>Pedido para executar um programa externo.</summary>
/// <param name="Executavel">Caminho do executável.</param>
/// <param name="Argumentos">Argumentos, já no formato final.</param>
/// <param name="ComoAdministrador">Se deve pedir elevação (UAC) quando o processo atual não for administrador.</param>
public sealed record SolicitacaoProcesso(string Executavel, string Argumentos, bool ComoAdministrador);

/// <summary>
/// Executa um processo e espera terminar. Existe como interface para o executor de desinstalação poder ser testado
/// sem rodar programas de verdade.
/// </summary>
public interface IExecutorProcessos
{
    /// <returns>O código de saída do processo.</returns>
    /// <exception cref="TimeoutException">O processo não terminou dentro do limite.</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">O Windows não conseguiu iniciar o processo (ex.: UAC negado = código 1223).</exception>
    Task<int> ExecutarAsync(SolicitacaoProcesso solicitacao, TimeSpan limite, CancellationToken cancelamento = default);
}
