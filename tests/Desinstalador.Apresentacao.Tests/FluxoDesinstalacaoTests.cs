using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class FluxoDesinstalacaoTests
{
    private readonly ExecutorFalso _executor = new();
    private readonly VarredorFalso _varredor = new();
    private readonly ClassificadorFalso _classificador = new();
    private readonly BackupFalso _backup = new();
    private readonly RemovedorFalso _removedor = new();

    private FluxoDesinstalacaoViewModel Criar()
    {
        var vm = new FluxoDesinstalacaoViewModel(
            _executor, _varredor, _classificador,
            new ServicoLimpezaResiduos(_backup, _removedor), _backup,
            NullLogger<FluxoDesinstalacaoViewModel>.Instance);
        vm.Iniciar(Dados.Programa());
        return vm;
    }

    private void ComItens()
    {
        _classificador.Itens.Add(Dados.Item(@"C:\Users\x\AppData\Foo", NivelSeguranca.Seguro, padrao: true));
        _classificador.Itens.Add(Dados.Item(@"C:\ProgramData\Acme", NivelSeguranca.Avancado));
        _classificador.Itens.Add(Dados.Item(@"C:\Windows\System32\Foo", NivelSeguranca.Protegido, padrao: true));
        _classificador.Itens.Add(Dados.Item(@"C:\Users\x\Documents\Foo", NivelSeguranca.Moderado));
    }

    [Fact]
    public void Estado_inicial_e_confirmacao()
    {
        var vm = Criar();
        Assert.Equal(EtapaFluxo.Confirmacao, vm.Etapa);
        Assert.True(vm.DesinstalarCommand.CanExecute(null));
        Assert.False(vm.RemoverSelecionadosCommand.CanExecute(null));
    }

    [Fact]
    public async Task Sucesso_executa_oficial_varre_e_vai_para_revisao_agrupado_por_nivel()
    {
        ComItens();
        var vm = Criar();

        await vm.DesinstalarCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Revisao, vm.Etapa);
        Assert.Equal(1, _executor.Chamadas);
        Assert.Equal(
            new[] { NivelSeguranca.Seguro, NivelSeguranca.Moderado, NivelSeguranca.Avancado, NivelSeguranca.Protegido },
            vm.Grupos.Select(g => g.Nivel));
    }

    [Fact]
    public async Task So_o_recomendado_vem_marcado_e_protegido_nunca()
    {
        ComItens();
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);

        var marcados = vm.Grupos.SelectMany(g => g.Itens).Where(i => i.Selecionado).ToList();

        Assert.Single(marcados);
        Assert.Equal(NivelSeguranca.Seguro, marcados[0].Nivel);
        Assert.Equal(1, vm.TotalSelecionado);
    }

    [Fact]
    public async Task Selecionar_todos_no_grupo_protegido_nao_marca_nada()
    {
        ComItens();
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);

        vm.Grupos.Single(g => g.Nivel == NivelSeguranca.Protegido).DefinirTodos(true);

        Assert.All(vm.Grupos.Single(g => g.Nivel == NivelSeguranca.Protegido).Itens, i => Assert.False(i.Selecionado));
        Assert.Equal(1, vm.TotalSelecionado);
    }

    [Fact]
    public async Task Marcar_item_avancado_liga_o_aviso_e_atualiza_o_total()
    {
        ComItens();
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);
        Assert.False(vm.TemItensAvancadosSelecionados);

        vm.Grupos.Single(g => g.Nivel == NivelSeguranca.Avancado).Itens[0].Selecionado = true;

        Assert.True(vm.TemItensAvancadosSelecionados);
        Assert.Equal(2, vm.TotalSelecionado);
    }

    [Fact]
    public async Task Remover_envia_so_os_selecionados_cria_backup_e_conclui()
    {
        ComItens();
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);
        vm.Grupos.Single(g => g.Nivel == NivelSeguranca.Moderado).Itens[0].Selecionado = true;

        await vm.RemoverSelecionadosCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Concluido, vm.Etapa);
        Assert.Equal(2, _removedor.Removidos.Count);
        Assert.DoesNotContain(_removedor.Removidos, i => i.Nivel == NivelSeguranca.Protegido);
        Assert.NotNull(_backup.Salvos);
        Assert.True(vm.PodeDesfazer);
    }

    [Fact]
    public async Task Falha_de_backup_volta_a_revisao_e_nada_e_removido()
    {
        ComItens();
        _backup.FalharCriar = new IOException("disco cheio");
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);

        await vm.RemoverSelecionadosCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Revisao, vm.Etapa);
        Assert.Empty(_removedor.Removidos);
        Assert.Contains("disco cheio", vm.Mensagem);
        Assert.False(vm.PodeDesfazer);
    }

    [Fact]
    public async Task Desfazer_restaura_o_ponto_e_marca_como_desfeito()
    {
        ComItens();
        _backup.Restauracao = new ResultadoRestauracao(1, Array.Empty<string>());
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);
        await vm.RemoverSelecionadosCommand.ExecuteAsync(null);

        await vm.DesfazerCommand.ExecuteAsync(null);

        Assert.Equal(1, _backup.Restauracoes);
        Assert.True(vm.Desfeito);
        Assert.False(vm.PodeDesfazer);
    }

    [Fact]
    public async Task Restauracao_parcial_nao_marca_desfeito_e_lista_falhas()
    {
        ComItens();
        _backup.Restauracao = new ResultadoRestauracao(0, new[] { "x.txt: em uso" });
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);
        await vm.RemoverSelecionadosCommand.ExecuteAsync(null);

        await vm.DesfazerCommand.ExecuteAsync(null);

        Assert.False(vm.Desfeito);
        Assert.Contains("x.txt: em uso", vm.Falhas);
        Assert.True(vm.PodeDesfazer);   // pode tentar de novo
    }

    [Fact]
    public async Task Desinstalador_oficial_com_falha_para_em_Falha_e_permite_varrer_mesmo_assim()
    {
        ComItens();
        _executor.Resultado = new ResultadoDesinstalacao(false, 1603, "Erro fatal");
        var vm = Criar();

        await vm.DesinstalarCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Falha, vm.Etapa);
        Assert.Equal("Erro fatal", vm.Mensagem);
        Assert.Empty(vm.Grupos);

        await vm.SomenteVarrerCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Revisao, vm.Etapa);
        Assert.NotEmpty(vm.Grupos);
    }

    [Fact]
    public async Task Excecao_no_executor_vira_Falha_sem_derrubar_o_aplicativo()
    {
        _executor.Lancar = new InvalidOperationException("boom");
        var vm = Criar();

        await vm.DesinstalarCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Falha, vm.Etapa);
        Assert.Contains("boom", vm.Mensagem);
    }

    [Fact]
    public async Task Excecao_na_varredura_vira_Falha()
    {
        _varredor.Lancar = new IOException("acesso negado");
        var vm = Criar();

        await vm.SomenteVarrerCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Falha, vm.Etapa);
        Assert.Contains("acesso negado", vm.Mensagem);
    }

    [Fact]
    public async Task Sem_restos_vai_para_revisao_vazia_e_nao_permite_remover()
    {
        var vm = Criar();

        await vm.SomenteVarrerCommand.ExecuteAsync(null);

        Assert.Equal(EtapaFluxo.Revisao, vm.Etapa);
        Assert.Empty(vm.Grupos);
        Assert.False(vm.RemoverSelecionadosCommand.CanExecute(null));
    }

    [Fact]
    public async Task Selecionar_nenhum_e_recomendados_alternam_a_selecao()
    {
        ComItens();
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);

        vm.SelecionarNenhumCommand.Execute(null);
        Assert.Equal(0, vm.TotalSelecionado);
        Assert.False(vm.RemoverSelecionadosCommand.CanExecute(null));

        vm.SelecionarRecomendadosCommand.Execute(null);
        Assert.Equal(1, vm.TotalSelecionado);
        Assert.True(vm.RemoverSelecionadosCommand.CanExecute(null));
    }

    [Fact]
    public async Task Iniciar_de_novo_zera_o_estado_anterior()
    {
        ComItens();
        var vm = Criar();
        await vm.DesinstalarCommand.ExecuteAsync(null);

        vm.Iniciar(Dados.Programa("Outro"));

        Assert.Equal(EtapaFluxo.Confirmacao, vm.Etapa);
        Assert.Empty(vm.Grupos);
        Assert.Equal(0, vm.TotalSelecionado);
        Assert.Equal("Outro", vm.Programa!.Nome);
    }

    [Fact]
    public async Task Flags_de_painel_acompanham_a_etapa()
    {
        ComItens();
        var vm = Criar();
        Assert.True(vm.MostrarConfirmacao);
        Assert.False(vm.PodeRemover);

        await vm.DesinstalarCommand.ExecuteAsync(null);
        Assert.True(vm.MostrarRevisao);
        Assert.True(vm.PodeRemover);

        await vm.RemoverSelecionadosCommand.ExecuteAsync(null);
        Assert.True(vm.MostrarResultado);
        Assert.False(vm.MostrarRevisao);
        Assert.False(vm.PodeRemover);
    }
}
