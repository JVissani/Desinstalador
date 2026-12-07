using Desinstalador.Core.Extensoes;
using Desinstalador.Infrastructure.Windows.Extensoes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class ExtensoesNavegadorTests : IDisposable
{
    private readonly PastaTemporaria _area = new();

    public void Dispose() => _area.Dispose();

    private LeitorExtensoesNavegador Criar(string? firefox = null)
        => new(new OpcoesExtensoes
        {
            RaizesChromium = new[] { (Navegador.Chrome, Path.Combine(_area.Caminho, "Chrome")), (Navegador.Edge, Path.Combine(_area.Caminho, "Edge")) },
            PastaPerfisFirefox = firefox,
        }, NullLogger<LeitorExtensoesNavegador>.Instance);

    private void Escrever(string caminhoRelativo, string conteudo)
    {
        var caminho = Path.Combine(_area.Caminho, caminhoRelativo);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllText(caminho, conteudo);
    }

    private void ExtensaoChrome(string navegador, string perfil, string id, string versao, string manifesto)
        => Escrever(Path.Combine(navegador, perfil, "Extensions", id, versao, "manifest.json"), manifesto);

    [Fact]
    public async Task Le_nome_versao_e_permissoes_de_uma_extensao_do_Chrome()
    {
        ExtensaoChrome("Chrome", "Default", "abcdefghijklmnopabcdefghijklmnop", "1.0_0",
            """{"name":"Bloqueador","version":"1.0","description":"Bloqueia","permissions":["storage","tabs"],"host_permissions":["<all_urls>"]}""");

        var e = Assert.Single(await Criar().ListarAsync());

        Assert.Equal(Navegador.Chrome, e.Navegador);
        Assert.Equal("Default", e.Perfil);
        Assert.Equal("Bloqueador", e.Nome);
        Assert.Equal("1.0", e.Versao);
        Assert.Contains("<all_urls>", e.Permissoes);
        Assert.Equal(RiscoExtensao.Alto, e.Risco);   // todos os sites + "tabs" (dado sensível)
    }

    [Fact]
    public async Task Extensao_sem_permissoes_amplas_e_risco_baixo()
    {
        ExtensaoChrome("Chrome", "Default", "id1", "1.0_0", """{"name":"X","permissions":["storage"]}""");

        Assert.Equal(RiscoExtensao.Baixo, Assert.Single(await Criar().ListarAsync()).Risco);
    }

    [Fact]
    public async Task Nome_traduzido_vem_do_arquivo_de_idiomas()
    {
        ExtensaoChrome("Chrome", "Default", "id1", "1.0_0", """{"name":"__MSG_appName__","default_locale":"pt_BR"}""");
        Escrever(Path.Combine("Chrome", "Default", "Extensions", "id1", "1.0_0", "_locales", "pt_BR", "messages.json"),
            """{"appName":{"message":"Meu Bloqueador"}}""");

        Assert.Equal("Meu Bloqueador", Assert.Single(await Criar().ListarAsync()).Nome);
    }

    [Fact]
    public async Task Sem_traducao_disponivel_usa_o_id_como_nome()
    {
        ExtensaoChrome("Chrome", "Default", "id1", "1.0_0", """{"name":"__MSG_appName__"}""");

        Assert.Equal("id1", Assert.Single(await Criar().ListarAsync()).Nome);
    }

    [Fact]
    public async Task Varias_versoes_usa_a_mais_nova_comparada_como_numero()
    {
        ExtensaoChrome("Chrome", "Default", "id1", "1.9_0", """{"name":"Velha","version":"1.9"}""");
        ExtensaoChrome("Chrome", "Default", "id1", "1.10_0", """{"name":"Nova","version":"1.10"}""");

        Assert.Equal("Nova", Assert.Single(await Criar().ListarAsync()).Nome);
    }

    [Fact]
    public async Task Le_todos_os_perfis_e_os_dois_navegadores()
    {
        ExtensaoChrome("Chrome", "Default", "a", "1_0", """{"name":"A"}""");
        ExtensaoChrome("Chrome", "Profile 1", "b", "1_0", """{"name":"B"}""");
        ExtensaoChrome("Edge", "Default", "c", "1_0", """{"name":"C"}""");

        var lista = await Criar().ListarAsync();

        Assert.Equal(3, lista.Count);
        Assert.Contains(lista, e => e.Nome == "B" && e.Perfil == "Profile 1");
        Assert.Contains(lista, e => e.Nome == "C" && e.Navegador == Navegador.Edge);
    }

    [Fact]
    public async Task Estado_desativado_vem_das_preferencias()
    {
        ExtensaoChrome("Chrome", "Default", "id1", "1_0", """{"name":"X"}""");
        ExtensaoChrome("Chrome", "Default", "id2", "1_0", """{"name":"Y"}""");
        Escrever(Path.Combine("Chrome", "Default", "Preferences"), """{"extensions":{"settings":{"id1":{"state":0},"id2":{"state":1}}}}""");

        var lista = await Criar().ListarAsync();

        Assert.False(lista.Single(e => e.Id == "id1").Habilitada);
        Assert.True(lista.Single(e => e.Id == "id2").Habilitada);
    }

    [Fact]
    public async Task Manifesto_corrompido_e_ignorado_sem_derrubar_as_outras()
    {
        ExtensaoChrome("Chrome", "Default", "ruim", "1_0", "{ isso nao e json");
        ExtensaoChrome("Chrome", "Default", "boa", "1_0", """{"name":"Boa"}""");

        Assert.Equal("Boa", Assert.Single(await Criar().ListarAsync()).Nome);
    }

    [Fact]
    public async Task Pasta_sem_Extensions_nao_e_perfil()
    {
        Directory.CreateDirectory(Path.Combine(_area.Caminho, "Chrome", "System Profile"));

        Assert.Empty(await Criar().ListarAsync());
    }

    [Fact]
    public async Task Navegador_nao_instalado_nao_gera_erro()
        => Assert.Empty(await Criar().ListarAsync());

    [Fact]
    public async Task Firefox_lista_so_extensoes_instaladas_pelo_usuario()
    {
        Escrever(Path.Combine("FF", "abc.default", "extensions.json"), """
            {"addons":[
              {"id":"uso@exemplo","type":"extension","location":"app-profile","version":"2.0","active":true,
               "defaultLocale":{"name":"Minha Extensão","description":"d"},
               "userPermissions":{"permissions":["cookies"],"origins":["<all_urls>"]}},
              {"id":"sistema@mozilla","type":"extension","location":"app-system-defaults","active":true,"defaultLocale":{"name":"Interna"}},
              {"id":"tema@x","type":"theme","location":"app-profile","active":true,"defaultLocale":{"name":"Tema"}},
              {"id":"off@x","type":"extension","location":"app-profile","active":false,"defaultLocale":{"name":"Desligada"}}
            ]}
            """);

        var lista = await Criar(Path.Combine(_area.Caminho, "FF")).ListarAsync();

        Assert.Equal(2, lista.Count);
        var minha = lista.Single(e => e.Id == "uso@exemplo");
        Assert.Equal(Navegador.Firefox, minha.Navegador);
        Assert.Equal("Minha Extensão", minha.Nome);
        Assert.Equal(RiscoExtensao.Alto, minha.Risco);
        Assert.False(lista.Single(e => e.Id == "off@x").Habilitada);
    }

    [Fact]
    public async Task Firefox_com_json_invalido_e_ignorado()
    {
        Escrever(Path.Combine("FF", "abc.default", "extensions.json"), "nao e json");

        Assert.Empty(await Criar(Path.Combine(_area.Caminho, "FF")).ListarAsync());
    }

    [Fact]
    public async Task Lista_vem_ordenada_por_nome()
    {
        ExtensaoChrome("Chrome", "Default", "z", "1_0", """{"name":"Zeta"}""");
        ExtensaoChrome("Chrome", "Default", "a", "1_0", """{"name":"alfa"}""");

        Assert.Equal(new[] { "alfa", "Zeta" }, (await Criar().ListarAsync()).Select(e => e.Nome));
    }
}
