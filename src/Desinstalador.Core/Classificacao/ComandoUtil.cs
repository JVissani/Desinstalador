namespace Desinstalador.Core.Classificacao;

/// <summary>Utilitários para linhas de comando gravadas no registro (serviços, inicialização automática).</summary>
public static class ComandoUtil
{
    /// <summary>
    /// Extrai o caminho do executável de uma linha de comando. Exemplos:
    /// <c>"C:\Program Files\Foo\foo.exe" /silent</c> → <c>C:\Program Files\Foo\foo.exe</c>;
    /// <c>C:\Foo\foo.exe -k</c> → <c>C:\Foo\foo.exe</c>.
    /// </summary>
    /// <remarks>
    /// Por que não simplesmente cortar no primeiro espaço: "C:\Program Files\..." tem espaço no caminho.
    /// Por isso: com aspas, vale o que está entre elas; sem aspas, vale até o primeiro ".exe".
    /// </remarks>
    /// <returns>O caminho, ou <c>null</c> se não for possível identificar um.</returns>
    public static string? ExtrairCaminhoExecutavel(string? comando)
    {
        if (string.IsNullOrWhiteSpace(comando))
        {
            return null;
        }

        var texto = comando.Trim();

        if (texto[0] == '"')
        {
            var fim = texto.IndexOf('"', 1);
            var interno = fim > 1 ? texto[1..fim] : texto[1..];
            return string.IsNullOrWhiteSpace(interno) ? null : interno.Trim();
        }

        var posicaoExe = texto.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (posicaoExe >= 0)
        {
            return texto[..(posicaoExe + 4)];
        }

        // Sem aspas e sem ".exe": melhor palpite é o primeiro "pedaço" (ex.: "C:\Foo\foo.dll,Entrada").
        var primeiro = texto.Split(' ', 2)[0].Trim();
        return primeiro.Length == 0 ? null : primeiro;
    }
}
