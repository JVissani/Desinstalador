using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Inicializacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class InicializacaoViewModelTests
{
    private sealed class GerenciadorFalso : IGerenciadorInicializacao
    {
        public List<EntradaInicializacao> Entradas { get; } = new();

        public Exception? FalharAoAlterar { get; set; }

        public List<(string Id, bool Valor)> Alteracoes { get; } = new();

        public IReadOnlyList<EntradaInicializacao> Listar() => Entradas.ToList();

        public void DefinirHabilitada(EntradaInicializacao entrada, bool habilitada)
        {
            if (FalharAoAlterar is not null)
            {
                throw FalharAoAlterar;
            }

            Alteracoes.Add((entrada.Id, habilitada));
            var i = Entradas.FindIndex(e => e.Id == entrada.Id);
            Entradas[i] = Entradas[i] with { Habilitada = habilitada };
        }

        public ItemResidual ParaItemResidual(EntradaInicializacao entrada)
            => new(entrada.TipoItem, entrada.CaminhoItem, NivelSeguranca.Moderado, 50, new[] { "m" }, false);
    }

    private readonly GerenciadorFalso _gerenciador = new();
    private readonly BackupFalso _backup = new();
    private readonly RemovedorFalso _removedor = new();

    private InicializacaoViewModel Criar()
        => new(_gerenciador, new ServicoLimpezaResiduos(_backup, _removedor), NullLogger<InicializacaoViewModel>.Instance);

    private static EntradaInicializacao Entrada(string nome, bool habilitada = true, bool protegida = false)
        => new($"RegistroUsuario|{nome}", nome, $@"C:\{nome}\{nome}.exe", OrigemInicializacao.RegistroUsuario,
            TipoResiduo.ValorRegistro, $@"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run\{nome}", habilitada, protegida);

    [Fact]
    public async Task Carregar_lista_as_entradas()
    {
        _gerenciador.Entradas.Add(Entrada("Zeta"));
        _gerenciador.Entradas.Add(Entrada("Beta", habilitada: false));
        var vm = Criar();

        await vm.CarregarCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.Itens.Count);
        Assert.False(vm.Itens.Single(i => i.Nome == "Beta").Habilitada);
        Assert.Equal(string.Empty, vm.Mensagem);
    }

    [Fact]
    public async Task Lista_vazia_mostra_mensagem()
    {
        var vm = Criar();

        await vm.CarregarCommand.ExecuteAsync(null);

        Assert.Contains("Nenhum", vm.Mensagem);
    }

    [Fact]
    public async Task Desativar_chama_o_gerenciador_e_atualiza_a_linha()
    {
        _gerenciador.Entradas.Add(Entrada("Zeta"));
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        await vm.DefinirHabilitadaAsync(vm.Itens[0], false);

        Assert.Equal(("RegistroUsuario|Zeta", false), Assert.Single(_gerenciador.Alteracoes));
        Assert.False(vm.Itens[0].Habilitada);
        Assert.Contains("não vai mais iniciar", vm.Mensagem);
    }

    [Fact]
    public async Task Pedir_o_estado_que_ja_existe_nao_faz_nada()
    {
        _gerenciador.Entradas.Add(Entrada("Zeta"));
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        await vm.DefinirHabilitadaAsync(vm.Itens[0], true);

        Assert.Empty(_gerenciador.Alteracoes);
    }

    [Fact]
    public async Task Falha_ao_alterar_recarrega_o_estado_real_e_explica()
    {
        _gerenciador.Entradas.Add(Entrada("Zeta"));
        _gerenciador.FalharAoAlterar = new UnauthorizedAccessException("sem administrador");
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        await vm.DefinirHabilitadaAsync(vm.Itens[0], false);

        Assert.True(vm.Itens[0].Habilitada);   // continua como no sistema
        Assert.Contains("sem administrador", vm.Mensagem);
    }

    [Fact]
    public async Task Remover_passa_pelo_backup_e_recarrega()
    {
        var zeta = Entrada("Zeta");
        _gerenciador.Entradas.Add(zeta);
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        await vm.RemoverCommand.ExecuteAsync(vm.Itens[0]);

        Assert.Equal(zeta.CaminhoItem, Assert.Single(_backup.Salvos!).Caminho);
        Assert.Equal(zeta.CaminhoItem, Assert.Single(_removedor.Removidos).Caminho);
        Assert.Contains("foi removido", vm.Mensagem);
    }

    [Fact]
    public async Task Entrada_protegida_nunca_e_removida()
    {
        _gerenciador.Entradas.Add(Entrada("SecurityHealth", protegida: true));
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        await vm.RemoverCommand.ExecuteAsync(vm.Itens[0]);

        Assert.Empty(_removedor.Removidos);
        Assert.Null(_backup.Salvos);
        Assert.False(vm.Itens[0].PodeAlterar);
    }

    [Fact]
    public async Task Backup_que_falha_nao_remove_nada()
    {
        _gerenciador.Entradas.Add(Entrada("Zeta"));
        _backup.FalharCriar = new IOException("disco cheio");
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        await vm.RemoverCommand.ExecuteAsync(vm.Itens[0]);

        Assert.Empty(_removedor.Removidos);
        Assert.Contains("backup falhou", vm.Mensagem);
    }
}
