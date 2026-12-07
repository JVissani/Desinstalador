using Desinstalador.Core.Classificacao;

namespace Desinstalador.Core.Tests;

public class NormalizadorTextoTests
{
    private static readonly IReadOnlySet<string> Ignoradas = OpcoesClassificacao.Padrao.PalavrasIgnoradas;

    [Theory]
    [InlineData("7-Zip 23.01 (x64)", "7zip")]      // versão e arquitetura não identificam o programa
    [InlineData("Müller Soluções", "mullersolucoes")] // acentos removidos
    [InlineData("Foo, Inc.", "foo")]                // sufixo societário ignorado
    [InlineData("Acme Corporation", "acme")]
    [InlineData("Foo Bar", "foobar")]               // espaços não impedem casar com a pasta "FooBar"
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Normaliza_para_forma_comparavel(string? entrada, string esperado)
        => Assert.Equal(esperado, NormalizadorTexto.Normalizar(entrada, Ignoradas));

    [Fact]
    public void Nome_so_com_numero_e_preservado()
        // "7" não é versão (não tem ponto); descartar números puros destruiria nomes como "7-Zip".
        => Assert.Equal("7zip", NormalizadorTexto.Normalizar("7-Zip", Ignoradas));
}
