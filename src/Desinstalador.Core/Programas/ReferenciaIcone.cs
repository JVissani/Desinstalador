using System.Globalization;

namespace Desinstalador.Core.Programas;

/// <summary>Onde está o ícone de um programa: arquivo (.exe, .dll, .ico) e qual ícone dentro dele.</summary>
/// <param name="Caminho">Caminho completo já sem aspas e com as variáveis de ambiente expandidas.</param>
/// <param name="Indice">Posição do ícone no arquivo (0 = primeiro). Negativo = identificador do recurso (ex.: -101).</param>
public sealed record ReferenciaIcone(string Caminho, int Indice)
{
    /// <summary>
    /// Interpreta o valor <c>DisplayIcon</c> da chave Uninstall. Formatos aceitos:
    /// <c>"C:\x\app.exe",0</c> · <c>C:\x\app.exe,-101</c> · <c>C:\x\app.ico</c> · <c>%SystemRoot%\...\app.exe</c>.
    /// </summary>
    /// <param name="valor">Texto bruto do registro.</param>
    /// <param name="expandirVariaveis">
    /// Expande <c>%VARIAVEL%</c>. Padrão: <see cref="Environment.ExpandEnvironmentVariables(string)"/>.
    /// Os testes passam uma função própria para não depender da máquina.
    /// </param>
    /// <returns>
    /// A referência, ou <c>null</c> quando não dá para usar com segurança: vazio, caminho relativo,
    /// variável que não expandiu ou caminho de rede (abrir um ícone na rede poderia travar a lista).
    /// </returns>
    public static ReferenciaIcone? Interpretar(string? valor, Func<string, string>? expandirVariaveis = null)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var texto = valor.Trim();
        var indice = 0;
        string caminho;

        if (texto.StartsWith('"'))
        {
            // Entre aspas: o caminho é o que está dentro delas; depois pode vir ",indice".
            var fecha = texto.IndexOf('"', 1);
            if (fecha < 0)
            {
                caminho = texto[1..];
            }
            else
            {
                caminho = texto[1..fecha];
                var resto = texto[(fecha + 1)..].Trim();
                if (resto.StartsWith(','))
                {
                    indice = LerIndice(resto[1..]) ?? 0;
                }
            }
        }
        else
        {
            // Sem aspas: só considera índice se o que vem depois da ÚLTIMA vírgula for um número
            // (pastas podem ter vírgula no nome, ex.: "C:\Foo, Inc\app.exe").
            caminho = texto;
            var virgula = texto.LastIndexOf(',');
            if (virgula >= 0 && LerIndice(texto[(virgula + 1)..]) is { } numero)
            {
                caminho = texto[..virgula];
                indice = numero;
            }
        }

        caminho = caminho.Trim().Trim('"').Trim();
        if (caminho.Length == 0)
        {
            return null;
        }

        caminho = (expandirVariaveis ?? Environment.ExpandEnvironmentVariables)(caminho);

        // Só caminho completo com letra de unidade ("C:\..."). Recusa relativos, rede ("\\servidor") e o que sobrou de "%...%".
        if (!EhCaminhoLocalCompleto(caminho) || caminho.Contains('%'))
        {
            return null;
        }

        return new ReferenciaIcone(caminho, indice);
    }

    private static int? LerIndice(string texto)
        => int.TryParse(texto.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;

    private static bool EhCaminhoLocalCompleto(string caminho)
        => caminho.Length >= 3
           && char.IsAsciiLetter(caminho[0])
           && caminho[1] == ':'
           && caminho[2] is '\\' or '/';
}
