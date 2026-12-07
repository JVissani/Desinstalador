using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Tests;

/// <summary>
/// Testes da regra de negócio mais sensível do produto: o que é seguro sugerir para remoção.
/// Cada teste descreve uma situação real de um desinstalador.
/// </summary>
public class ClassificadorResiduosTests
{
    private static ProgramaInstalado Foo(string? local = @"C:\Program Files\Foo") => new()
    {
        Id = "foo",
        Nome = "Foo",
        Editora = "Acme Inc.",
        LocalInstalacao = local,
        ChaveRegistro = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{FOO-GUID}",
    };

    private static ItemResidual? Classificar(
        ProgramaInstalado alvo,
        TipoResiduo tipo,
        string caminho,
        IReadOnlyCollection<ProgramaInstalado>? outros = null,
        OpcoesClassificacao? opcoes = null)
        => new ClassificadorResiduos(opcoes).Classificar(
            new ContextoClassificacao(alvo, outros ?? Array.Empty<ProgramaInstalado>()),
            new CandidatoResiduo(tipo, caminho));

    // ---------- Evidências positivas ----------

    [Fact]
    public void Item_dentro_da_pasta_de_instalacao_e_seguro_e_vem_marcado()
    {
        var item = Classificar(Foo(), TipoResiduo.Arquivo, @"C:\Program Files\Foo\bin\foo.dll");

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
        Assert.True(item.SelecionadoPorPadrao);
        Assert.NotEmpty(item.Motivos);
    }

    [Fact]
    public void Local_de_instalacao_em_outra_unidade_tambem_funciona()
    {
        var item = Classificar(Foo(@"D:\Apps\Qualquer"), TipoResiduo.Pasta, @"D:\Apps\Qualquer\dados");

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
    }

    [Fact]
    public void Pasta_do_appdata_com_editora_e_nome_e_segura()
    {
        var item = Classificar(Foo(), TipoResiduo.Pasta, @"C:\Users\maria\AppData\Roaming\Acme\Foo");

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel); // 60 (nome) + 25 (editora) = 85
    }

    [Fact]
    public void Pasta_do_appdata_so_com_nome_exato_e_moderada_e_nao_vem_marcada()
    {
        var item = Classificar(Foo(), TipoResiduo.Pasta, @"C:\Users\maria\AppData\Roaming\Foo");

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Moderado, item.Nivel);
        Assert.False(item.SelecionadoPorPadrao);
    }

    [Fact]
    public void Nome_parcial_no_caminho_e_moderado()
    {
        // Usamos um nome com 5+ caracteres normalizados: abaixo disso a correspondência parcial é desligada
        // de propósito (ver teste de nome curto) para evitar falsos positivos.
        var notas = new ProgramaInstalado { Id = "notas", Nome = "Super Notes" };

        var item = Classificar(notas, TipoResiduo.Pasta, @"C:\ProgramData\SuperNotes Updater");

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Moderado, item.Nivel); // 40 pontos (parcial)
    }

    [Fact]
    public void So_a_editora_no_registro_e_avancado()
    {
        // HKCU\SOFTWARE\Acme é compartilhada por TODOS os produtos da Acme: exige revisão cuidadosa.
        var item = Classificar(Foo(), TipoResiduo.ChaveRegistro, @"HKCU\SOFTWARE\Acme");

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Avancado, item.Nivel);
        Assert.False(item.SelecionadoPorPadrao);
    }

    [Fact]
    public void Entrada_de_desinstalacao_do_proprio_programa_e_segura()
    {
        // Mesmo estando dentro de HKLM\SOFTWARE\Microsoft (área protegida), a chave Uninstall\<programa> é exceção.
        var item = Classificar(Foo(), TipoResiduo.ChaveRegistro,
            @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{FOO-GUID}");

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
    }

    // ---------- Proteções ----------

    [Theory]
    [InlineData(TipoResiduo.Arquivo, @"C:\Windows\System32\foo.dll")]
    [InlineData(TipoResiduo.Arquivo, @"D:\Windows\System32\Foo\foo.dll")]               // Windows em outra unidade
    [InlineData(TipoResiduo.Pasta, @"C:\Program Files")]                                  // a própria pasta-mãe
    [InlineData(TipoResiduo.Pasta, @"C:\Users\Foo\Desktop")]                              // usuário chamado "Foo" não é o programa Foo
    [InlineData(TipoResiduo.Pasta, @"C:\")]                                               // raiz do disco
    [InlineData(TipoResiduo.ChaveRegistro, @"HKLM\SYSTEM\CurrentControlSet\Services\Foo")]
    [InlineData(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run")]
    [InlineData(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Microsoft")]
    public void Areas_criticas_sao_protegidas_mesmo_com_o_nome_do_programa_no_caminho(TipoResiduo tipo, string caminho)
    {
        var item = Classificar(Foo(), tipo, caminho);

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Protegido, item.Nivel);
        Assert.False(item.PodeSerRemovido);
        Assert.False(item.SelecionadoPorPadrao);
    }

    [Fact]
    public void Local_de_instalacao_generico_nao_conta_como_evidencia()
    {
        // Alguns instaladores gravam InstallLocation = "C:\Program Files". Se isso valesse, TUDO lá dentro viraria "resto".
        var item = Classificar(Foo(@"C:\Program Files"), TipoResiduo.Pasta, @"C:\Program Files\OutroPrograma\dados");

        Assert.Null(item);
    }

    [Fact]
    public void Nome_curto_demais_nao_gera_correspondencia_parcial()
    {
        var go = new ProgramaInstalado { Id = "go", Nome = "Go" };

        Assert.Null(Classificar(go, TipoResiduo.Pasta, @"C:\Users\maria\AppData\Roaming\Google"));
    }

    // ---------- Vizinhos ----------

    [Fact]
    public void Item_dentro_da_pasta_de_outro_programa_e_descartado()
    {
        var fooPro = new ProgramaInstalado { Id = "foopro", Nome = "Foo Pro", LocalInstalacao = @"C:\Apps\FooPro" };

        // Contém "foo" (parcial = 40), mas pertence ao "Foo Pro" (−60) → abaixo do mínimo → descartado.
        var item = Classificar(Foo(null), TipoResiduo.Pasta, @"C:\Apps\FooPro\dados", new[] { fooPro });

        Assert.Null(item);
    }

    [Fact]
    public void Versoes_do_mesmo_programa_nao_se_penalizam()
    {
        // Mesmo nome normalizado (ex.: Foo x86 e Foo x64): não são "vizinhos".
        var foo64 = new ProgramaInstalado { Id = "foo-x64", Nome = "Foo (x64)", LocalInstalacao = @"C:\Program Files\Foo" };

        var item = Classificar(Foo(), TipoResiduo.Pasta, @"C:\Program Files\Foo\bin", new[] { foo64 });

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
    }

    // ---------- Parametrização ----------

    [Fact]
    public void Limiares_personalizados_mudam_o_nivel_sem_alterar_o_codigo()
    {
        // Mesmo caso do teste "Moderado" (60 pontos), mas com limiar de "Seguro" rebaixado para 60.
        var opcoes = new OpcoesClassificacao { LimiarSeguro = 60 };

        var item = Classificar(Foo(), TipoResiduo.Pasta, @"C:\Users\maria\AppData\Roaming\Foo", opcoes: opcoes);

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
    }

    [Fact]
    public void Selecao_automatica_pode_incluir_moderados()
    {
        var opcoes = new OpcoesClassificacao { NivelMaximoSelecaoAutomatica = NivelMaximoSelecao.Moderado };

        var item = Classificar(Foo(), TipoResiduo.Pasta, @"C:\Users\maria\AppData\Roaming\Foo", opcoes: opcoes);

        Assert.NotNull(item);
        Assert.True(item.SelecionadoPorPadrao);
    }

    [Fact]
    public void Protegido_nunca_vem_marcado_nem_com_selecao_maxima()
    {
        var opcoes = new OpcoesClassificacao { NivelMaximoSelecaoAutomatica = NivelMaximoSelecao.Avancado };

        var item = Classificar(Foo(), TipoResiduo.Arquivo, @"C:\Windows\Foo.dll", opcoes: opcoes);

        Assert.NotNull(item);
        Assert.False(item.SelecionadoPorPadrao);
    }

    // ---------- Lote ----------

    [Fact]
    public void Lote_descarta_irrelevantes_remove_duplicados_e_ordena_do_mais_seguro()
    {
        var candidatos = new[]
        {
            new CandidatoResiduo(TipoResiduo.ChaveRegistro, @"HKCU\SOFTWARE\Acme"),                      // Avançado (25)
            new CandidatoResiduo(TipoResiduo.Pasta, @"C:\Program Files\Foo"),                            // Seguro
            new CandidatoResiduo(TipoResiduo.Pasta, @"c:\program files\foo\"),                           // duplicata (caixa/barra final)
            new CandidatoResiduo(TipoResiduo.Pasta, @"C:\Users\maria\AppData\Roaming\Foo"),              // Moderado (60)
            new CandidatoResiduo(TipoResiduo.Pasta, @"C:\Users\maria\Documentos\Fotos"),                 // irrelevante
            new CandidatoResiduo(TipoResiduo.Arquivo, "   "),                                            // caminho vazio
        };

        var resultado = new ClassificadorResiduos().ClassificarLote(new ContextoClassificacao(Foo()), candidatos);

        Assert.Equal(3, resultado.Count);
        Assert.Equal(
            new[] { NivelSeguranca.Seguro, NivelSeguranca.Moderado, NivelSeguranca.Avancado },
            resultado.Select(i => i.Nivel).ToArray());
    }
}

/// <summary>Serviços e entradas de inicialização: o que vale é ONDE está o executável que eles chamam.</summary>
public class ClassificadorServicosEInicializacaoTests
{
    private static readonly ProgramaInstalado Foo = new()
    {
        Id = "foo",
        Nome = "Foo",
        LocalInstalacao = @"C:\Program Files\Foo",
    };

    private static ItemResidual? Classificar(CandidatoResiduo candidato, params ProgramaInstalado[] outros)
        => new ClassificadorResiduos().Classificar(new ContextoClassificacao(Foo, outros), candidato);

    [Fact]
    public void Servico_cujo_executavel_esta_na_pasta_do_programa_e_seguro()
    {
        var item = Classificar(new CandidatoResiduo(TipoResiduo.Servico, "XyzSvc", @"""C:\Program Files\Foo\svc.exe"" -k run"));

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
    }

    [Fact]
    public void Servico_com_nome_estranho_e_executavel_em_outro_lugar_e_descartado()
    {
        var item = Classificar(new CandidatoResiduo(TipoResiduo.Servico, "XyzSvc", @"C:\Windows\System32\svchost.exe -k netsvcs"));

        Assert.Null(item);
    }

    [Fact]
    public void Servico_cujo_executavel_esta_na_pasta_de_outro_programa_nao_e_sugerido()
    {
        var bar = new ProgramaInstalado { Id = "bar", Nome = "Bar", LocalInstalacao = @"C:\Program Files\Bar" };

        var item = Classificar(new CandidatoResiduo(TipoResiduo.Servico, "BarFooSvc", @"C:\Program Files\Bar\svc.exe"), bar);

        Assert.Null(item);
    }

    [Fact]
    public void Entrada_de_inicializacao_apontando_para_o_programa_nao_e_protegida_e_e_segura()
    {
        // O valor fica dentro de HKCU\SOFTWARE\Microsoft (protegido), mas as chaves "Run" são exceção: é onde o resto mora.
        var item = Classificar(new CandidatoResiduo(
            TipoResiduo.ValorRegistro,
            @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run\FooTray",
            @"""C:\Program Files\Foo\tray.exe"""));

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Seguro, item.Nivel);
    }

    [Fact]
    public void A_propria_chave_Run_continua_protegida()
    {
        var item = Classificar(new CandidatoResiduo(TipoResiduo.ChaveRegistro, @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run"));

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Protegido, item.Nivel);
    }
}
