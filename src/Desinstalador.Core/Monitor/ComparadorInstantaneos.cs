namespace Desinstalador.Core.Monitor;

/// <summary>Compara duas fotos do sistema. Função pura: não lê disco nem registro, então é totalmente testável.</summary>
public static class ComparadorInstantaneos
{
    /// <param name="antes">Foto tirada antes de rodar o instalador.</param>
    /// <param name="depois">Foto tirada depois.</param>
    /// <param name="filtro">Descarta ruído do sistema; use <c>new FiltroRuido()</c> para o padrão. Null = sem filtro.</param>
    public static DiferencaInstalacao Comparar(Instantaneo antes, Instantaneo depois, FiltroRuido? filtro = null)
    {
        ArgumentNullException.ThrowIfNull(antes);
        ArgumentNullException.ThrowIfNull(depois);

        var adicionados = new List<EntradaInstantaneo>();
        var alterados = new List<EntradaInstantaneo>();
        var removidos = new List<EntradaInstantaneo>();

        // Passo 1: tudo que está na foto "depois" ou é novo, ou mudou de assinatura.
        foreach (var d in depois.Entradas)
        {
            if (filtro?.EhRuido(d.Caminho) == true)
            {
                continue;
            }

            if (!antes.TentarObter(d.Tipo, d.Caminho, out var a) || a is null)
            {
                adicionados.Add(d);
            }
            else if (!string.Equals(a.Assinatura, d.Assinatura, StringComparison.Ordinal))
            {
                alterados.Add(d);
            }
        }

        // Passo 2: o que existia antes e sumiu.
        foreach (var a in antes.Entradas)
        {
            if (filtro?.EhRuido(a.Caminho) == true)
            {
                continue;
            }

            if (!depois.TentarObter(a.Tipo, a.Caminho, out _))
            {
                removidos.Add(a);
            }
        }

        return new DiferencaInstalacao(
            Ordenar(adicionados), Ordenar(alterados), Ordenar(removidos),
            Incompleta: antes.Truncado || depois.Truncado);
    }

    // Ordem estável (por caminho) deixa o resultado previsível para a tela e para os testes.
    private static IReadOnlyList<EntradaInstantaneo> Ordenar(List<EntradaInstantaneo> lista)
        => lista.OrderBy(e => e.Caminho, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Tipo).ToList();
}
