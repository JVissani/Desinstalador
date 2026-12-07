using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

/// <summary>Seleção, cabeçalho (contagem e tamanho) e textos das linhas da lista de programas.</summary>
public class ListaProgramasTests
{
    private sealed class ProvedorFalso(params ProgramaInstalado[] lista) : IProvedorProgramas
    {
        public Task<IReadOnlyList<ProgramaInstalado>> ListarAsync(CancellationToken cancelamento = default)
            => Task.FromResult<IReadOnlyList<ProgramaInstalado>>(lista);
    }

    private static ProgramaInstalado P(string nome, long? kb = null) => new() { Id = nome, Nome = nome, TamanhoEstimadoKb = kb };

    private static async Task<ProgramasViewModel> Carregar(params ProgramaInstalado[] programas)
    {
        var vm = new ProgramasViewModel(new ProvedorFalso(programas), NullLogger<ProgramasViewModel>.Instance);
        await vm.CarregarCommand.ExecuteAsync(null);
        return vm;
    }

    [Fact]
    public async Task Sem_selecao_os_botoes_ficam_desativados()
    {
        var vm = await Carregar(P("A"));
        var avisos = new List<string?>();
        vm.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        Assert.False(vm.TemSelecao);

        vm.ProgramaSelecionado = vm.Programas[0];
        Assert.True(vm.TemSelecao);
        Assert.Contains(nameof(ProgramasViewModel.TemSelecao), avisos);

        vm.ProgramaSelecionado = null;
        Assert.False(vm.TemSelecao);
    }

    [Fact]
    public async Task Resumo_mostra_quantidade_e_tamanho_total()
    {
        var vm = await Carregar(P("A", kb: 1024), P("B", kb: 512), P("C"));

        Assert.Equal("3 programas · 1,5 MB", vm.Resumo);
    }

    [Fact]
    public async Task Resumo_com_filtro_mostra_quantos_de_quantos()
    {
        var vm = await Carregar(P("Alfa", kb: 2048), P("Beta", kb: 1024));

        vm.Filtro = "alf";

        Assert.Equal("1 de 2 programas · 2 MB", vm.Resumo);
    }

    [Theory]
    [InlineData(0, "0 programas")]
    [InlineData(1, "1 programa")]
    [InlineData(2, "2 programas")]
    public void Resumo_sem_tamanho_mostra_so_a_quantidade(int quantidade, string esperado)
    {
        var lista = Enumerable.Range(0, quantidade).Select(i => P($"P{i}")).ToList();

        Assert.Equal(esperado, ProgramasViewModel.MontarResumo(lista, quantidade));
    }

    [Theory]
    [InlineData("Acme", "1.2", "Acme · 1.2")]
    [InlineData("Acme", null, "Acme")]
    [InlineData(null, "1.2", "1.2")]
    [InlineData("  ", " ", "")]
    [InlineData(null, null, "")]
    public void Editora_e_versao_sem_separador_solto(string? editora, string? versao, string esperado)
        => Assert.Equal(esperado, FormatoLista.EditoraVersao(editora, versao));

    [Fact]
    public void Tamanho_e_data_vazios_quando_faltam()
    {
        Assert.Equal(string.Empty, FormatoLista.Tamanho(null));
        Assert.Equal(string.Empty, FormatoLista.Tamanho(0));
        Assert.Equal("1,5 MB", FormatoLista.Tamanho(1536));
        Assert.Equal(string.Empty, FormatoLista.Data(null));
        Assert.Equal("05/03/2024", FormatoLista.Data(new DateOnly(2024, 3, 5)));
    }
}
