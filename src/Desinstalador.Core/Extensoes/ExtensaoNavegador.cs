namespace Desinstalador.Core.Extensoes;

public enum Navegador
{
    Chrome = 0,
    Edge = 1,
    Brave = 2,
    Firefox = 3,
}

/// <summary>O quanto as permissões da extensão a deixam capaz de ver ou alterar o que o usuário faz na web.</summary>
public enum RiscoExtensao
{
    /// <summary>Sem permissões amplas.</summary>
    Baixo = 0,

    /// <summary>Acessa todos os sites OU dados sensíveis do navegador (abas, cookies, histórico...).</summary>
    Medio = 1,

    /// <summary>Acessa todos os sites E dados sensíveis (cookies, histórico, tráfego, programas do computador...).</summary>
    Alto = 2,
}

/// <summary>Uma extensão instalada em um navegador.</summary>
/// <param name="Id">Id da extensão no navegador (32 letras no Chromium; e-mail ou GUID no Firefox).</param>
/// <param name="Perfil">Nome do perfil do navegador ("Default", "Profile 1"...).</param>
/// <param name="Permissoes">Permissões declaradas (e acesso a sites), na forma original do manifesto.</param>
/// <param name="Habilitada">false se o navegador a marcou como desativada.</param>
public sealed record ExtensaoNavegador(
    Navegador Navegador,
    string Perfil,
    string Id,
    string Nome,
    string? Versao,
    string? Descricao,
    IReadOnlyList<string> Permissoes,
    bool Habilitada,
    RiscoExtensao Risco);
