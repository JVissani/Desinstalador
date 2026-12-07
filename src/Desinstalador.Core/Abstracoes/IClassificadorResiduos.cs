using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Decide se um candidato é mesmo resto do programa e o quão seguro é removê-lo.</summary>
public interface IClassificadorResiduos
{
    /// <summary>Avalia um candidato. Retorna <c>null</c> quando NÃO é considerado resto do programa.</summary>
    ItemResidual? Classificar(ContextoClassificacao contexto, CandidatoResiduo candidato);

    /// <summary>Avalia vários candidatos, descartando irrelevantes e duplicados, já ordenados para exibição.</summary>
    IReadOnlyList<ItemResidual> ClassificarLote(ContextoClassificacao contexto, IEnumerable<CandidatoResiduo> candidatos);
}
