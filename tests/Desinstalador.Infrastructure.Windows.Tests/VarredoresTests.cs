using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Desinstalador.Infrastructure.Windows.Varredura;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

/// <summary>Cria uma pasta temporária exclusiva do teste e a apaga no fim.</summary>
public sealed class PastaTemporaria : IDisposable
{
    public PastaTemporaria()
    {
        Caminho = Path.Combine(Path.GetTempPath(), "desinstalador-testes-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Caminho);
    }

    public string Caminho { get; }

    public string Criar(params string[] partes)
    {
        var caminho = Path.Combine(new[] { Caminho }.Concat(partes).ToArray());
        Directory.CreateDirectory(caminho);
        return caminho;
    }

    public string CriarArquivo(params string[] partes)
    {
        var caminho = Path.Combine(new[] { Caminho }.Concat(partes).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllText(caminho, string.Empty);
        return caminho;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Caminho, recursive: true);
        }
        catch (IOException)
        {
            // Limpeza best-effort: uma pasta temporária que sobrar não deve falhar o teste.
        }
    }
}

public class VarredorArquivosTests
{
    private static readonly ProgramaInstalado Foo = new() { Id = "foo", Nome = "Foo", Editora = "Acme Inc." };

    private static List<CandidatoResiduo> Buscar(ProgramaInstalado alvo, OpcoesVarredura opcoes)
        => new VarredorArquivos(opcoes, NullLogger<VarredorArquivos>.Instance)
            .Buscar(alvo, new TermosBusca(alvo), CancellationToken.None)
            .ToList();

    [Fact]
    public void Acha_pasta_com_o_nome_do_programa_sem_explorar_o_conteudo_dela()
    {
        using var raiz = new PastaTemporaria();
        var pastaFoo = raiz.Criar("Foo");
        raiz.CriarArquivo("Foo", "dados", "x.dat");     // dentro de Foo: NÃO deve virar candidato separado
        raiz.Criar("Outro");

        var achados = Buscar(Foo, new OpcoesVarredura { RaizesArquivos = new[] { raiz.Caminho } });

        var unico = Assert.Single(achados);
        Assert.Equal(TipoResiduo.Pasta, unico.Tipo);
        Assert.Equal(pastaFoo, unico.Caminho);
    }

    [Fact]
    public void Pasta_so_da_editora_e_devolvida_e_explorada_para_achar_o_produto()
    {
        using var raiz = new PastaTemporaria();
        var editora = raiz.Criar("Acme");
        var produto = raiz.Criar("Acme", "Foo");

        var caminhos = Buscar(Foo, new OpcoesVarredura { RaizesArquivos = new[] { raiz.Caminho } })
            .Select(c => c.Caminho)
            .ToList();

        Assert.Contains(editora, caminhos);
        Assert.Contains(produto, caminhos);
    }

    [Fact]
    public void Respeita_a_profundidade_maxima()
    {
        using var raiz = new PastaTemporaria();
        raiz.Criar("Acme", "Fundo", "Foo");   // Foo está no nível 3

        var raso = Buscar(Foo, new OpcoesVarredura { RaizesArquivos = new[] { raiz.Caminho }, ProfundidadeArquivos = 2 });
        var fundo = Buscar(Foo, new OpcoesVarredura { RaizesArquivos = new[] { raiz.Caminho }, ProfundidadeArquivos = 3 });

        Assert.DoesNotContain(raso, c => c.Caminho.EndsWith("Foo"));
        Assert.Contains(fundo, c => c.Caminho.EndsWith("Foo"));
    }

    [Fact]
    public void Inclui_a_pasta_de_instalacao_informada_pelo_programa_se_existir()
    {
        using var raiz = new PastaTemporaria();
        var instalacao = raiz.Criar("QualquerNome");
        var alvo = Foo with { LocalInstalacao = instalacao };

        var achados = Buscar(alvo, new OpcoesVarredura());

        Assert.Contains(achados, c => c.Caminho == instalacao && c.Tipo == TipoResiduo.Pasta);
    }

    [Fact]
    public void Nao_devolve_duplicados_quando_a_pasta_de_instalacao_tambem_esta_numa_raiz()
    {
        using var raiz = new PastaTemporaria();
        var pastaFoo = raiz.Criar("Foo");
        var alvo = Foo with { LocalInstalacao = pastaFoo };

        var achados = Buscar(alvo, new OpcoesVarredura { RaizesArquivos = new[] { raiz.Caminho } });

        Assert.Single(achados);
    }

    [Fact]
    public void Ignora_raizes_que_nao_existem()
    {
        var achados = Buscar(Foo, new OpcoesVarredura { RaizesArquivos = new[] { "/nao/existe/mesmo" } });

        Assert.Empty(achados);
    }

    [Fact]
    public void Respeita_o_limite_de_candidatos()
    {
        using var raiz = new PastaTemporaria();
        for (var i = 0; i < 5; i++)
        {
            raiz.Criar("Acme" + i, "Foo"); // 5 pastas "AcmeN" (editora, parcial) + 5 "Foo"
        }

        var alvo = new ProgramaInstalado { Id = "foo", Nome = "Foo", Editora = "Acme" };
        var achados = Buscar(alvo, new OpcoesVarredura { RaizesArquivos = new[] { raiz.Caminho }, LimiteCandidatosPorFonte = 3 });

        Assert.Equal(3, achados.Count);
    }

    [Fact]
    public void Nao_segue_links_simbolicos()
    {
        using var raiz = new PastaTemporaria();
        using var fora = new PastaTemporaria();
        fora.Criar("Foo");
        var link = Path.Combine(raiz.Caminho, "Acme");

        try
        {
            Directory.CreateSymbolicLink(link, fora.Caminho);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return; // ambiente sem permissão para criar links: o teste não se aplica
        }

        var achados = Buscar(Foo, new OpcoesVarredura { RaizesArquivos = new[] { raiz.Caminho } });

        Assert.Empty(achados);
    }
}

public class VarredorAtalhosETarefasTests
{
    private static readonly ProgramaInstalado Foo = new() { Id = "foo", Nome = "Foo" };

    [Fact]
    public void Atalhos_acha_lnk_com_o_nome_e_pasta_do_menu_iniciar_dedicada()
    {
        using var menu = new PastaTemporaria();
        var lnk = menu.CriarArquivo("Foo.lnk");
        menu.CriarArquivo("Outro.lnk");
        var pastaFoo = menu.Criar("Foo");

        var achados = new VarredorAtalhos(new OpcoesVarredura { RaizesAtalhos = new[] { menu.Caminho } }, NullLogger<VarredorAtalhos>.Instance)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None)
            .ToList();

        Assert.Contains(achados, c => c.Tipo == TipoResiduo.Atalho && c.Caminho == lnk);
        Assert.Contains(achados, c => c.Tipo == TipoResiduo.Pasta && c.Caminho == pastaFoo);
        Assert.DoesNotContain(achados, c => c.Caminho.EndsWith("Outro.lnk"));
    }

    [Fact]
    public void Tarefas_devolve_caminho_relativo_a_pasta_de_tarefas()
    {
        using var tarefas = new PastaTemporaria();
        tarefas.CriarArquivo("Foo", "Atualizador");   // tarefa dentro de uma pasta "Foo"
        tarefas.CriarArquivo("OutraTarefa");

        var achados = new VarredorTarefas(new OpcoesVarredura { PastaTarefas = tarefas.Caminho }, NullLogger<VarredorTarefas>.Instance)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None)
            .ToList();

        // Só a PASTA "Foo" é candidata (as tarefas dela vão junto); "OutraTarefa" não tem relação.
        var unico = Assert.Single(achados);
        Assert.Equal(TipoResiduo.TarefaAgendada, unico.Tipo);
        Assert.Equal(@"\Foo", unico.Caminho);
    }

    [Fact]
    public void Tarefas_sem_pasta_configurada_nao_devolve_nada()
    {
        var achados = new VarredorTarefas(new OpcoesVarredura(), NullLogger<VarredorTarefas>.Instance)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None);

        Assert.Empty(achados);
    }
}

public class VarredorRegistroETarefasServicosTests
{
    private static readonly ProgramaInstalado Foo = new()
    {
        Id = "foo",
        Nome = "Foo",
        Editora = "Acme Inc.",
        LocalInstalacao = @"C:\Program Files\Foo",
        ChaveRegistro = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{FOO}",
    };

    private static OpcoesVarredura Opcoes => new();

    [Fact]
    public void Registro_acha_chave_do_programa_chave_da_editora_e_produto_dentro_dela()
    {
        var registro = new RegistroFalso()
            .Adicionar(@"HKCU\SOFTWARE\Acme\Foo")
            .Adicionar(@"HKCU\SOFTWARE\Acme\OutroProduto")
            .Adicionar(@"HKCU\SOFTWARE\Foo")
            .Adicionar(@"HKCU\SOFTWARE\Irrelevante");

        var caminhos = new VarredorRegistro(registro, Opcoes, NullLogger<VarredorRegistro>.Instance)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None)
            .Select(c => c.Caminho)
            .ToList();

        Assert.Contains(@"HKCU\SOFTWARE\Acme", caminhos);          // editora (contêiner)
        Assert.Contains(@"HKCU\SOFTWARE\Acme\Foo", caminhos);     // produto dentro da editora
        Assert.Contains(@"HKCU\SOFTWARE\Foo", caminhos);
        Assert.DoesNotContain(@"HKCU\SOFTWARE\Acme\OutroProduto", caminhos);
        Assert.DoesNotContain(@"HKCU\SOFTWARE\Irrelevante", caminhos);
    }

    [Fact]
    public void Registro_nao_explora_subchaves_ignoradas_como_Microsoft()
    {
        var registro = new RegistroFalso().Adicionar(@"HKLM\SOFTWARE\Microsoft\Foo");

        var achados = new VarredorRegistro(registro, Opcoes, NullLogger<VarredorRegistro>.Instance)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None);

        Assert.Empty(achados);
    }

    [Fact]
    public void Registro_inclui_a_chave_de_desinstalacao_que_ficou()
    {
        var registro = new RegistroFalso().Adicionar(Foo.ChaveRegistro!);

        var achados = new VarredorRegistro(registro, Opcoes, NullLogger<VarredorRegistro>.Instance)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None)
            .ToList();

        Assert.Contains(achados, c => c.Tipo == TipoResiduo.ChaveRegistro && c.Caminho == Foo.ChaveRegistro);
    }

    [Fact]
    public void Registro_acha_entrada_de_inicializacao_pelo_nome_ou_pelo_caminho_do_executavel()
    {
        var run = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        var registro = new RegistroFalso().Adicionar(run, new Dictionary<string, object?>
        {
            ["FooTray"] = @"""C:\Program Files\Foo\tray.exe""",          // pelo caminho (nome "FooTray" não casa)
            ["Foo"] = @"C:\Outro\qualquer.exe",                           // pelo nome
            ["Spotify"] = @"""C:\Users\x\AppData\Roaming\Spotify\s.exe""", // irrelevante
        });

        var achados = new VarredorRegistro(registro, Opcoes, NullLogger<VarredorRegistro>.Instance)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None)
            .Where(c => c.Tipo == TipoResiduo.ValorRegistro)
            .ToList();

        Assert.Equal(2, achados.Count);
        Assert.Contains(achados, c => c.Caminho == run + @"\FooTray" && c.Detalhe!.Contains("tray.exe"));
        Assert.Contains(achados, c => c.Caminho == run + @"\Foo");
    }

    [Fact]
    public void Servicos_acha_pelo_nome_e_pelo_executavel_e_devolve_o_nome_do_servico()
    {
        var servicos = @"HKLM\SYSTEM\CurrentControlSet\Services";
        var registro = new RegistroFalso()
            .Adicionar($@"{servicos}\Foo", new Dictionary<string, object?> { ["ImagePath"] = @"C:\Updater\u.exe" })
            .Adicionar($@"{servicos}\XyzSvc", new Dictionary<string, object?> { ["ImagePath"] = @"""C:\Program Files\Foo\svc.exe"" -k run" })
            .Adicionar($@"{servicos}\Spooler", new Dictionary<string, object?> { ["ImagePath"] = @"C:\Windows\System32\spoolsv.exe" });

        var achados = new VarredorServicos(registro, Opcoes)
            .Buscar(Foo, new TermosBusca(Foo), CancellationToken.None)
            .ToList();

        Assert.Equal(2, achados.Count);
        Assert.All(achados, c => Assert.Equal(TipoResiduo.Servico, c.Tipo));
        Assert.Contains(achados, c => c.Caminho == "XyzSvc");
        Assert.Contains(achados, c => c.Caminho == "Foo");
    }
}

public class VarredorResiduosCompostoTests
{
    private sealed class FonteFixa : Desinstalador.Core.Abstracoes.IFonteResiduos
    {
        private readonly IEnumerable<CandidatoResiduo> _itens;

        public FonteFixa(string nome, IEnumerable<CandidatoResiduo> itens)
        {
            Nome = nome;
            _itens = itens;
        }

        public string Nome { get; }

        public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento) => _itens;
    }

    private sealed class FonteQueFalha : Desinstalador.Core.Abstracoes.IFonteResiduos
    {
        public string Nome => "Quebrada";

        public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento)
            => throw new InvalidOperationException("falha simulada");
    }

    private static readonly ProgramaInstalado Foo = new() { Id = "foo", Nome = "Foo" };

    [Fact]
    public async Task Junta_os_resultados_de_todas_as_fontes()
    {
        var varredor = new VarredorResiduosComposto(
            new Desinstalador.Core.Abstracoes.IFonteResiduos[]
            {
                new FonteFixa("A", new[] { new CandidatoResiduo(TipoResiduo.Pasta, @"C:\A") }),
                new FonteFixa("B", new[] { new CandidatoResiduo(TipoResiduo.Atalho, @"C:\B.lnk") }),
            },
            OpcoesClassificacao.Padrao,
            NullLogger<VarredorResiduosComposto>.Instance);

        var lista = new List<CandidatoResiduo>();
        await foreach (var c in varredor.VarrerAsync(Foo))
        {
            lista.Add(c);
        }

        Assert.Equal(2, lista.Count);
    }

    [Fact]
    public async Task Uma_fonte_que_falha_nao_derruba_as_outras()
    {
        var varredor = new VarredorResiduosComposto(
            new Desinstalador.Core.Abstracoes.IFonteResiduos[]
            {
                new FonteQueFalha(),
                new FonteFixa("B", new[] { new CandidatoResiduo(TipoResiduo.Pasta, @"C:\B") }),
            },
            OpcoesClassificacao.Padrao,
            NullLogger<VarredorResiduosComposto>.Instance);

        var lista = new List<CandidatoResiduo>();
        await foreach (var c in varredor.VarrerAsync(Foo))
        {
            lista.Add(c);
        }

        Assert.Single(lista);
    }

    [Fact]
    public async Task Cancelamento_interrompe_a_varredura()
    {
        using var cts = new CancellationTokenSource();
        var infinita = Enumerable.Range(0, int.MaxValue).Select(i => new CandidatoResiduo(TipoResiduo.Pasta, @"C:\X" + i));
        var varredor = new VarredorResiduosComposto(
            new Desinstalador.Core.Abstracoes.IFonteResiduos[] { new FonteFixa("Infinita", infinita) },
            OpcoesClassificacao.Padrao,
            NullLogger<VarredorResiduosComposto>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in varredor.VarrerAsync(Foo, cts.Token))
            {
                cts.Cancel();
            }
        });
    }
}
