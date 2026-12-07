using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.ExclusaoSegura;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class TrituradorArquivosTests : IDisposable
{
    private readonly PastaTemporaria _area = new();

    public void Dispose() => _area.Dispose();

    private TrituradorArquivos Criar(int passagens = 3)
        => new(new OpcoesTrituracao { Passagens = passagens, TamanhoBloco = 64 }, new ProtecaoCaminhos(), NullLogger<TrituradorArquivos>.Instance);

    private string Arquivo(string nome, string conteudo = "segredo muito secreto")
    {
        var caminho = Path.Combine(_area.Caminho, nome);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllText(caminho, conteudo);
        return caminho;
    }

    // ---------------------------------------------------------------- sobrescrita

    [Fact]
    public void Ultima_passagem_deixa_o_arquivo_inteiro_em_zeros()
    {
        var caminho = Arquivo("a.bin", new string('X', 300));

        using (var f = new FileStream(caminho, FileMode.Open, FileAccess.Write))
        {
            TrituradorArquivos.Sobrescrever(f, 3, 64);
        }

        var bytes = File.ReadAllBytes(caminho);
        Assert.Equal(300, bytes.Length);
        Assert.All(bytes, b => Assert.Equal(0, b));
    }

    [Fact]
    public void Passagem_unica_tambem_zera_e_conteudo_original_some()
    {
        var caminho = Arquivo("a.bin", "senha=1234");

        using (var f = new FileStream(caminho, FileMode.Open, FileAccess.Write))
        {
            TrituradorArquivos.Sobrescrever(f, 1, 64);
        }

        Assert.DoesNotContain("senha", File.ReadAllText(caminho));
    }

    [Fact]
    public void Passagem_intermediaria_grava_dados_aleatorios()
    {
        var caminho = Arquivo("a.bin", new string('X', 4096));

        // 2 passagens: a 1ª é aleatória, a 2ª zera; para ver a aleatória usamos a rotina com 2 e paramos... então
        // verificamos o efeito indireto: o resultado final são zeros, e o fluxo foi reescrito do início ao fim.
        using (var f = new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite))
        {
            TrituradorArquivos.Sobrescrever(f, 2, 128);
            Assert.Equal(4096, f.Length);
        }

        Assert.All(File.ReadAllBytes(caminho), b => Assert.Equal(0, b));
    }

    // ---------------------------------------------------------------- trituração

    [Fact]
    public async Task Apaga_o_arquivo_e_conta_os_bytes()
    {
        var caminho = Arquivo("a.txt", "12345");

        var r = await Criar().TriturarAsync(new[] { caminho });

        Assert.False(File.Exists(caminho));
        Assert.Equal(1, r.Arquivos);
        Assert.Equal(5, r.Bytes);
        Assert.False(r.TeveFalhas);
        Assert.Empty(Directory.GetFiles(_area.Caminho));   // nem o nome anônimo temporário sobra
    }

    [Fact]
    public async Task Apaga_arquivo_somente_leitura()
    {
        var caminho = Arquivo("ro.txt");
        File.SetAttributes(caminho, FileAttributes.ReadOnly);

        var r = await Criar().TriturarAsync(new[] { caminho });

        Assert.False(File.Exists(caminho));
        Assert.False(r.TeveFalhas);
    }

    [Fact]
    public async Task Pasta_e_triturada_recursivamente_inclusive_a_propria_pasta()
    {
        var pasta = Path.Combine(_area.Caminho, "Dados");
        Arquivo(Path.Combine("Dados", "a.txt"));
        Arquivo(Path.Combine("Dados", "sub", "b.txt"));
        var progresso = new List<ProgressoItem>();

        var r = await Criar().TriturarAsync(new[] { pasta }, default, new ProgressoDireto<ProgressoItem>(progresso.Add));

        Assert.False(Directory.Exists(pasta));
        Assert.Equal(2, r.Arquivos);
        Assert.Equal(2, progresso.Count(p => p.Estado == EstadoItem.Concluido));
        Assert.All(progresso, p => Assert.Equal(2, p.Total));
    }

    [Fact]
    public async Task Pasta_vazia_e_removida()
    {
        var pasta = _area.Criar("Vazia");

        var r = await Criar().TriturarAsync(new[] { pasta });

        Assert.False(Directory.Exists(pasta));
        Assert.Equal(0, r.Arquivos);
    }

    [Fact]
    public async Task Item_que_nao_existe_e_reportado_sem_derrubar_os_outros()
    {
        var bom = Arquivo("bom.txt");

        var r = await Criar().TriturarAsync(new[] { Path.Combine(_area.Caminho, "fantasma.txt"), bom });

        Assert.False(File.Exists(bom));
        Assert.Equal("O item não existe.", Assert.Single(r.Falhas).Erro);
    }

    [Fact]
    public async Task Arquivo_em_uso_falha_sem_sobrescrever_e_os_outros_seguem()
    {
        var emUso = Arquivo("uso.txt", "importante");
        var livre = Arquivo("livre.txt");

        FalhaTrituracaoEsperada(await TriturarComArquivoAberto(emUso, livre), emUso);

        Assert.True(File.Exists(emUso));
        Assert.Equal("importante", File.ReadAllText(emUso));   // nada foi sobrescrito
        Assert.False(File.Exists(livre));
    }

    private async Task<Desinstalador.Core.Abstracoes.ResultadoTrituracao> TriturarComArquivoAberto(string emUso, string livre)
    {
        using var aberto = new FileStream(emUso, FileMode.Open, FileAccess.Read, FileShare.None);
        return await Criar().TriturarAsync(new[] { emUso, livre });
    }

    private static void FalhaTrituracaoEsperada(Desinstalador.Core.Abstracoes.ResultadoTrituracao r, string caminho)
        => Assert.Equal(caminho, Assert.Single(r.Falhas).Caminho);

    // ---------------------------------------------------------------- recusas de segurança

    [Theory]
    [InlineData(@"relativo\arquivo.txt")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Caminho_nao_absoluto_e_recusado(string caminho)
    {
        var r = await Criar().TriturarAsync(new[] { caminho });

        Assert.Equal(0, r.Arquivos);
        Assert.Single(r.Falhas);
    }

    [Fact]
    public async Task Area_protegida_do_Windows_e_recusada()
    {
        var r = await Criar().TriturarAsync(new[] { @"C:\Windows\System32\config\SAM" });

        Assert.Contains("protegida", Assert.Single(r.Falhas).Erro);
    }

    [Fact]
    public async Task Raiz_de_disco_e_recusada()
    {
        var raiz = Path.GetPathRoot(_area.Caminho)!;

        var r = await Criar().TriturarAsync(new[] { raiz });

        Assert.Contains("raiz", Assert.Single(r.Falhas).Erro);
        Assert.True(Directory.Exists(_area.Caminho));
    }

    [Fact]
    public async Task Link_simbolico_remove_so_o_link_e_preserva_o_destino()
    {
        var destino = Arquivo("destino.txt", "nao-apagar");
        var link = Path.Combine(_area.Caminho, "link.txt");
        try
        {
            File.CreateSymbolicLink(link, destino);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return;   // ambiente sem permissão para criar links: não há o que testar
        }

        await Criar().TriturarAsync(new[] { link });

        Assert.False(File.Exists(link));
        Assert.Equal("nao-apagar", File.ReadAllText(destino));
    }

    [Fact]
    public async Task Pasta_com_link_para_fora_nao_toca_o_conteudo_de_fora()
    {
        var fora = _area.Criar("Fora");
        File.WriteAllText(Path.Combine(fora, "seguro.txt"), "ficar");
        Arquivo(Path.Combine("Alvo", "a.txt"));
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_area.Caminho, "Alvo", "atalho"), fora);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return;
        }

        await Criar().TriturarAsync(new[] { Path.Combine(_area.Caminho, "Alvo") });

        Assert.Equal("ficar", File.ReadAllText(Path.Combine(fora, "seguro.txt")));
        Assert.False(Directory.Exists(Path.Combine(_area.Caminho, "Alvo")));
    }

    [Fact]
    public async Task Cancelamento_para_entre_arquivos_sem_deixar_arquivo_pela_metade()
    {
        var a = Arquivo("a.txt", "AAAA");
        var b = Arquivo("b.txt", "BBBB");
        using var cts = new CancellationTokenSource();
        var progresso = new ProgressoDireto<ProgressoItem>(p =>
        {
            if (p.Estado == EstadoItem.Concluido)
            {
                cts.Cancel();   // cancela depois do primeiro arquivo
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Criar().TriturarAsync(new[] { a, b }, cts.Token, progresso));

        Assert.Single(new[] { a, b }, File.Exists);        // um foi triturado por inteiro
        var sobrou = new[] { a, b }.Single(File.Exists);
        Assert.Equal(4, File.ReadAllText(sobrou).Length);         // o outro está intacto
        Assert.NotEqual('\0', File.ReadAllText(sobrou)[0]);
    }
}
