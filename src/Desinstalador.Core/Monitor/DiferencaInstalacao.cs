namespace Desinstalador.Core.Monitor;

/// <summary>O que mudou entre duas fotos do sistema.</summary>
/// <param name="Adicionados">Existem só na foto "depois": o que o instalador criou. É o que interessa para desinstalar.</param>
/// <param name="Alterados">Existem nas duas, com assinatura diferente (arquivo/valor modificado).</param>
/// <param name="Removidos">Existiam só na foto "antes" (o instalador apagou ou substituiu).</param>
/// <param name="Incompleta">Alguma das fotos foi truncada pelo limite de itens.</param>
public sealed record DiferencaInstalacao(
    IReadOnlyList<EntradaInstantaneo> Adicionados,
    IReadOnlyList<EntradaInstantaneo> Alterados,
    IReadOnlyList<EntradaInstantaneo> Removidos,
    bool Incompleta = false)
{
    public bool Vazia => Adicionados.Count == 0 && Alterados.Count == 0 && Removidos.Count == 0;
}
