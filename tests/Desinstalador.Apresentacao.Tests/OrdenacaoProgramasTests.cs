using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class OrdenacaoProgramasTests
{
    private sealed class ProvedorFalso : IProvedorProgramas
    {
        public List<ProgramaInstalado> Lista { get; } = new();

        public Task<IReadOnlyList<ProgramaInstalado>> ListarAsync(CancellationToken cancelamento = default)
            => Task.FromResult<IReadOnlyList<ProgramaInstalado>>(Lista);
    }

    private readonly ProvedorFalso _provedor = new();

    private static ProgramaInstalado P(string nome, string? editora = null, string? versao = null, long? kb = null, DateOnly? data = null)
        => new() { Id = nome, Nome = nome, Editora = editora, Versao = versao, TamanhoEstimadoKb = kb, DataInstalacao = data };

    private async Task<ProgramasViewModel> Carregar(params ProgramaInstalado[] programas)
    {
        _provedor.Lista.AddRange(programas);
        var vm = new ProgramasViewModel(_provedor, NullLogger<ProgramasViewModel>.Instance);
        await vm.CarregarCommand.ExecuteAsync(null);
        return vm;
    }

    private static string[] Nomes(ProgramasViewModel vm) => vm.Programas.Select(p => p.Nome).ToArray();

    [Fact]
    public async Task Padrao_e_por_nome_crescente_sem_diferenciar_maiusculas()
    {
        var vm = await Carregar(P("beta"), P("Alfa"), P("Zeta"));

        Assert.Equal(new[] { "Alfa", "beta", "Zeta" }, Nomes(vm));
    }

    [Fact]
    public async Task Clicar_na_mesma_coluna_inverte_o_sentido()
    {
        var vm = await Carregar(P("A"), P("B"), P("C"));

        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Nome);

        Assert.Equal(new[] { "C", "B", "A" }, Nomes(vm));
        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Nome);
        Assert.Equal(new[] { "A", "B", "C" }, Nomes(vm));
    }

    [Fact]
    public async Task Trocar_de_coluna_volta_a_ser_crescente()
    {
        var vm = await Carregar(P("A", kb: 30), P("B", kb: 10), P("C", kb: 20));
        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Nome);   // agora decrescente

        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Tamanho);

        Assert.False(vm.Decrescente);
        Assert.Equal(new[] { "B", "C", "A" }, Nomes(vm));
    }

    [Fact]
    public async Task Itens_sem_o_dado_ficam_no_fim_nos_dois_sentidos()
    {
        var vm = await Carregar(P("SemTamanho"), P("Grande", kb: 900), P("Pequeno", kb: 10));
        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Tamanho);
        Assert.Equal(new[] { "Pequeno", "Grande", "SemTamanho" }, Nomes(vm));

        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Tamanho);   // decrescente

        Assert.Equal(new[] { "Grande", "Pequeno", "SemTamanho" }, Nomes(vm));
    }

    [Fact]
    public async Task Versao_e_comparada_como_numero_e_nao_como_texto()
    {
        var vm = await Carregar(P("V110", versao: "1.10.0"), P("V19", versao: "1.9.0"), P("V2", versao: "2.0"));

        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Versao);

        Assert.Equal(new[] { "V19", "V110", "V2" }, Nomes(vm));
    }

    [Fact]
    public async Task Ordena_por_data_de_instalacao()
    {
        var vm = await Carregar(P("Novo", data: new DateOnly(2026, 5, 1)), P("Velho", data: new DateOnly(2020, 1, 1)));

        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.DataInstalacao);

        Assert.Equal(new[] { "Velho", "Novo" }, Nomes(vm));
    }

    [Fact]
    public async Task Empate_e_desfeito_pelo_nome_sempre_crescente()
    {
        var vm = await Carregar(P("B", editora: "Acme"), P("A", editora: "Acme"), P("C", editora: "Zed"));
        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Editora);
        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Editora);   // decrescente

        Assert.Equal(new[] { "C", "A", "B" }, Nomes(vm));
    }

    [Fact]
    public async Task Filtro_continua_valendo_junto_com_a_ordenacao()
    {
        var vm = await Carregar(P("Foo Pro"), P("Bar"), P("Foo"));

        vm.Filtro = "foo";
        vm.OrdenarPorCommand.Execute(CriterioOrdenacao.Nome);

        Assert.Equal(new[] { "Foo Pro", "Foo" }, Nomes(vm));
    }

    [Theory]
    [InlineData("1.2.3", 1, 2, 3, 0)]
    [InlineData("2b", 2, 0, 0, 0)]
    [InlineData("10", 10, 0, 0, 0)]
    public void Chave_de_versao_le_so_os_digitos_iniciais(string texto, int a, int b, int c, int d)
        => Assert.Equal((a, b, c, d), ProgramasViewModel.ChaveVersao(texto));

    [Fact]
    public void Versao_vazia_nao_tem_chave()
        => Assert.Null(ProgramasViewModel.ChaveVersao("  "));
}
