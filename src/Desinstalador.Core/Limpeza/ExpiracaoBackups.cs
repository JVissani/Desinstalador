using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Limpeza;

/// <summary>Quando um ponto de restauração pode ser apagado automaticamente.</summary>
/// <param name="IdadeMaxima">Pontos mais antigos que isto são candidatos a expirar.</param>
/// <param name="MinimoManter">
/// Quantidade de pontos MAIS RECENTES que nunca expiram, mesmo velhos. Garante que o usuário sempre
/// tenha ao menos o último "desfazer", por mais tempo que passe sem usar o app.
/// </param>
public sealed record PoliticaExpiracao(TimeSpan IdadeMaxima, int MinimoManter = 3)
{
    /// <summary>Padrão: 90 dias, sempre mantendo os 3 mais recentes.</summary>
    public static PoliticaExpiracao Padrao { get; } = new(TimeSpan.FromDays(90), 3);
}

/// <summary>Resultado de uma limpeza de backups antigos.</summary>
public sealed record ResultadoExpiracao(int Excluidos, IReadOnlyList<string> Falhas)
{
    public bool TeveFalhas => Falhas.Count > 0;
}

/// <summary>Apaga os pontos de restauração que passaram do prazo, respeitando o mínimo a manter.</summary>
public sealed class ExpiracaoBackups
{
    private readonly IServicoBackup _backup;
    private readonly Func<DateTimeOffset> _agora;

    public ExpiracaoBackups(IServicoBackup backup, Func<DateTimeOffset>? agora = null)
    {
        _backup = backup;
        _agora = agora ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Quais pontos expirariam agora (sem apagar nada): serve para a tela mostrar antes de confirmar.</summary>
    public async Task<IReadOnlyList<PontoRestauracao>> ListarExpiradosAsync(PoliticaExpiracao politica, CancellationToken cancelamento = default)
        => Selecionar(await _backup.ListarAsync(cancelamento), politica);

    public async Task<ResultadoExpiracao> ExpirarAsync(PoliticaExpiracao politica, CancellationToken cancelamento = default)
    {
        var excluidos = 0;
        var falhas = new List<string>();

        foreach (var ponto in await ListarExpiradosAsync(politica, cancelamento))
        {
            cancelamento.ThrowIfCancellationRequested();
            try
            {
                await _backup.ExcluirAsync(ponto, cancelamento);
                excluidos++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Um backup que não pôde ser apagado (arquivo em uso, sem permissão) não impede os outros; a falha vai no resultado.
                falhas.Add($"{ponto.Descricao} ({ponto.CriadoEm:yyyy-MM-dd}): {ex.Message}");
            }
        }

        return new ResultadoExpiracao(excluidos, falhas);
    }

    /// <summary>Regra: ignora os N mais recentes; do resto, só os mais velhos que a idade máxima.</summary>
    internal IReadOnlyList<PontoRestauracao> Selecionar(IReadOnlyList<PontoRestauracao> pontos, PoliticaExpiracao politica)
    {
        ArgumentNullException.ThrowIfNull(politica);
        var limite = _agora() - politica.IdadeMaxima;

        return pontos
            .OrderByDescending(p => p.CriadoEm)
            .Skip(Math.Max(0, politica.MinimoManter))
            .Where(p => p.CriadoEm < limite)
            .ToList();
    }
}
