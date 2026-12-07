using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Desinstalacao;

/// <summary>Tipo de desinstalador detectado — define as opções silenciosas e como interpretar o código de saída.</summary>
public enum TipoDesinstalador
{
    Nenhum = 0,
    Generico = 1,
    WindowsInstaller = 2,
    InnoSetup = 3,
}

/// <summary>
/// O que o executor vai fazer, decidido ANTES de executar (e por isso testável sem rodar nada).
/// </summary>
/// <param name="Executar">Se há um processo a executar (falso no modo forçado e quando há erro).</param>
/// <param name="Executavel">Executável a rodar.</param>
/// <param name="Argumentos">Argumentos do executável.</param>
/// <param name="ModoEfetivo">Modo que será de fato aplicado (pode diferir do pedido: silencioso sem suporte vira padrão).</param>
/// <param name="ExigeAdministrador">Se a remoção precisa de privilégio de administrador.</param>
/// <param name="Tipo">Tipo de desinstalador detectado.</param>
/// <param name="Descricao">Texto para log/tela ("Windows Installer: msiexec /x ...").</param>
/// <param name="Aviso">Algo que o usuário deve saber (ex.: "este programa não oferece modo silencioso").</param>
/// <param name="Erro">Quando preenchido, não é possível desinstalar; contém o motivo.</param>
public sealed record PlanoDesinstalacao(
    bool Executar,
    string? Executavel,
    string? Argumentos,
    ModoDesinstalacao ModoEfetivo,
    bool ExigeAdministrador,
    TipoDesinstalador Tipo,
    string Descricao,
    string? Aviso = null,
    string? Erro = null)
{
    public bool Valido => Erro is null;

    public static PlanoDesinstalacao Falha(string erro, ModoDesinstalacao modo)
        => new(false, null, null, modo, false, TipoDesinstalador.Nenhum, "Não é possível desinstalar.", Erro: erro);
}
