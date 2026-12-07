using Desinstalador.Core.Inicializacao;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Lista e controla os programas que abrem junto com o Windows.</summary>
public interface IGerenciadorInicializacao
{
    IReadOnlyList<EntradaInicializacao> Listar();

    /// <summary>
    /// Ativa ou desativa a entrada SEM apagar nada (reversível a qualquer momento).
    /// Lança <see cref="InvalidOperationException"/> se a entrada não existe mais ou é protegida.
    /// </summary>
    void DefinirHabilitada(EntradaInicializacao entrada, bool habilitada);

    /// <summary>
    /// Converte a entrada em item de limpeza para remoção DEFINITIVA, que passa pelo backup antes de apagar.
    /// Entradas protegidas viram itens de nível Protegido (a remoção as recusa).
    /// </summary>
    ItemResidual ParaItemResidual(EntradaInicializacao entrada);
}
