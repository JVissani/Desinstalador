using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Classificacao;

/// <summary>
/// Tudo que o classificador precisa saber além do candidato: o programa alvo e os demais instalados.
/// </summary>
/// <remarks>
/// Os "outros programas" servem para NÃO sugerir remover algo que pertence a um vizinho
/// (ex.: desinstalar "Foo" não deve sugerir apagar a pasta de "Foo Pro").
/// </remarks>
/// <param name="Alvo">Programa que está sendo removido.</param>
/// <param name="OutrosProgramas">Demais programas instalados (pode incluir o próprio alvo; ele é ignorado pelo Id).</param>
public sealed record ContextoClassificacao(ProgramaInstalado Alvo, IReadOnlyCollection<ProgramaInstalado> OutrosProgramas)
{
    public ContextoClassificacao(ProgramaInstalado alvo)
        : this(alvo, Array.Empty<ProgramaInstalado>())
    {
    }
}
