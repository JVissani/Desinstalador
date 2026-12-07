using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Cria e restaura pontos de restauração ANTES de remover restos — torna a limpeza reversível.</summary>
public interface IServicoBackup
{
    Task<PontoRestauracao> CriarAsync(
        string descricao,
        IReadOnlyCollection<ItemResidual> itens,
        CancellationToken cancelamento = default);

    Task RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default);
}
