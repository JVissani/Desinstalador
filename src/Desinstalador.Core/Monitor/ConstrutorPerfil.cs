using System.Text.RegularExpressions;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Monitor;

/// <summary>Transforma a diferença antes/depois em um <see cref="PerfilInstalacao"/> enxuto e seguro.</summary>
public static class ConstrutorPerfil
{
    // Captura o nome da chave logo abaixo de "Uninstall" (a chave que o instalador cria para aparecer em "Aplicativos").
    private static readonly Regex ChaveUninstall = new(@"\\Uninstall\\([^\\]+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static PerfilInstalacao Construir(string nome, DiferencaInstalacao diferenca, Func<DateTimeOffset>? agora = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(nome);
        ArgumentNullException.ThrowIfNull(diferenca);

        // SÓ os adicionados entram. Os "alterados" já existiam antes do programa (podem ser do Windows ou de outro
        // programa) e apagá-los na desinstalação quebraria o sistema; o desfazer deles é um problema diferente.
        var itens = Compactar(diferenca.Adicionados);

        return new PerfilInstalacao
        {
            Nome = nome.Trim(),
            ProgramaId = DetectarProgramaId(diferenca.Adicionados),
            CriadoEm = (agora ?? (() => DateTimeOffset.UtcNow))(),
            Incompleto = diferenca.Incompleta,
            Itens = itens,
        };
    }

    /// <summary>
    /// Remove o que já está coberto por um item "pai": se a pasta C:\Acme foi criada, listar C:\Acme\a.dll também seria
    /// redundante (e o backup/remoção faria o trabalho duas vezes). Vale igual para chaves de registro e seus valores.
    /// </summary>
    internal static List<ItemPerfil> Compactar(IReadOnlyList<EntradaInstantaneo> adicionados)
    {
        var pastas = adicionados.Where(e => e.Tipo == TipoResiduo.Pasta).Select(e => e.Caminho).ToList();
        var chaves = adicionados.Where(e => e.Tipo == TipoResiduo.ChaveRegistro).Select(e => e.Caminho).ToList();

        var resultado = new List<ItemPerfil>();
        foreach (var e in adicionados)
        {
            var cobertoPorPasta = e.Tipo is TipoResiduo.Arquivo or TipoResiduo.Pasta
                && pastas.Any(p => EstaDentro(e.Caminho, p));
            var cobertoPorChave = e.Tipo is TipoResiduo.ChaveRegistro or TipoResiduo.ValorRegistro
                && chaves.Any(c => EstaDentro(e.Caminho, c));

            if (!cobertoPorPasta && !cobertoPorChave)
            {
                resultado.Add(new ItemPerfil(e.Tipo, e.Caminho));
            }
        }

        return resultado;
    }

    /// <summary>true se <paramref name="caminho"/> está estritamente dentro de <paramref name="pai"/> (não é o próprio pai nem uma pasta irmã de nome parecido).</summary>
    private static bool EstaDentro(string caminho, string pai)
        => caminho.Length > pai.Length
           && caminho.StartsWith(pai, StringComparison.OrdinalIgnoreCase)
           && (caminho[pai.Length] is '\\' or '/');

    private static string? DetectarProgramaId(IReadOnlyList<EntradaInstantaneo> adicionados)
    {
        foreach (var e in adicionados.Where(e => e.Tipo == TipoResiduo.ChaveRegistro))
        {
            var m = ChaveUninstall.Match(e.Caminho);
            if (m.Success)
            {
                return m.Groups[1].Value;
            }
        }

        return null;
    }
}
