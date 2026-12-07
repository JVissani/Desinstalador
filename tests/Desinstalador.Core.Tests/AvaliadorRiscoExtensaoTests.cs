using Desinstalador.Core.Extensoes;

namespace Desinstalador.Core.Tests;

public class AvaliadorRiscoExtensaoTests
{
    [Fact]
    public void Sem_permissoes_amplas_o_risco_e_baixo()
        => Assert.Equal(RiscoExtensao.Baixo, AvaliadorRiscoExtensao.Avaliar(new[] { "storage", "alarms" }));

    [Fact]
    public void Todos_os_sites_sozinho_e_medio()
        => Assert.Equal(RiscoExtensao.Medio, AvaliadorRiscoExtensao.Avaliar(new[] { "<all_urls>" }));

    [Fact]
    public void Permissao_sensivel_sozinha_e_media()
        => Assert.Equal(RiscoExtensao.Medio, AvaliadorRiscoExtensao.Avaliar(new[] { "cookies" }));

    [Theory]
    [InlineData("<all_urls>", "cookies")]
    [InlineData("*://*/*", "webRequest")]
    [InlineData("https://*/*", "history")]
    [InlineData("<all_urls>", "nativeMessaging")]
    public void Todos_os_sites_mais_dado_sensivel_e_alto(string sites, string sensivel)
        => Assert.Equal(RiscoExtensao.Alto, AvaliadorRiscoExtensao.Avaliar(new[] { sites, sensivel }));

    [Fact]
    public void Comparacao_nao_diferencia_maiusculas()
        => Assert.Equal(RiscoExtensao.Alto, AvaliadorRiscoExtensao.Avaliar(new[] { "<ALL_URLS>", "COOKIES" }));

    [Fact]
    public void Site_especifico_nao_conta_como_todos_os_sites()
        => Assert.Equal(RiscoExtensao.Baixo, AvaliadorRiscoExtensao.Avaliar(new[] { "https://exemplo.com/*" }));
}
