namespace Desinstalador.Core.Extensoes;

/// <summary>Estima o risco de uma extensão pelas permissões que ela pede. É um indicador, não um veredito: extensão legítima também pede muito.</summary>
public static class AvaliadorRiscoExtensao
{
    // Acesso a todos os sites: a extensão pode ler e alterar qualquer página, inclusive bancos e e-mail.
    private static readonly string[] AcessoATodosOsSites =
    {
        "<all_urls>", "*://*/*", "http://*/*", "https://*/*", "*://*/", "http://*/", "https://*/", "file:///*",
    };

    // Dados e capacidades sensíveis do navegador/computador.
    private static readonly HashSet<string> Sensiveis = new(StringComparer.OrdinalIgnoreCase)
    {
        "tabs", "cookies", "history", "webRequest", "webRequestBlocking", "declarativeNetRequest",
        "nativeMessaging", "debugger", "management", "proxy", "clipboardRead", "downloads", "browsingData",
        "privacy", "webNavigation",
    };

    public static RiscoExtensao Avaliar(IEnumerable<string> permissoes)
    {
        ArgumentNullException.ThrowIfNull(permissoes);
        var lista = permissoes.ToList();

        var todosSites = lista.Any(p => AcessoATodosOsSites.Contains(p, StringComparer.OrdinalIgnoreCase));
        var sensivel = lista.Any(Sensiveis.Contains);

        return todosSites && sensivel ? RiscoExtensao.Alto
            : todosSites || sensivel ? RiscoExtensao.Medio
            : RiscoExtensao.Baixo;
    }
}
