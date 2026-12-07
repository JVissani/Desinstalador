namespace Desinstalador.Core.Desinstalacao;

/// <summary>Linha de comando separada em executável e argumentos.</summary>
public sealed record ComandoAnalisado(string Executavel, string Argumentos);

/// <summary>Separa executável e argumentos de um UninstallString.</summary>
public static class AnalisadorComando
{
    /// <summary>
    /// Exemplos:
    /// <c>"C:\Program Files\Foo\unins000.exe" /x</c> → (<c>C:\Program Files\Foo\unins000.exe</c>, <c>/x</c>);
    /// <c>MsiExec.exe /X{GUID}</c> → (<c>MsiExec.exe</c>, <c>/X{GUID}</c>);
    /// <c>C:\Program Files\Foo\un.exe -u</c> (sem aspas, com espaço no caminho) → (<c>C:\Program Files\Foo\un.exe</c>, <c>-u</c>).
    /// </summary>
    /// <remarks>
    /// Por que não usar um parser de argv: o UninstallString NÃO segue as regras de linha de comando de forma confiável
    /// (caminhos com espaço sem aspas são comuns). Por isso: com aspas vale o que está entre elas; sem aspas, vale até o
    /// primeiro ".exe" seguido de espaço/fim; senão, a primeira palavra.
    /// </remarks>
    /// <returns>O comando analisado, ou <c>null</c> se não houver nada executável.</returns>
    public static ComandoAnalisado? Analisar(string? comando)
    {
        if (string.IsNullOrWhiteSpace(comando))
        {
            return null;
        }

        var texto = comando.Trim();

        if (texto[0] == '"')
        {
            var fim = texto.IndexOf('"', 1);
            if (fim < 0)
            {
                return null; // aspas sem fechar: ambíguo demais para executar
            }

            var executavel = texto[1..fim].Trim();
            return executavel.Length == 0 ? null : new ComandoAnalisado(executavel, texto[(fim + 1)..].Trim());
        }

        var indice = 0;
        while (true)
        {
            var posicao = texto.IndexOf(".exe", indice, StringComparison.OrdinalIgnoreCase);
            if (posicao < 0)
            {
                break;
            }

            var depois = posicao + 4;
            if (depois == texto.Length || char.IsWhiteSpace(texto[depois]))
            {
                return new ComandoAnalisado(texto[..depois], texto[depois..].Trim());
            }

            indice = depois; // ".exe" no meio de outro nome (ex.: "foo.exe.config"): continua procurando
        }

        var partes = texto.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new ComandoAnalisado(partes[0], partes.Length > 1 ? partes[1] : string.Empty);
    }
}
