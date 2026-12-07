using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Tests;

public class ProtecaoCaminhosTests
{
    private static readonly ProtecaoCaminhos Protecao = new();

    [Theory]
    // Áreas críticas e raízes
    [InlineData(@"C:\Windows")]
    [InlineData(@"C:\Windows\System32\drivers\etc")]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"HKLM")]
    [InlineData(@"HKLM\SOFTWARE")]
    [InlineData(@"HKLM\SYSTEM\CurrentControlSet")]
    // Formas que tentam CONTORNAR a comparação de texto
    [InlineData(@"C:\Program Files\Foo\..\..\Windows")]   // sobe de pasta
    [InlineData(@"C:\PROGRA~1\Foo")]                       // nome curto 8.3
    [InlineData(@"C:\Windows.\System32")]                  // ponto no fim é ignorado pelo Windows
    [InlineData(@"C:\Windows \System32")]                  // espaço no fim idem
    [InlineData(@"\\?\C:\Windows")]                        // prefixo de dispositivo
    [InlineData(@"\\servidor\pasta\Foo")]                  // rede
    [InlineData(@"//servidor/pasta/Foo")]
    [InlineData(@"C:\Users\maria\AppData\Roaming\Foo\*")]  // curinga
    [InlineData(@"C:\Users\maria\arquivo.txt:fluxo")]      // fluxo alternativo NTFS
    [InlineData("")]
    [InlineData("   ")]
    public void Caminhos_perigosos_ou_ambiguos_sao_protegidos(string caminho)
        => Assert.True(Protecao.EhProtegido(caminho));

    [Theory]
    [InlineData(@"C:\Program Files\Foo")]
    [InlineData(@"C:\Users\maria\AppData\Roaming\Foo")]
    [InlineData(@"HKCU\SOFTWARE\Acme\Foo")]
    [InlineData(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{FOO}")]   // exceção legítima
    [InlineData(@"D:\Jogos\Foo")]
    public void Caminhos_normais_do_programa_nao_sao_protegidos(string caminho)
        => Assert.False(Protecao.EhProtegido(caminho));

    [Fact]
    public void Classificador_tambem_marca_caminhos_ambiguos_como_protegidos()
    {
        var foo = new ProgramaInstalado { Id = "foo", Nome = "Foo", LocalInstalacao = @"C:\Program Files\Foo" };

        var item = new ClassificadorResiduos().Classificar(
            new ContextoClassificacao(foo),
            new CandidatoResiduo(TipoResiduo.Pasta, @"C:\Program Files\Foo\..\..\Windows"));

        Assert.NotNull(item);
        Assert.Equal(NivelSeguranca.Protegido, item.Nivel);
    }
}

public class ServicoLimpezaResiduosTests
{
    private sealed class BackupFalso : IServicoBackup
    {
        public List<string> Eventos { get; }

        public BackupFalso(List<string> eventos) => Eventos = eventos;

        public Exception? FalharCom { get; set; }

        public IReadOnlyCollection<ItemResidual>? Recebidos { get; private set; }

        public Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default)
            => Task.FromResult<IReadOnlyList<PontoRestauracao>>(Array.Empty<PontoRestauracao>());

        public Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
        {
            Eventos.Add("backup");
            Recebidos = itens;
            if (FalharCom is not null)
            {
                throw FalharCom;
            }

            return Task.FromResult(new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, descricao, "/backup"));
        }

        public Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
            => Task.FromResult(new ResultadoRestauracao(0, Array.Empty<string>()));

        public Task ExcluirAsync(PontoRestauracao ponto, CancellationToken cancelamento = default) => Task.CompletedTask;
    }

    private sealed class RemovedorFalso : IRemovedorResiduos
    {
        private readonly List<string> _eventos;

        public RemovedorFalso(List<string> eventos) => _eventos = eventos;

        public IReadOnlyCollection<ItemResidual>? Recebidos { get; private set; }

        public bool Suporta(TipoResiduo tipo) => tipo != TipoResiduo.Servico;

        public Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
        {
            _eventos.Add("remocao");
            Recebidos = itens;
            return Task.FromResult(new ResultadoRemocao(itens.Count, Array.Empty<FalhaRemocao>()));
        }
    }

    private static ItemResidual Item(TipoResiduo tipo, string caminho, NivelSeguranca nivel = NivelSeguranca.Seguro)
        => new(tipo, caminho, nivel, 90, new[] { "teste" }, nivel == NivelSeguranca.Seguro);

    private static (ServicoLimpezaResiduos Servico, BackupFalso Backup, RemovedorFalso Removedor, List<string> Eventos) Criar()
    {
        var eventos = new List<string>();
        var backup = new BackupFalso(eventos);
        var removedor = new RemovedorFalso(eventos);
        return (new ServicoLimpezaResiduos(backup, removedor), backup, removedor, eventos);
    }

    [Fact]
    public async Task O_backup_acontece_antes_da_remocao()
    {
        var (servico, _, _, eventos) = Criar();

        var resultado = await servico.LimparAsync("Foo", new[] { Item(TipoResiduo.Pasta, @"C:\Foo") });

        Assert.Equal(new[] { "backup", "remocao" }, eventos);
        Assert.NotNull(resultado.PontoRestauracao);
        Assert.Equal(1, resultado.Remocao.Removidos);
        Assert.False(resultado.BackupFalhou);
    }

    [Fact]
    public async Task Se_o_backup_falha_nada_e_removido()
    {
        var (servico, backup, removedor, eventos) = Criar();
        backup.FalharCom = new IOException("disco cheio");

        var resultado = await servico.LimparAsync("Foo", new[] { Item(TipoResiduo.Pasta, @"C:\Foo") });

        Assert.True(resultado.BackupFalhou);
        Assert.Contains("disco cheio", resultado.ErroBackup);
        Assert.Contains("nada foi removido", resultado.ErroBackup);
        Assert.Null(removedor.Recebidos);
        Assert.Equal(new[] { "backup" }, eventos);
        Assert.Null(resultado.PontoRestauracao);
    }

    [Fact]
    public async Task Itens_protegidos_e_nao_suportados_nao_vao_ao_backup_nem_a_remocao_e_aparecem_como_falha()
    {
        var (servico, backup, removedor, _) = Criar();
        var itens = new[]
        {
            Item(TipoResiduo.Pasta, @"C:\Foo"),
            Item(TipoResiduo.Pasta, @"C:\Windows\Foo", NivelSeguranca.Protegido),
            Item(TipoResiduo.Servico, "FooSvc"),
        };

        var resultado = await servico.LimparAsync("Foo", itens);

        Assert.Single(backup.Recebidos!);
        Assert.Single(removedor.Recebidos!);
        Assert.Equal(1, resultado.Remocao.Removidos);
        Assert.Equal(2, resultado.Remocao.Falhas.Count);
        Assert.Contains(resultado.Remocao.Falhas, f => f.Item.Caminho == @"C:\Windows\Foo" && f.Erro.Contains("protegido"));
        Assert.Contains(resultado.Remocao.Falhas, f => f.Item.Caminho == "FooSvc" && f.Erro.Contains("não é suportada"));
    }

    [Fact]
    public async Task Sem_itens_removiveis_nao_cria_backup()
    {
        var (servico, _, _, eventos) = Criar();

        var resultado = await servico.LimparAsync("Foo", new[] { Item(TipoResiduo.Pasta, @"C:\Windows", NivelSeguranca.Protegido) });

        Assert.Empty(eventos);
        Assert.Null(resultado.PontoRestauracao);
        Assert.Single(resultado.Remocao.Falhas);
    }

    [Fact]
    public async Task Itens_duplicados_sao_processados_uma_vez()
    {
        var (servico, backup, _, _) = Criar();

        await servico.LimparAsync("Foo", new[] { Item(TipoResiduo.Pasta, @"C:\Foo"), Item(TipoResiduo.Pasta, @"c:\foo") });

        Assert.Single(backup.Recebidos!);
    }

    [Fact]
    public async Task Cancelamento_durante_o_backup_propaga_e_nao_remove()
    {
        var (servico, backup, removedor, _) = Criar();
        backup.FalharCom = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => servico.LimparAsync("Foo", new[] { Item(TipoResiduo.Pasta, @"C:\Foo") }));

        Assert.Null(removedor.Recebidos);
    }
}
