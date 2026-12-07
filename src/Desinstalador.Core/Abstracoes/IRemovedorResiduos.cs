using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Remove os restos escolhidos pelo usuário.</summary>
/// <remarks>
/// CONTRATO DE SEGURANÇA: implementações devem recusar itens com <see cref="ItemResidual.PodeSerRemovido"/>
/// igual a <c>false</c> (nível Protegido) e registrar, para cada falha, qual item falhou e por quê.
/// Uma falha em um item não deve interromper a remoção dos demais.
/// </remarks>
public interface IRemovedorResiduos
{
    Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default);
}
