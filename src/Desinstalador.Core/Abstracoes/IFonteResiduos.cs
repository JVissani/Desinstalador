using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;

namespace Desinstalador.Core.Abstracoes;

/// <summary>
/// Uma "fonte" de candidatos a resto: pastas, registro, serviços, tarefas, atalhos...
/// O <see cref="IVarredorResiduos"/> é a soma de várias fontes.
/// </summary>
/// <remarks>
/// Por que dividir em fontes: cada uma tem um jeito próprio de ler o sistema e pode falhar sozinha
/// (ex.: sem permissão em C:\Windows\System32\Tasks) sem derrubar as outras. Também facilita testar cada uma isolada.
/// CONTRATO: somente leitura — uma fonte NUNCA altera o sistema.
/// </remarks>
public interface IFonteResiduos
{
    /// <summary>Nome legível da fonte, usado em logs ("Pastas", "Registro"...).</summary>
    string Nome { get; }

    /// <summary>Percorre o sistema de forma preguiçosa (lazy) e devolve candidatos conforme os encontra.</summary>
    IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento);
}
