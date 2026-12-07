using Desinstalador.Core.Programas;

namespace Desinstalador.Core.Tests;

public class ReferenciaIconeTests
{
    // Expansão previsível, sem depender das variáveis da máquina que roda o teste.
    private static string Expandir(string texto) => texto
        .Replace("%SystemRoot%", @"C:\Windows", StringComparison.OrdinalIgnoreCase)
        .Replace("%ProgramFiles%", @"C:\Program Files", StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData("\"C:\\x\\app.exe\",0", @"C:\x\app.exe", 0)]
    [InlineData("\"C:\\x\\app.exe\", 2", @"C:\x\app.exe", 2)]
    [InlineData(@"C:\x\app.exe,0", @"C:\x\app.exe", 0)]
    [InlineData(@"C:\x\app.exe,-101", @"C:\x\app.exe", -101)]
    [InlineData(@"C:\x\app.ico", @"C:\x\app.ico", 0)]
    [InlineData("\"C:\\x\\app.ico\"", @"C:\x\app.ico", 0)]
    [InlineData(@"  C:\x\app.exe  ", @"C:\x\app.exe", 0)]
    [InlineData(@"%SystemRoot%\System32\msiexec.exe,0", @"C:\Windows\System32\msiexec.exe", 0)]
    [InlineData("\"%ProgramFiles%\\Foo\\foo.exe\",1", @"C:\Program Files\Foo\foo.exe", 1)]
    [InlineData(@"C:\Foo, Inc\app.exe", @"C:\Foo, Inc\app.exe", 0)]        // vírgula no nome da pasta não é índice
    [InlineData(@"C:\Foo, Inc\app.exe,3", @"C:\Foo, Inc\app.exe", 3)]
    [InlineData("\"C:\\x\\app.exe", @"C:\x\app.exe", 0)]                  // aspas sem fechar
    [InlineData("\"C:\\x\\app.exe\",abc", @"C:\x\app.exe", 0)]            // índice inválido vira 0
    public void Interpreta_formatos_do_DisplayIcon(string valor, string caminho, int indice)
    {
        var referencia = ReferenciaIcone.Interpretar(valor, Expandir);

        Assert.NotNull(referencia);
        Assert.Equal(caminho, referencia.Caminho);
        Assert.Equal(indice, referencia.Indice);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    [InlineData(",0")]
    [InlineData("app.exe,0")]                          // relativo: não sabemos de onde
    [InlineData(@"\\servidor\pasta\app.exe,0")]       // rede: poderia travar a lista
    [InlineData(@"%VariavelQueNaoExiste%\app.exe")]   // não expandiu
    public void Recusa_o_que_nao_da_para_usar(string? valor)
        => Assert.Null(ReferenciaIcone.Interpretar(valor, Expandir));

    [Fact]
    public void Sem_funcao_propria_usa_as_variaveis_do_sistema()
    {
        // Caminho sem variáveis não muda com a expansão padrão, em qualquer sistema.
        var referencia = ReferenciaIcone.Interpretar(@"C:\x\app.exe,1");

        Assert.Equal(new ReferenciaIcone(@"C:\x\app.exe", 1), referencia);
    }
}
