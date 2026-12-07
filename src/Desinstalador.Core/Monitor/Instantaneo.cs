using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Monitor;

/// <summary>
/// Uma entrada da "foto" do sistema: um arquivo, pasta, chave ou valor de registro.
/// </summary>
/// <param name="Tipo">Categoria (reaproveita <see cref="TipoResiduo"/>: o que o monitor acha vira candidato a resto direto).</param>
/// <param name="Caminho">Mesmo formato dos candidatos: "C:\...", "HKLM\SOFTWARE\X", ou "chave\nomeDoValor".</param>
/// <param name="Assinatura">
/// Resumo do conteúdo, só para detectar mudança: tamanho+data para arquivos, hash do dado para valores.
/// Vazia para pastas e chaves (existir já basta). Não precisa ser legível.
/// </param>
public sealed record EntradaInstantaneo(TipoResiduo Tipo, string Caminho, string Assinatura = "");

/// <summary>
/// "Foto" do estado de partes do sistema num instante. Comparar duas fotos (antes/depois de instalar)
/// mostra o que o instalador criou, alterou ou apagou.
/// </summary>
/// <remarks>
/// A chave é (Tipo, Caminho) sem diferenciar maiúsculas/minúsculas, porque o Windows não diferencia:
/// "C:\Foo" e "c:\foo" são o mesmo arquivo, e tratá-los como diferentes geraria falsos "adicionado/removido".
/// </remarks>
public sealed class Instantaneo
{
    private readonly Dictionary<(TipoResiduo, string), EntradaInstantaneo> _entradas = new(new ChaveEntrada());

    /// <summary>Quando a foto foi tirada (UTC). Informativo.</summary>
    public DateTimeOffset TiradoEm { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Se a captura parou no limite de itens: a foto está incompleta e a comparação pode ser enganosa.</summary>
    public bool Truncado { get; set; }

    public int Quantidade => _entradas.Count;

    public IEnumerable<EntradaInstantaneo> Entradas => _entradas.Values;

    /// <summary>Adiciona (ou substitui) uma entrada.</summary>
    public void Adicionar(EntradaInstantaneo entrada) => _entradas[(entrada.Tipo, entrada.Caminho)] = entrada;

    public bool TentarObter(TipoResiduo tipo, string caminho, out EntradaInstantaneo? entrada)
        => _entradas.TryGetValue((tipo, caminho), out entrada);

    private sealed class ChaveEntrada : IEqualityComparer<(TipoResiduo, string)>
    {
        public bool Equals((TipoResiduo, string) x, (TipoResiduo, string) y)
            => x.Item1 == y.Item1 && string.Equals(x.Item2, y.Item2, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((TipoResiduo, string) obj)
            => HashCode.Combine(obj.Item1, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Item2));
    }
}
