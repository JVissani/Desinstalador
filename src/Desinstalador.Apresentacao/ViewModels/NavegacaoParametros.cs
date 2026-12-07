using Desinstalador.Core.Modelos;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>O que a tela de lista entrega à tela do assistente ao navegar.</summary>
public sealed record ParametroFluxo(ProgramaInstalado Programa, IReadOnlyCollection<ProgramaInstalado> Outros);
