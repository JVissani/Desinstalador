namespace Desinstalador.Core.Extensoes;

/// <summary>Como abrir a página de extensões do próprio navegador (o jeito suportado de desativar ou remover uma extensão).</summary>
public static class GerenciamentoNavegador
{
    /// <summary>Nome do executável. O Windows o encontra pelo registro "App Paths", então não precisa do caminho completo.</summary>
    public static string Executavel(Navegador navegador) => navegador switch
    {
        Navegador.Chrome => "chrome.exe",
        Navegador.Edge => "msedge.exe",
        Navegador.Brave => "brave.exe",
        Navegador.Firefox => "firefox.exe",
        _ => throw new ArgumentOutOfRangeException(nameof(navegador)),
    };

    /// <summary>Endereço interno da página de extensões.</summary>
    public static string PaginaDeExtensoes(Navegador navegador) => navegador switch
    {
        Navegador.Chrome => "chrome://extensions",
        Navegador.Edge => "edge://extensions",
        Navegador.Brave => "brave://extensions",
        Navegador.Firefox => "about:addons",
        _ => throw new ArgumentOutOfRangeException(nameof(navegador)),
    };

    public static string NomeAmigavel(Navegador navegador) => navegador switch
    {
        Navegador.Chrome => "Google Chrome",
        Navegador.Edge => "Microsoft Edge",
        Navegador.Brave => "Brave",
        Navegador.Firefox => "Mozilla Firefox",
        _ => navegador.ToString(),
    };
}
