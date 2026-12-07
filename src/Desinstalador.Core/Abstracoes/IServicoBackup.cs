using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Cria e restaura pontos de restauração ANTES de remover restos — torna a limpeza reversível.</summary>
public interface IServicoBackup
{
    /// <summary>
    /// Salva uma cópia de tudo que será removido. Se não for possível salvar TUDO, lança exceção:
    /// quem remove não pode prosseguir sem um backup completo.
    /// </summary>
    Task<PontoRestauracao> CriarAsync(
        string descricao,
        IReadOnlyCollection<ItemResidual> itens,
        CancellationToken cancelamento = default,
        IProgress<ProgressoItem>? progresso = null);

    /// <summary>Devolve ao sistema o que foi salvo no ponto de restauração.</summary>
    Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default);

    /// <summary>Lista os pontos de restauração existentes, do mais recente ao mais antigo (alimenta a tela "Desfazer").</summary>
    Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default);
}
