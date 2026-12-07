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

public class ConstrutorPerfilTests
{
    private static EntradaInstantaneo E(TipoResiduo tipo, string caminho) => new(tipo, caminho);

    private static DiferencaInstalacao Dif(params EntradaInstantaneo[] adicionados)
        => new(adicionados, Array.Empty<EntradaInstantaneo>(), Array.Empty<EntradaInstantaneo>());

    [Fact]
    public void Itens_dentro_de_uma_pasta_nova_nao_sao_repetidos()
    {
        var perfil = ConstrutorPerfil.Construir("Acme", Dif(
            E(TipoResiduo.Pasta, @"C:\Program Files\Acme"),
            E(TipoResiduo.Pasta, @"C:\Program Files\Acme\bin"),
            E(TipoResiduo.Arquivo, @"C:\Program Files\Acme\bin\app.exe"),
            E(TipoResiduo.Arquivo, @"C:\Program Files\Acme.ini")));   // nome parecido, mas FORA da pasta

        Assert.Equal(
            new[] { @"C:\Program Files\Acme", @"C:\Program Files\Acme.ini" },
            perfil.Itens.Select(i => i.Caminho));
    }

    [Fact]
    public void Valores_dentro_de_uma_chave_nova_nao_sao_repetidos()
    {
        var perfil = ConstrutorPerfil.Construir("Acme", Dif(
            E(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Acme"),
            E(TipoResiduo.ValorRegistro, @"HKLM\SOFTWARE\Acme\Versao"),
            E(TipoResiduo.ValorRegistro, @"HKLM\SOFTWARE\Outro\Versao")));   // chave pai não é nova: o valor entra

        Assert.Equal(2, perfil.Itens.Count);
        Assert.DoesNotContain(perfil.Itens, i => i.Caminho == @"HKLM\SOFTWARE\Acme\Versao");
    }

    [Fact]
    public void Alterados_nunca_entram_no_perfil()
    {
        var dif = new DiferencaInstalacao(
            new[] { E(TipoResiduo.Arquivo, @"C:\Acme\a.dll") },
            new[] { E(TipoResiduo.Arquivo, @"C:\Windows\hosts") },
            Array.Empty<EntradaInstantaneo>());

        var perfil = ConstrutorPerfil.Construir("Acme", dif);

        Assert.Single(perfil.Itens);
    }

    [Fact]
    public void Detecta_o_id_do_programa_pela_chave_Uninstall_nova()
    {
        var perfil = ConstrutorPerfil.Construir("Acme", Dif(
            E(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{ABC-123}")));

        Assert.Equal("{ABC-123}", perfil.ProgramaId);
    }

    [Fact]
    public void Sem_chave_Uninstall_o_id_fica_nulo()
        => Assert.Null(ConstrutorPerfil.Construir("Acme", Dif(E(TipoResiduo.Pasta, @"C:\Acme"))).ProgramaId);

    [Fact]
    public void Nome_vazio_e_recusado()
        => Assert.Throws<ArgumentException>(() => ConstrutorPerfil.Construir("  ", Dif()));

    [Fact]
    public void Diferenca_incompleta_gera_perfil_incompleto()
    {
        var dif = new DiferencaInstalacao(Array.Empty<EntradaInstantaneo>(), Array.Empty<EntradaInstantaneo>(), Array.Empty<EntradaInstantaneo>(), Incompleta: true);

        Assert.True(ConstrutorPerfil.Construir("Acme", dif).Incompleto);
    }
}

public class ClassificadorComMonitorTests
{
    private static readonly ProgramaInstalado Alvo = new() { Id = "x", Nome = "Zeta Editor", Editora = "Zeta" };

    private static ItemResidual? Classificar(string caminho, bool confirmado, TipoResiduo tipo = TipoResiduo.Pasta)
        => new Desinstalador.Core.Classificacao.ClassificadorResiduos().Classificar(
            new Desinstalador.Core.Classificacao.ContextoClassificacao(Alvo),
            new CandidatoResiduo(tipo, caminho, ConfirmadoPeloMonitor: confirmado));

    [Fact]
    public void Item_confirmado_pelo_monitor_e_seguro_mesmo_sem_nome_parecido()
    {
        var item = Classificar(@"C:\Dados\Misterio123", confirmado: true);

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
        Assert.True(item.SelecionadoPorPadrao);
        Assert.Contains("monitor", item.Motivos[0]);
    }

    [Fact]
    public void Sem_confirmacao_do_monitor_o_mesmo_item_e_descartado()
        => Assert.Null(Classificar(@"C:\Dados\Misterio123", confirmado: false));

    [Fact]
    public void Monitor_nao_libera_area_protegida()
    {
        var item = Classificar(@"C:\Windows\System32\drivers", confirmado: true);

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Protegido, item.Nivel);
        Assert.False(item.SelecionadoPorPadrao);
    }
}
