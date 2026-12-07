using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Desinstalador.Core.Classificacao;

/// <summary>
/// Reduz nomes a uma forma comparável. "7-Zip 23.01 (x64)" e "7zip" viram o mesmo texto: "7zip".
/// </summary>
/// <remarks>
/// Por que normalizar: a comparação entre o nome do programa e as pastas que ele deixa no disco
/// falha com diferenças irrelevantes — acentos, maiúsculas, hífens, versão, "(x64)", "Inc." etc.
/// </remarks>
public static class NormalizadorTexto
{
    // Remove conteúdo entre parênteses/colchetes: "(x64)", "[Beta]".
    private static readonly Regex Delimitados = new(@"\([^)]*\)|\[[^\]]*\]", RegexOptions.Compiled);

    // Token que parece versão: "23.01", "v2.1.3", "10.0.19041".
    private static readonly Regex PareceVersao = new(@"^v?\d+(\.\d+)+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Retorna o texto normalizado (minúsculo, sem acentos/símbolos/versão/palavras ignoradas), colado, sem espaços.</summary>
    public static string Normalizar(string? texto, IReadOnlySet<string> palavrasIgnoradas)
    {
        ArgumentNullException.ThrowIfNull(palavrasIgnoradas);

        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var semDelimitados = Delimitados.Replace(RemoverAcentos(texto), " ");

        var construtor = new StringBuilder(semDelimitados.Length);
        foreach (var token in Tokenizar(semDelimitados))
        {
            if (PareceVersao.IsMatch(token) || palavrasIgnoradas.Contains(token))
            {
                continue;
            }

            foreach (var caractere in token)
            {
                if (char.IsLetterOrDigit(caractere))
                {
                    construtor.Append(char.ToLowerInvariant(caractere));
                }
            }
        }

        return construtor.ToString();
    }

    private static IEnumerable<string> Tokenizar(string texto)
    {
        // Mantemos o ponto dentro do token só para conseguir reconhecer "23.01" como versão;
        // pontos nas bordas ("Inc.") são aparados.
        var atual = new StringBuilder();
        foreach (var caractere in texto)
        {
            if (char.IsLetterOrDigit(caractere) || caractere == '.')
            {
                atual.Append(caractere);
                continue;
            }

            if (atual.Length > 0)
            {
                yield return atual.ToString().Trim('.');
                atual.Clear();
            }
        }

        if (atual.Length > 0)
        {
            yield return atual.ToString().Trim('.');
        }
    }

    private static string RemoverAcentos(string texto)
    {
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var construtor = new StringBuilder(decomposto.Length);
        foreach (var caractere in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(caractere) != UnicodeCategory.NonSpacingMark)
            {
                construtor.Append(caractere);
            }
        }

        return construtor.ToString().Normalize(NormalizationForm.FormC);
    }
}
