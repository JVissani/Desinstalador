namespace Desinstalador.Core.Modelos;

/// <summary>Resto de programa já avaliado pelo classificador, pronto para ser mostrado ao usuário.</summary>
/// <param name="Tipo">Categoria do item.</param>
/// <param name="Caminho">Caminho do item.</param>
/// <param name="Nivel">Nível de segurança calculado.</param>
/// <param name="Pontuacao">Pontuação de 0 a 100 que originou o nível (útil para depurar e para ordenar).</param>
/// <param name="Motivos">Explicações em português, mostradas ao usuário ("por que sugerimos remover isto?").</param>
/// <param name="SelecionadoPorPadrao">Se a caixa de seleção já vem marcada na interface.</param>
public sealed record ItemResidual(
    TipoResiduo Tipo,
    string Caminho,
    NivelSeguranca Nivel,
    int Pontuacao,
    IReadOnlyList<string> Motivos,
    bool SelecionadoPorPadrao)
{
    /// <summary>Itens protegidos nunca podem ser removidos; o removedor deve recusá-los.</summary>
    public bool PodeSerRemovido => Nivel != NivelSeguranca.Protegido;
}
