using Desinstalador.Core.Modelos;
using Desinstalador.Core.Monitor;

namespace Desinstalador.Core.Tests;

public class MonitorInstalacaoTests
{
    private static Instantaneo Foto(params EntradaInstantaneo[] entradas)
    {
        var foto = new Instantaneo();
        foreach (var e in entradas)
        {
            foto.Adicionar(e);
        }

        return foto;
    }

    private static EntradaInstantaneo Arq(string caminho, string assinatura = "1|1") => new(TipoResiduo.Arquivo, caminho, assinatura);

    [Fact]
    public void Detecta_adicionados_alterados_e_removidos()
    {
        var antes = Foto(Arq(@"C:\Dados\muda.txt", "1|1"), Arq(@"C:\Dados\some.txt"), Arq(@"C:\Dados\igual.txt"));
        var depois = Foto(Arq(@"C:\Dados\muda.txt", "2|2"), Arq(@"C:\Dados\igual.txt"), Arq(@"C:\Acme\novo.dll"));

        var dif = ComparadorInstantaneos.Comparar(antes, depois);

        Assert.Equal(new[] { @"C:\Acme\novo.dll" }, dif.Adicionados.Select(e => e.Caminho));
        Assert.Equal(new[] { @"C:\Dados\muda.txt" }, dif.Alterados.Select(e => e.Caminho));
        Assert.Equal(new[] { @"C:\Dados\some.txt" }, dif.Removidos.Select(e => e.Caminho));
    }

    [Fact]
    public void Fotos_iguais_dao_diferenca_vazia()
    {
        var antes = Foto(Arq(@"C:\A\x.txt"));
        var depois = Foto(Arq(@"C:\A\x.txt"));

        Assert.True(ComparadorInstantaneos.Comparar(antes, depois).Vazia);
    }

    [Fact]
    public void Maiusculas_e_minusculas_no_caminho_nao_geram_falso_adicionado()
    {
        var antes = Foto(Arq(@"C:\Foo\A.TXT"));
        var depois = Foto(Arq(@"c:\foo\a.txt"));

        Assert.True(ComparadorInstantaneos.Comparar(antes, depois).Vazia);
    }

    [Fact]
    public void Mesmo_caminho_com_tipo_diferente_e_outra_entrada()
    {
        var antes = Foto(new EntradaInstantaneo(TipoResiduo.Pasta, @"C:\X"));
        var depois = Foto(new EntradaInstantaneo(TipoResiduo.Arquivo, @"C:\X"));

        var dif = ComparadorInstantaneos.Comparar(antes, depois);

        Assert.Single(dif.Adicionados);
        Assert.Single(dif.Removidos);
    }

    [Fact]
    public void Filtro_descarta_ruido_do_sistema()
    {
        var antes = Foto();
        var depois = Foto(
            Arq(@"C:\Users\x\AppData\Local\Temp\setup123.tmp"),
            Arq(@"C:\Windows\Logs\CBS\cbs.txt"),
            Arq(@"C:\Acme\install.log"),
            Arq(@"C:\Acme\app.exe"));

        var dif = ComparadorInstantaneos.Comparar(antes, depois, new FiltroRuido());

        Assert.Equal(new[] { @"C:\Acme\app.exe" }, dif.Adicionados.Select(e => e.Caminho));
    }

    [Fact]
    public void Filtro_pega_pasta_Temp_mesmo_sendo_o_ultimo_trecho()
        => Assert.True(new FiltroRuido().EhRuido(@"C:\Users\x\AppData\Local\Temp"));

    [Fact]
    public void Filtro_nao_confunde_pasta_de_nome_parecido()
        => Assert.False(new FiltroRuido().EhRuido(@"C:\Program Files\Acme\Templates\a.dat"));

    [Fact]
    public void Sem_filtro_o_ruido_e_mantido()
    {
        var dif = ComparadorInstantaneos.Comparar(Foto(), Foto(Arq(@"C:\Acme\install.log")));

        Assert.Single(dif.Adicionados);
    }

    [Fact]
    public void Foto_truncada_marca_a_diferenca_como_incompleta()
    {
        var depois = Foto(Arq(@"C:\A\x"));
        depois.Truncado = true;

        Assert.True(ComparadorInstantaneos.Comparar(Foto(), depois).Incompleta);
    }

    [Fact]
    public void Resultado_vem_ordenado_por_caminho()
    {
        var depois = Foto(Arq(@"C:\B\2"), Arq(@"C:\A\1"), Arq(@"C:\C\3"));

        var dif = ComparadorInstantaneos.Comparar(Foto(), depois);

        Assert.Equal(new[] { @"C:\A\1", @"C:\B\2", @"C:\C\3" }, dif.Adicionados.Select(e => e.Caminho));
    }
}
