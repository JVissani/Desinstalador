using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Elevado;

/// <summary>
/// O "cérebro" do serviço: recebe um pedido já autorizado e o executa com as implementações LOCAIS (que rodam elevadas).
/// Não conhece pipe nenhum, por isso é testável em qualquer sistema.
/// </summary>
/// <remarks>
/// Princípio: o cliente NÃO é confiável. O serviço não aceita caminhos de backup do cliente, limita tamanhos e
/// repete as proteções de caminho — o que vem do cliente (inclusive o "nível de segurança" de cada item) é só um pedido.
/// </remarks>
public sealed class ProcessadorElevado
{
    private readonly IServicoBackup _backup;
    private readonly IRemovedorResiduos _removedor;
    private readonly ProtecaoCaminhos _protecao;
    private readonly OpcoesElevado _opcoes;
    private readonly ILogger<ProcessadorElevado> _log;

    public ProcessadorElevado(
        IServicoBackup backup,
        IRemovedorResiduos removedor,
        ProtecaoCaminhos protecao,
        OpcoesElevado opcoes,
        ILogger<ProcessadorElevado> log)
    {
        _backup = backup;
        _removedor = removedor;
        _protecao = protecao;
        _opcoes = opcoes;
        _log = log;
    }

    public async Task<RespostaElevada> ProcessarAsync(RequisicaoElevada pedido, CancellationToken cancelamento, IProgress<ProgressoItem>? progresso = null)
    {
        if (pedido.Versao != Protocolo.VersaoAtual)
        {
            return RespostaElevada.Falha($"Versão de protocolo não suportada ({pedido.Versao}); esperado {Protocolo.VersaoAtual}.");
        }

        try
        {
            return pedido.Operacao switch
            {
                OperacaoElevada.Ping => Ping(),
                OperacaoElevada.CriarBackup => await CriarBackupAsync(pedido, cancelamento, progresso),
                OperacaoElevada.Restaurar => await RestaurarAsync(pedido, cancelamento),
                OperacaoElevada.Listar => new RespostaElevada { Sucesso = true, Pontos = (await _backup.ListarAsync(cancelamento)).ToList() },
                OperacaoElevada.Remover => await RemoverAsync(pedido, cancelamento, progresso),
                OperacaoElevada.ExcluirBackup => await ExcluirBackupAsync(pedido, cancelamento),
                _ => RespostaElevada.Falha("Operação desconhecida."),
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Nada de exceção escapando para o transporte: o cliente recebe o motivo, o serviço continua vivo.
            _log.LogError(ex, "Falha ao processar a operação {Operacao}.", pedido.Operacao);
            return RespostaElevada.Falha(ex.Message);
        }
    }

    private RespostaElevada Ping()
        => new()
        {
            Sucesso = true,
            TiposSuportados = Enum.GetValues<TipoResiduo>().Where(_removedor.Suporta).ToList(),
        };

    private async Task<RespostaElevada> CriarBackupAsync(RequisicaoElevada pedido, CancellationToken cancelamento, IProgress<ProgressoItem>? progresso)
    {
        var itens = ValidarItens(pedido, out var erro);
        if (itens is null)
        {
            return RespostaElevada.Falha(erro!);
        }

        // Caminhos de arquivo/registro protegidos nunca serão removidos (o removedor recusa), então também não
        // são copiados: impede usar o backup elevado como "leitor" de áreas do sistema.
        var aceitos = itens.Where(i => !ExigeCaminhoPermitido(i) || !_protecao.EhProtegido(i.Caminho)).ToList();
        if (aceitos.Count != itens.Count)
        {
            _log.LogWarning("{Qtd} item(ns) em área protegida foram ignorados no backup.", itens.Count - aceitos.Count);
        }

        var descricao = pedido.Descricao is { Length: > 200 } d ? d[..200] : pedido.Descricao ?? string.Empty;
        var ponto = await _backup.CriarAsync(descricao, aceitos, cancelamento, progresso);
        return new RespostaElevada { Sucesso = true, Ponto = ponto };
    }

    private async Task<RespostaElevada> RestaurarAsync(RequisicaoElevada pedido, CancellationToken cancelamento)
    {
        if (pedido.PontoId is null)
        {
            return RespostaElevada.Falha("Informe o Id do ponto de restauração.");
        }

        // O caminho vem do NOSSO cadastro de backups, nunca do cliente: um cliente não pode apontar uma pasta
        // com um manifesto forjado para fazer o serviço escrever onde quiser.
        var ponto = (await _backup.ListarAsync(cancelamento)).FirstOrDefault(p => p.Id == pedido.PontoId);
        if (ponto is null)
        {
            return RespostaElevada.Falha("Ponto de restauração não encontrado.");
        }

        return new RespostaElevada { Sucesso = true, Restauracao = await _backup.RestaurarAsync(ponto, cancelamento) };
    }

    private async Task<RespostaElevada> ExcluirBackupAsync(RequisicaoElevada pedido, CancellationToken cancelamento)
    {
        if (pedido.PontoId is null)
        {
            return RespostaElevada.Falha("Informe o Id do ponto de restauração.");
        }

        // Mesma regra da restauração: o ponto vem do NOSSO cadastro; um Id que não existe é recusado.
        var ponto = (await _backup.ListarAsync(cancelamento)).FirstOrDefault(p => p.Id == pedido.PontoId);
        if (ponto is null)
        {
            return RespostaElevada.Falha("Ponto de restauração não encontrado.");
        }

        await _backup.ExcluirAsync(ponto, cancelamento);
        return new RespostaElevada { Sucesso = true };
    }

    private async Task<RespostaElevada> RemoverAsync(RequisicaoElevada pedido, CancellationToken cancelamento, IProgress<ProgressoItem>? progresso)
    {
        var itens = ValidarItens(pedido, out var erro);
        if (itens is null)
        {
            return RespostaElevada.Falha(erro!);
        }

        // As validações de nível, caminho protegido, driver, svchost etc. acontecem DENTRO do removedor.
        return new RespostaElevada { Sucesso = true, Remocao = await _removedor.RemoverAsync(itens, cancelamento, progresso) };
    }

    private List<ItemResidual>? ValidarItens(RequisicaoElevada pedido, out string? erro)
    {
        erro = null;

        if (pedido.Itens is null || pedido.Itens.Count == 0)
        {
            erro = "Nenhum item informado.";
            return null;
        }

        if (pedido.Itens.Count > _opcoes.MaximoItensPorPedido)
        {
            erro = $"Itens demais no pedido (máximo {_opcoes.MaximoItensPorPedido}).";
            return null;
        }

        if (pedido.Itens.Any(i => i is null || string.IsNullOrWhiteSpace(i.Caminho) || i.Motivos is null))
        {
            erro = "Pedido com item inválido.";
            return null;
        }

        return pedido.Itens;
    }

    /// <summary>Tipos cujo "Caminho" é um caminho de arquivo/registro (e não um nome de serviço ou tarefa).</summary>
    private static bool ExigeCaminhoPermitido(ItemResidual item)
        => item.Tipo is TipoResiduo.Arquivo or TipoResiduo.Pasta or TipoResiduo.Atalho or TipoResiduo.ChaveRegistro or TipoResiduo.ValorRegistro;
}
