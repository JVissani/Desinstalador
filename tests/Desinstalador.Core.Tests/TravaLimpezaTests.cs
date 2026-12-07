using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Desinstalacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Tests;

/// <summary>Trava "restos só depois da desinstalação oficial": verificador (relê o registro) e defesa no serviço de limpeza.</summary>
public class TravaLimpezaTests
{
    private const string Chave = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Foo";

    private sealed class ProgramasFalsos : IProvedorProgramas
    {
        public List<ProgramaInstalado> Lista { get; } = new();

        public Task<IReadOnlyList<ProgramaInstalado>> ListarAsync(CancellationToken cancelamento = default)
            => Task.FromResult<IReadOnlyList<ProgramaInstalado>>(Lista);
    }

    private sealed class VerificadorFixo : IVerificadorInstalacao
    {
        public SituacaoInstalacao Situacao { get; set; }

        public Task<SituacaoInstalacao> VerificarAsync(ProgramaInstalado programa, CancellationToken cancelamento = default)
            => Task.FromResult(Situacao);
    }

    private sealed class BackupContador : IServicoBackup
    {
        public int Criados { get; private set; }

        public Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
        {
            Criados++;
            return Task.FromResult(new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, descricao, "/b"));
        }

        public Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
            => Task.FromResult(new ResultadoRestauracao(0, Array.Empty<string>()));

        public Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default)
            => Task.FromResult<IReadOnlyList<PontoRestauracao>>(Array.Empty<PontoRestauracao>());

        public Task ExcluirAsync(PontoRestauracao ponto, CancellationToken cancelamento = default) => Task.CompletedTask;
    }

    private sealed class RemovedorContador : IRemovedorResiduos
    {
        public int Removidos { get; private set; }

        public bool Suporta(TipoResiduo tipo) => true;

        public Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
        {
            Removidos += itens.Count;
            return Task.FromResult(new ResultadoRemocao(itens.Count, Array.Empty<FalhaRemocao>()));
        }
    }

    private static ProgramaInstalado Foo(string? comando = "\"C:\\Program Files\\Foo\\uninstall.exe\"", string? silencioso = null)
        => new() { Id = Chave, Nome = "Foo", ChaveRegistro = Chave, ComandoDesinstalacao = comando, ComandoDesinstalacaoSilenciosa = silencioso };

    private static ItemResidual[] Itens() => new[]
    {
        new ItemResidual(TipoResiduo.Pasta, @"C:\Program Files\Foo", NivelSeguranca.Seguro, 90, new[] { "pasta de instalação" }, true),
        new ItemResidual(TipoResiduo.ChaveRegistro, Chave, NivelSeguranca.Seguro, 90, new[] { "chave Uninstall" }, true),
    };

    // ---------- Verificador ----------

    [Fact]
    public async Task Chave_sumiu_do_registro_e_nao_instalado()
    {
        var programas = new ProgramasFalsos();
        var situacao = await new VerificadorInstalacao(programas, _ => true).VerificarAsync(Foo());

        Assert.Equal(SituacaoInstalacao.NaoInstalado, situacao);
    }

    [Fact]
    public async Task Chave_presente_com_desinstalador_existente_e_instalado()
    {
        var programas = new ProgramasFalsos();
        programas.Lista.Add(Foo());

        var situacao = await new VerificadorInstalacao(programas, _ => true).VerificarAsync(Foo());

        Assert.Equal(SituacaoInstalacao.Instalado, situacao);
    }

    [Fact]
    public async Task Usa_os_dados_relidos_e_nao_os_da_lista_em_memoria()
    {
        // A lista em memória ainda tem o comando; o registro relido mostra a entrada órfã (comando vazio).
        var programas = new ProgramasFalsos();
        programas.Lista.Add(Foo(comando: null));

        var situacao = await new VerificadorInstalacao(programas, _ => true).VerificarAsync(Foo());

        Assert.Equal(SituacaoInstalacao.InstaladoSemDesinstalador, situacao);
    }

    [Fact]
    public async Task Executavel_do_desinstalador_ausente_e_entrada_orfa()
    {
        var programas = new ProgramasFalsos();
        programas.Lista.Add(Foo());

        var situacao = await new VerificadorInstalacao(programas, _ => false).VerificarAsync(Foo());

        Assert.Equal(SituacaoInstalacao.InstaladoSemDesinstalador, situacao);
    }

    [Fact]
    public async Task Msiexec_nao_e_conferido_no_disco_e_conta_como_instalado()
    {
        var programas = new ProgramasFalsos();
        programas.Lista.Add(Foo(comando: "MsiExec.exe /I{12345678-1234-1234-1234-123456789012}"));

        var situacao = await new VerificadorInstalacao(programas, _ => false).VerificarAsync(Foo());

        Assert.Equal(SituacaoInstalacao.Instalado, situacao);
    }

    [Fact]
    public async Task Comando_recusado_por_seguranca_nao_vira_orfao()
    {
        var programas = new ProgramasFalsos();
        programas.Lista.Add(Foo(comando: "uninstall.bat"));

        var situacao = await new VerificadorInstalacao(programas, _ => false).VerificarAsync(Foo());

        Assert.Equal(SituacaoInstalacao.Instalado, situacao);
    }

    // ---------- Defesa no serviço de limpeza ----------

    private static (ServicoLimpezaResiduos Servico, BackupContador Backup, RemovedorContador Removedor) Servico(SituacaoInstalacao situacao)
    {
        var backup = new BackupContador();
        var removedor = new RemovedorContador();
        return (new ServicoLimpezaResiduos(backup, removedor, new VerificadorFixo { Situacao = situacao }), backup, removedor);
    }

    [Fact]
    public async Task Programa_instalado_recusa_sem_backup_e_sem_remover()
    {
        var (servico, backup, removedor) = Servico(SituacaoInstalacao.Instalado);

        var r = await servico.LimparRestosDoProgramaAsync(Foo(), "x", Itens(), permitirEntradaOrfa: true);

        Assert.True(r.Bloqueada);
        Assert.Equal(ServicoLimpezaResiduos.MensagemAindaInstalado, r.MotivoBloqueio);
        Assert.Equal(0, backup.Criados);
        Assert.Equal(0, removedor.Removidos);
        Assert.Null(r.PontoRestauracao);
    }

    [Fact]
    public async Task Programa_fora_do_registro_limpa_normalmente()
    {
        var (servico, backup, removedor) = Servico(SituacaoInstalacao.NaoInstalado);

        var r = await servico.LimparRestosDoProgramaAsync(Foo(), "x", Itens(), permitirEntradaOrfa: false);

        Assert.False(r.Bloqueada);
        Assert.Equal(1, backup.Criados);
        Assert.Equal(2, removedor.Removidos);
    }

    [Fact]
    public async Task Entrada_orfa_so_limpa_com_permissao_explicita()
    {
        var (servico, _, removedor) = Servico(SituacaoInstalacao.InstaladoSemDesinstalador);

        var sem = await servico.LimparRestosDoProgramaAsync(Foo(), "x", Itens(), permitirEntradaOrfa: false);
        Assert.True(sem.Bloqueada);
        Assert.Equal(0, removedor.Removidos);

        var com = await servico.LimparRestosDoProgramaAsync(Foo(), "x", Itens(), permitirEntradaOrfa: true);
        Assert.False(com.Bloqueada);
        Assert.Equal(2, removedor.Removidos);
    }

    [Fact]
    public async Task Sem_verificador_a_limpeza_de_programa_nao_acontece()
    {
        var servico = new ServicoLimpezaResiduos(new BackupContador(), new RemovedorContador());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servico.LimparRestosDoProgramaAsync(Foo(), "x", Itens(), permitirEntradaOrfa: true));
    }
}
