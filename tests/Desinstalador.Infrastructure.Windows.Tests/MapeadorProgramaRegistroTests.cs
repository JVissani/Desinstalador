using Desinstalador.Core.Modelos;
using Desinstalador.Core.Programas;
using Desinstalador.Infrastructure.Windows.Programas;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class MapeadorProgramaRegistroTests
{
    private const string Chave = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Foo";

    // Os valores passam pelo registro falso, como o provedor faz com o real (leitura apenas).
    private static ProgramaInstalado? Mapear(Dictionary<string, object?> valores)
    {
        var registro = new RegistroFalso().Adicionar(Chave, valores);
        return MapeadorProgramaRegistro.Mapear(Chave, registro.LerValores(Chave), EscopoInstalacao.Maquina, ArquiteturaPrograma.X64);
    }

    [Fact]
    public void Le_o_DisplayIcon_bruto()
    {
        var programa = Mapear(new() { ["DisplayName"] = "Foo", ["DisplayIcon"] = "\"C:\\Foo\\foo.exe\",0" });

        Assert.NotNull(programa);
        Assert.Equal("\"C:\\Foo\\foo.exe\",0", programa.CaminhoIcone);
        Assert.Equal(new ReferenciaIcone(@"C:\Foo\foo.exe", 0), ReferenciaIcone.Interpretar(programa.CaminhoIcone));
    }

    [Fact]
    public void Remove_espacos_nas_pontas_do_DisplayIcon()
    {
        var programa = Mapear(new() { ["DisplayName"] = "Foo", ["DisplayIcon"] = "  C:\\Foo\\foo.ico  " });

        Assert.Equal(@"C:\Foo\foo.ico", programa!.CaminhoIcone);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(42)]   // tipo inesperado no registro não derruba a leitura
    public void Sem_DisplayIcon_util_fica_nulo(object? valor)
    {
        var valores = new Dictionary<string, object?> { ["DisplayName"] = "Foo" };
        if (valor is not null)
        {
            valores["DisplayIcon"] = valor;
        }

        var programa = Mapear(valores);

        Assert.NotNull(programa);
        Assert.Null(programa.CaminhoIcone);
    }

    [Fact]
    public void Mapeia_os_demais_campos_como_antes()
    {
        var programa = Mapear(new()
        {
            ["DisplayName"] = " Foo ",
            ["Publisher"] = "Acme",
            ["DisplayVersion"] = "1.2",
            ["EstimatedSize"] = 2048,
            ["InstallDate"] = "20240131",
            ["DisplayIcon"] = @"C:\Foo\foo.exe",
        });

        Assert.NotNull(programa);
        Assert.Equal("Foo", programa.Nome);
        Assert.Equal("Acme", programa.Editora);
        Assert.Equal("1.2", programa.Versao);
        Assert.Equal(2048, programa.TamanhoEstimadoKb);
        Assert.Equal(new DateOnly(2024, 1, 31), programa.DataInstalacao);
        Assert.Equal(Chave, programa.ChaveRegistro);
    }
}
