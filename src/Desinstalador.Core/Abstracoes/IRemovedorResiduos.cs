using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Remove os restos escolhidos pelo usuário.</summary>
/// <remarks>
/// CONTRATO DE SEGURANÇA: implementações devem recusar itens com <see cref="ItemResidual.PodeSerRemovido"/>
/// igual a <c>false</c> (nível Protegido), REPETIR a checagem de caminhos protegidos (o item pode ter sido forjado)
/// e registrar, para cada falha, qual item falhou e por quê. Uma falha em um item não interrompe os demais.
/// </remarks>
public interface IRemovedorResiduos
{
    /// <summary>Se este removedor sabe remover o tipo de item. Tipos não suportados nunca devem ser enviados ao backup.</summary>
    bool Suporta(TipoResiduo tipo);

    Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null);
}
