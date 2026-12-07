using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;

namespace Desinstalador.Core.Tests;

public class TermosBuscaTests
{
    private static TermosBusca Termos(string nome, string? editora = null, string? local = null)
        => new(new ProgramaInstalado { Id = "x", Nome = nome, Editora = editora, LocalInstalacao = local });

    [Theory]
    [InlineData("Foo", TipoCorrespondencia.Nome)]            // igual
    [InlineData("FOO", TipoCorrespondencia.Nome)]            // caixa não importa
    [InlineData("Acme", TipoCorrespondencia.Editora)]        // só editora → contêiner, deve-se descer
    [InlineData("Outra Coisa", TipoCorrespondencia.Nenhuma)]
    [InlineData("", TipoCorrespondencia.Nenhuma)]
    public void Avalia_nomes_curtos_so_por_igualdade(string trecho, TipoCorrespondencia esperado)
        => Assert.Equal(esperado, Termos("Foo", "Acme Inc.").Avaliar(trecho));

    [Fact]
    public void Nome_longo_aceita_correspondencia_parcial()
        => Assert.Equal(TipoCorrespondencia.Nome, Termos("Super Notes").Avaliar("SuperNotes Updater"));

    [Fact]
    public void Nome_curto_nao_aceita_correspondencia_parcial()
        // "foo" tem 3 caracteres (< mínimo parcial de 5): "Foo Updater" não casa, evitando falsos positivos.
        => Assert.Equal(TipoCorrespondencia.Nenhuma, Termos("Foo").Avaliar("Foo Updater"));

    [Fact]
    public void Nome_tem_prioridade_sobre_editora()
        => Assert.Equal(TipoCorrespondencia.Nome, Termos("Acme", "Acme Inc.").Avaliar("Acme"));

    [Theory]
    [InlineData(@"""C:\Program Files\Foo\foo.exe"" /silent", true)]
    [InlineData(@"C:\Program Files\Foo\bin\svc.exe -k run", true)]
    [InlineData(@"""C:\Program Files\Outro\o.exe""", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Comando_aponta_para_a_pasta_de_instalacao(string? comando, bool esperado)
        => Assert.Equal(esperado, Termos("Foo", local: @"C:\Program Files\Foo").ComandoApontaParaLocal(comando));

    [Fact]
    public void Local_generico_nao_conta_para_comandos()
        // InstallLocation = "C:\Program Files" é genérico demais: qualquer programa lá dentro "apontaria" para ele.
        => Assert.False(Termos("Foo", local: @"C:\Program Files").ComandoApontaParaLocal(@"""C:\Program Files\Outro\o.exe"""));
}

public class ComandoUtilTests
{
    [Theory]
    [InlineData(@"""C:\Program Files\Foo\foo.exe"" /silent", @"C:\Program Files\Foo\foo.exe")]
    [InlineData(@"C:\Program Files\Foo\foo.exe /silent", @"C:\Program Files\Foo\foo.exe")]   // sem aspas, com espaço no caminho
    [InlineData(@"C:\Foo\foo.exe", @"C:\Foo\foo.exe")]
    [InlineData(@"""C:\Foo\foo.exe""", @"C:\Foo\foo.exe")]
    [InlineData(@"C:\Foo\foo.dll,Entrada", @"C:\Foo\foo.dll,Entrada")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Extrai_o_caminho_do_executavel(string? comando, string? esperado)
        => Assert.Equal(esperado, ComandoUtil.ExtrairCaminhoExecutavel(comando));
}
