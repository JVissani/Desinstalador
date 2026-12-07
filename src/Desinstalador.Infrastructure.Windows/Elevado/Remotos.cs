using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Infrastructure.Windows.Elevado;

/// <summary>
/// Backup que roda no serviço elevado. Para o resto do programa é só um <see cref="IServicoBackup"/>:
/// o orquestrador (ServicoLimpezaResiduos) e as telas não sabem se estão falando com o serviço ou com o código local.
/// </summary>
public sealed class ServicoBackupRemoto : IServicoBackup
{
    private readonly ClientePipeElevado _cliente;

    public ServicoBackupRemoto(ClientePipeElevado cliente) => _cliente = cliente;

    public async Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        var r = await _cliente.EnviarAsync(
            new RequisicaoElevada { Operacao = OperacaoElevada.CriarBackup, Descricao = descricao, Itens = itens.ToList() }, cancelamento, progresso);

        // Contrato do IServicoBackup: backup que não ficou completo = exceção (e o orquestrador não remove nada).
        if (!r.Sucesso || r.Ponto is null)
        {
            throw new IOException(r.Erro ?? "O serviço não devolveu o ponto de restauração.");
        }

        return r.Ponto;
    }

    public async Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        var r = await _cliente.EnviarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Restaurar, PontoId = ponto.Id }, cancelamento);
        return r.Sucesso && r.Restauracao is not null
            ? r.Restauracao
            : new ResultadoRestauracao(0, new[] { r.Erro ?? "Resposta inválida do serviço." });
    }

    public async Task ExcluirAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        var r = await _cliente.EnviarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.ExcluirBackup, PontoId = ponto.Id }, cancelamento);
        if (!r.Sucesso)
        {
            throw new IOException(r.Erro ?? "O serviço não conseguiu excluir o ponto de restauração.");
        }
    }

    public async Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default)
    {
        var r = await _cliente.EnviarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Listar }, cancelamento);
        return r.Sucesso ? r.Pontos ?? new List<PontoRestauracao>() : throw new IOException(r.Erro ?? "Falha ao listar backups.");
    }
}

/// <summary>Removedor que roda no serviço elevado.</summary>
public sealed class RemovedorResiduosRemoto : IRemovedorResiduos
{
    private readonly ClientePipeElevado _cliente;
    private readonly IReadOnlySet<TipoResiduo> _suportados;

    /// <param name="suportados">Tipos informados pelo serviço no "ping" inicial (assim <see cref="Suporta"/> responde sem rede).</param>
    public RemovedorResiduosRemoto(ClientePipeElevado cliente, IEnumerable<TipoResiduo> suportados)
    {
        _cliente = cliente;
        _suportados = suportados.ToHashSet();
    }

    public bool Suporta(TipoResiduo tipo) => _suportados.Contains(tipo);

    public async Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        var r = await _cliente.EnviarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Remover, Itens = itens.ToList() }, cancelamento, progresso);

        if (r.Sucesso && r.Remocao is not null)
        {
            return r.Remocao;
        }

        // Falha do pedido inteiro: todos os itens voltam como falha, com o motivo (nada foi confirmado como removido).
        var erro = r.Erro ?? "Resposta inválida do serviço.";
        return new ResultadoRemocao(0, itens.Select(i => new FalhaRemocao(i, erro)).ToList());
    }
}
