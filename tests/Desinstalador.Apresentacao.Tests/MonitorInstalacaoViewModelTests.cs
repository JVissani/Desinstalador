using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Monitor;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class MonitorInstalacaoViewModelTests
{
    private sealed class CapturadorFalso : ICapturadorInstantaneo
    {
        public Queue<Instantaneo> Fotos { get; } = new();

        public Exception? Lancar { get; set; }

        public Task<Instantaneo> CapturarAsync(CancellationToken cancelamento = default)
            => Lancar is not null ? Task.FromException<Instantaneo>(Lancar) : Task.FromResult(Fotos.Dequeue());
    }

    private sealed class PerfisFalso : IRepositorioPerfis
    {
        public List<PerfilInstalacao> Salvos { get; } = new();

        public Task SalvarAsync(PerfilInstalacao perfil, CancellationToken cancelamento = default) { Salvos.Add(perfil); return Task.CompletedTask; }

        public Task<IReadOnlyList<PerfilInstalacao>> ListarAsync(CancellationToken cancelamento = default) => Task.FromResult<IReadOnlyList<PerfilInstalacao>>(Salvos);

        public Task<PerfilInstalacao?> BuscarPorProgramaAsync(string programaId, CancellationToken cancelamento = default) => Task.FromResult<PerfilInstalacao?>(null);

        public Task ExcluirAsync(Guid id, CancellationToken cancelamento = default) => Task.CompletedTask;
    }

    private readonly CapturadorFalso _capturador = new();
    private readonly PerfisFalso _perfis = new();

    private MonitorInstalacaoViewModel Criar() => new(_capturador, _perfis, NullLogger<MonitorInstalacaoViewModel>.Instance);

    private static Instantaneo Foto(params EntradaInstantaneo[] e)
    {
        var f = new Instantaneo();
        foreach (var x in e)
        {
            f.Adicionar(x);
        }

        return f;
    }

    private void Instalacao()
    {
        _capturador.Fotos.Enqueue(Foto());
        _capturador.Fotos.Enqueue(Foto(
            new EntradaInstantaneo(TipoResiduo.Pasta, @"C:\Program Files\Zeta"),
            new EntradaInstantaneo(TipoResiduo.Arquivo, @"C:\Program Files\Zeta\z.exe", "1|1"),
            new EntradaInstantaneo(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{ZETA}"),
            new EntradaInstantaneo(TipoResiduo.Arquivo, @"C:\Users\x\AppData\Local\Temp\setup.tmp", "1|1")));   // ruído
    }

    [Fact]
    public void Estado_inicial_so_permite_iniciar()
    {
        var vm = Criar();

        Assert.True(vm.MostrarInicio);
        Assert.True(vm.IniciarCommand.CanExecute(null));
        Assert.False(vm.FinalizarCommand.CanExecute(null));
        Assert.False(vm.SalvarCommand.CanExecute(null));
    }

    [Fact]
    public async Task Iniciar_tira_a_foto_e_espera_a_instalacao()
    {
        Instalacao();
        var vm = Criar();

        await vm.IniciarCommand.ExecuteAsync(null);

        Assert.Equal(EtapaMonitor.Aguardando, vm.Etapa);
        Assert.True(vm.FinalizarCommand.CanExecute(null));
    }

    [Fact]
    public async Task Finalizar_mostra_o_que_foi_criado_sem_ruido_e_sem_repetir_filhos()
    {
        Instalacao();
        var vm = Criar();
        await vm.IniciarCommand.ExecuteAsync(null);

        await vm.FinalizarCommand.ExecuteAsync(null);

        Assert.Equal(EtapaMonitor.Revisao, vm.Etapa);
        // A pasta cobre o z.exe; o setup.tmp é ruído; sobram a pasta e a chave Uninstall.
        Assert.Equal(2, vm.Itens.Count);
        Assert.All(vm.Itens, i => Assert.True(i.Selecionado));
    }

    [Fact]
    public async Task Salvar_exige_nome_e_grava_so_o_que_ficou_marcado()
    {
        Instalacao();
        var vm = Criar();
        await vm.IniciarCommand.ExecuteAsync(null);
        await vm.FinalizarCommand.ExecuteAsync(null);
        Assert.False(vm.SalvarCommand.CanExecute(null));

        vm.Nome = "Zeta Editor";
        vm.Itens.First(i => i.Tipo == TipoResiduo.ChaveRegistro).Selecionado = false;
        await vm.SalvarCommand.ExecuteAsync(null);

        var perfil = Assert.Single(_perfis.Salvos);
        Assert.Equal("Zeta Editor", perfil.Nome);
        Assert.Single(perfil.Itens);
        Assert.Equal(TipoResiduo.Pasta, perfil.Itens[0].Tipo);
        // Mesmo desmarcada, a chave Uninstall nova ainda serve para ligar o perfil ao programa.
        Assert.Equal("{ZETA}", perfil.ProgramaId);
        Assert.Equal(EtapaMonitor.Salvo, vm.Etapa);
    }

    [Fact]
    public async Task Nada_detectado_avisa_o_usuario()
    {
        _capturador.Fotos.Enqueue(Foto());
        _capturador.Fotos.Enqueue(Foto());
        var vm = Criar();
        await vm.IniciarCommand.ExecuteAsync(null);

        await vm.FinalizarCommand.ExecuteAsync(null);

        Assert.Empty(vm.Itens);
        Assert.Contains("Nada novo", vm.Mensagem);
    }

    [Fact]
    public async Task Falha_na_captura_vai_para_o_estado_de_falha_e_permite_tentar_de_novo()
    {
        _capturador.Lancar = new IOException("disco");
        var vm = Criar();

        await vm.IniciarCommand.ExecuteAsync(null);

        Assert.Equal(EtapaMonitor.Falha, vm.Etapa);
        Assert.Contains("disco", vm.Mensagem);
        Assert.True(vm.IniciarCommand.CanExecute(null));
    }

    [Fact]
    public async Task Cancelar_descarta_tudo_e_volta_ao_inicio()
    {
        Instalacao();
        var vm = Criar();
        await vm.IniciarCommand.ExecuteAsync(null);
        await vm.FinalizarCommand.ExecuteAsync(null);
        vm.Nome = "x";

        vm.CancelarCommand.Execute(null);

        Assert.Equal(EtapaMonitor.Inicio, vm.Etapa);
        Assert.Empty(vm.Itens);
        Assert.Equal(string.Empty, vm.Nome);
        Assert.Empty(_perfis.Salvos);
    }
}
