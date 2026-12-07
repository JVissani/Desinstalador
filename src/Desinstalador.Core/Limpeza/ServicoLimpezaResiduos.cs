using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Limpeza;

/// <summary>Resultado de uma limpeza completa (backup + remoção).</summary>
/// <param name="PontoRestauracao">Backup criado antes de remover; <c>null</c> se nada foi removido.</param>
/// <param name="Remocao">O que foi removido e o que falhou (inclui itens recusados, com o motivo).</param>
/// <param name="ErroBackup">Se preenchido, o backup falhou e NADA foi removido.</param>
/// <param name="MotivoBloqueio">Se preenchido, a limpeza foi RECUSADA antes de tudo (ex.: o programa ainda está instalado);
/// nem backup nem remoção aconteceram.</param>
public sealed record ResultadoLimpeza(PontoRestauracao? PontoRestauracao, ResultadoRemocao Remocao, string? ErroBackup = null, string? MotivoBloqueio = null)
{
    public bool BackupFalhou => ErroBackup is not null;

    public bool Bloqueada => MotivoBloqueio is not null;
}

/// <summary>
/// Orquestra a limpeza: backup COMPLETO primeiro, remoção depois. Sem backup, não há remoção.
/// </summary>
/// <remarks>
/// Por que isto fica separado do removedor: a regra "nunca apagar sem ter como desfazer" é de negócio e precisa valer
/// independentemente de como cada tipo de item é apagado. Aqui ela está em um único lugar, testada.
/// </remarks>
public sealed class ServicoLimpezaResiduos
{
    /// <summary>Mensagem padrão quando a limpeza de restos é recusada porque o programa ainda está instalado.</summary>
    public const string MensagemAindaInstalado =
        "O programa ainda está instalado. Rode a desinstalação oficial antes de limpar os restos.";

    private readonly IServicoBackup _backup;
    private readonly IRemovedorResiduos _removedor;
    private readonly IVerificadorInstalacao? _verificador;

    public ServicoLimpezaResiduos(IServicoBackup backup, IRemovedorResiduos removedor, IVerificadorInstalacao? verificador = null)
    {
        _backup = backup;
        _removedor = removedor;
        _verificador = verificador;
    }

    /// <summary>
    /// Limpa os restos de um PROGRAMA, com a trava "só depois da desinstalação oficial": relê o registro e recusa
    /// (sem backup e sem remover nada) se a chave de desinstalação ainda existir.
    /// </summary>
    /// <param name="permitirEntradaOrfa">
    /// Exceção consciente: programa sem desinstalador oficial utilizável (comando vazio ou arquivo ausente). Só deve ser
    /// <c>true</c> depois de a tela ter avisado o usuário explicitamente.
    /// </param>
    /// <exception cref="InvalidOperationException">Sem verificador configurado: a trava não pode ser garantida.</exception>
    public async Task<ResultadoLimpeza> LimparRestosDoProgramaAsync(
        ProgramaInstalado programa,
        string descricao,
        IReadOnlyCollection<ItemResidual> itens,
        bool permitirEntradaOrfa,
        CancellationToken cancelamento = default,
        IProgress<ProgressoItem>? progresso = null)
    {
        ArgumentNullException.ThrowIfNull(programa);
        ArgumentNullException.ThrowIfNull(itens);

        if (_verificador is null)
        {
            throw new InvalidOperationException("Limpeza de restos de programa sem verificador de instalação configurado.");
        }

        var situacao = await _verificador.VerificarAsync(programa, cancelamento);
        var liberada = situacao == SituacaoInstalacao.NaoInstalado
                       || (situacao == SituacaoInstalacao.InstaladoSemDesinstalador && permitirEntradaOrfa);

        if (!liberada)
        {
            return new ResultadoLimpeza(null, new ResultadoRemocao(0, Array.Empty<FalhaRemocao>()), MotivoBloqueio: MensagemAindaInstalado);
        }

        return await LimparAsync(descricao, itens, cancelamento, progresso);
    }

    public async Task<ResultadoLimpeza> LimparAsync(
        string descricao,
        IReadOnlyCollection<ItemResidual> itens,
        CancellationToken cancelamento = default,
        IProgress<ProgressoItem>? progresso = null)
    {
        ArgumentNullException.ThrowIfNull(itens);

        var recusados = new List<FalhaRemocao>();
        var aceitos = new List<ItemResidual>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in itens)
        {
            if (!item.PodeSerRemovido)
            {
                recusados.Add(new FalhaRemocao(item, "Item protegido do sistema: não pode ser removido."));
                Recusar(progresso, item, recusados[^1].Erro);
            }
            else if (!_removedor.Suporta(item.Tipo))
            {
                // Filtrado ANTES do backup: um tipo sem suporte não pode bloquear a limpeza dos demais itens.
                recusados.Add(new FalhaRemocao(item, $"Remoção de '{item.Tipo}' ainda não é suportada."));
                Recusar(progresso, item, recusados[^1].Erro);
            }
            else if (vistos.Add($"{item.Tipo}|{item.Caminho}"))
            {
                aceitos.Add(item);
            }
        }

        if (aceitos.Count == 0)
        {
            return new ResultadoLimpeza(null, new ResultadoRemocao(0, recusados));
        }

        PontoRestauracao ponto;
        try
        {
            ponto = await _backup.CriarAsync(descricao, aceitos, cancelamento, progresso);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Sem backup completo NADA é removido. Devolvemos o motivo para a interface explicar ao usuário.
            return new ResultadoLimpeza(null, new ResultadoRemocao(0, recusados), $"Não foi possível criar o backup; nada foi removido. {ex.Message}");
        }

        var remocao = await _removedor.RemoverAsync(aceitos, cancelamento, progresso);

        return new ResultadoLimpeza(
            ponto,
            new ResultadoRemocao(remocao.Removidos, remocao.Falhas.Concat(recusados).ToList(), remocao.AgendadosNoReinicio));
    }

    /// <summary>Item recusado antes de tudo: a tela precisa saber (senão ele ficaria "pendente" para sempre).</summary>
    private static void Recusar(IProgress<ProgressoItem>? progresso, ItemResidual item, string erro)
        => progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, 0, 0, item.Tipo, item.Caminho, EstadoItem.Falhou, erro));
}
