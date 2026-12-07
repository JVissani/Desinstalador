using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Extensoes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class ExtensoesViewModelTests
{
    private sealed class ProvedorFalso : IProvedorExtensoes
    {
        public List<ExtensaoNavegador> Lista { get; } = new();

        public Exception? Lancar { get; set; }

        public Task<IReadOnlyList<ExtensaoNavegador>> ListarAsync(CancellationToken cancelamento = default)
            => Lancar is not null ? Task.FromException<IReadOnlyList<ExtensaoNavegador>>(Lancar) : Task.FromResult<IReadOnlyList<ExtensaoNavegador>>(Lista);
    }

    private readonly ProvedorFalso _provedor = new();

    private static ExtensaoNavegador E(string nome, RiscoExtensao risco, bool ativa = true, Navegador nav = Navegador.Chrome)
        => new(nav, "Default", nome, nome, "1.0", null, Array.Empty<string>(), ativa, risco);

    private ExtensoesViewModel Criar() => new(_provedor, NullLogger<ExtensoesViewModel>.Instance);

    [Fact]
    public async Task Lista_com_as_mais_arriscadas_primeiro_e_nome_como_desempate()
    {
        _provedor.Lista.Add(E("Beta", RiscoExtensao.Baixo));
        _provedor.Lista.Add(E("Zeta", RiscoExtensao.Alto));
        _provedor.Lista.Add(E("Alfa", RiscoExtensao.Alto));
        var vm = Criar();

        await vm.CarregarCommand.ExecuteAsync(null);

        Assert.Equal(new[] { "Alfa", "Zeta", "Beta" }, vm.Itens.Select(i => i.Nome));
        Assert.Contains("3 extensão", vm.Mensagem);
    }

    [Fact]
    public async Task Filtro_de_arriscadas_esconde_as_de_risco_baixo()
    {
        _provedor.Lista.Add(E("Calma", RiscoExtensao.Baixo));
        _provedor.Lista.Add(E("Media", RiscoExtensao.Medio));
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        vm.SomenteArriscadas = true;

        Assert.Equal("Media", Assert.Single(vm.Itens).Nome);
    }

    [Fact]
    public async Task Sem_extensoes_avisa()
    {
        var vm = Criar();

        await vm.CarregarCommand.ExecuteAsync(null);

        Assert.Contains("Nenhuma extensão encontrada", vm.Mensagem);
    }

    [Fact]
    public async Task Erro_ao_listar_vira_mensagem()
    {
        _provedor.Lancar = new IOException("sem acesso");
        var vm = Criar();

        await vm.CarregarCommand.ExecuteAsync(null);

        Assert.Contains("sem acesso", vm.Mensagem);
        Assert.False(vm.EstaOcupado);
    }

    [Fact]
    public void Detalhe_mostra_navegador_perfil_versao_e_desativada()
    {
        var item = new ItemExtensaoViewModel(E("X", RiscoExtensao.Baixo, ativa: false, nav: Navegador.Edge));

        Assert.Equal("Microsoft Edge · perfil Default · v1.0 · desativada", item.Detalhe);
    }

    [Theory]
    [InlineData(Navegador.Chrome, "chrome.exe", "chrome://extensions")]
    [InlineData(Navegador.Edge, "msedge.exe", "edge://extensions")]
    [InlineData(Navegador.Brave, "brave.exe", "brave://extensions")]
    [InlineData(Navegador.Firefox, "firefox.exe", "about:addons")]
    public void Atalho_para_a_pagina_de_extensoes_de_cada_navegador(Navegador nav, string exe, string url)
    {
        Assert.Equal(exe, GerenciamentoNavegador.Executavel(nav));
        Assert.Equal(url, GerenciamentoNavegador.PaginaDeExtensoes(nav));
    }
}
