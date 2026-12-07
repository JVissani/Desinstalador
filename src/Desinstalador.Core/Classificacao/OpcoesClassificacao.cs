namespace Desinstalador.Core.Classificacao;

/// <summary>
/// Parâmetros da classificação. Nada está "chumbado" no algoritmo: pesos, limiares e listas de proteção
/// vêm daqui, para poderem ser ajustados (e testados) sem mexer na lógica.
/// </summary>
public sealed record OpcoesClassificacao
{
    // ---- Pesos (quanto cada evidência soma à pontuação) --------------------------------------

    /// <summary>Caminho dentro da pasta de instalação do programa: é a evidência mais forte, vem do próprio programa.</summary>
    public int PesoLocalInstalacao { get; init; } = 70;

    /// <summary>Algum trecho do caminho é IGUAL ao nome do programa (ex.: ...\Roaming\Foo).</summary>
    public int PesoNomeExato { get; init; } = 60;

    /// <summary>Algum trecho do caminho CONTÉM o nome do programa (ex.: ...\Foo Updater).</summary>
    public int PesoNomeParcial { get; init; } = 40;

    /// <summary>Algum trecho do caminho corresponde à editora (ex.: HKCU\SOFTWARE\Acme). Evidência fraca: é compartilhada.</summary>
    public int PesoEditora { get; init; } = 25;

    /// <summary>Subtraído quando o item parece pertencer a OUTRO programa instalado.</summary>
    public int PenalidadeOutroPrograma { get; init; } = 60;

    // ---- Limiares (pontuação mínima de cada nível) -------------------------------------------

    public int LimiarSeguro { get; init; } = 70;

    public int LimiarModerado { get; init; } = 40;

    /// <summary>Abaixo deste valor o candidato é DESCARTADO (não é mostrado ao usuário).</summary>
    public int LimiarAvancado { get; init; } = 20;

    // ---- Proteção contra falsos positivos de nomes curtos ------------------------------------

    /// <summary>
    /// Mínimo de caracteres do nome normalizado para aceitar igualdade exata.
    /// Por quê: "VLC" (3) é um nome legítimo, mas "Go" (2) casaria com pastas demais.
    /// </summary>
    public int MinimoCaracteresIgualdade { get; init; } = 3;

    /// <summary>
    /// Mínimo de caracteres para aceitar correspondência PARCIAL ("contém").
    /// Maior que o da igualdade, porque "contém" é muito mais propenso a falso positivo.
    /// </summary>
    public int MinimoCaracteresParcial { get; init; } = 5;

    // ---- Seleção automática ------------------------------------------------------------------

    /// <summary>Até que nível o item já vem marcado na interface. Padrão: apenas "Seguro".</summary>
    public NivelMaximoSelecao NivelMaximoSelecaoAutomatica { get; init; } = NivelMaximoSelecao.Seguro;

    // ---- Normalização de texto ---------------------------------------------------------------

    /// <summary>
    /// Palavras ignoradas ao comparar nomes. Sufixos societários e de arquitetura não identificam o programa:
    /// "Foo, Inc." e "Foo (x64)" devem ser tratados como "Foo".
    /// </summary>
    public IReadOnlySet<string> PalavrasIgnoradas { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "inc", "ltd", "ltda", "llc", "corp", "corporation", "co", "sa", "gmbh", "the",
        "version", "versao", "x64", "x86", "64bit", "32bit",
    };

    // ---- Caminhos protegidos -----------------------------------------------------------------
    // Convenções:
    //  * Caminhos de arquivo SEM a letra da unidade ("\Windows"): vale para C:, D:, etc. (o Windows pode estar em qualquer uma).
    //  * Caminhos de registro começam pela sigla do hive (HKLM, HKCU, HKCR, HKU).
    //  * "*" casa com UM trecho qualquer (ex.: o nome do usuário em \Users\*\AppData).

    /// <summary>
    /// Pastas/chaves "contêineres": elas próprias são protegidas, mas o que está DENTRO delas não é automaticamente.
    /// Também definem onde começa a "parte variável" do caminho, que é a única usada para casar nomes
    /// (evita que um usuário chamado "Foo" faça \Users\Foo\Desktop parecer resto do programa Foo).
    /// </summary>
    public IReadOnlyList<string> ContenedoresProtegidos { get; init; } = new[]
    {
        @"\Program Files",
        @"\Program Files (x86)",
        @"\Program Files\Common Files",
        @"\Program Files (x86)\Common Files",
        @"\ProgramData",
        @"\Users",
        @"\Users\*",
        @"\Users\Public",
        @"\Users\*\AppData",
        @"\Users\*\AppData\Local",
        @"\Users\*\AppData\LocalLow",
        @"\Users\*\AppData\Roaming",
        @"\Users\*\AppData\Local\Programs",
        @"\Users\*\Desktop",
        @"\Users\*\Documents",
        @"\Users\*\Downloads",
        "HKLM",
        "HKCU",
        "HKCR",
        "HKU",
        @"HKLM\SOFTWARE",
        @"HKCU\SOFTWARE",
        @"HKLM\SOFTWARE\WOW6432Node",
        @"HKLM\SOFTWARE\Classes",
        @"HKLM\SOFTWARE\Microsoft",
        @"HKCU\SOFTWARE\Microsoft",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft",
    };

    /// <summary>Áreas críticas: tudo dentro delas (e elas próprias) é protegido.</summary>
    public IReadOnlyList<string> PrefixosProtegidos { get; init; } = new[]
    {
        @"\Windows",
        @"\Program Files\WindowsApps",
        @"\Program Files\Windows Defender",
        @"\Program Files\Common Files\Microsoft Shared",
        @"\Program Files (x86)\Common Files\Microsoft Shared",
        @"\ProgramData\Microsoft",
        @"\Users\*\AppData\Local\Microsoft",
        @"\Users\*\AppData\Roaming\Microsoft",
        @"HKLM\SYSTEM",
        @"HKLM\SAM",
        @"HKLM\SECURITY",
        @"HKLM\SOFTWARE\Microsoft",
        @"HKCU\SOFTWARE\Microsoft",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft",
        @"HKLM\SOFTWARE\Policies",
        @"HKCU\SOFTWARE\Policies",
    };

    /// <summary>
    /// Exceções aos prefixos protegidos: itens ESTRITAMENTE dentro destas chaves NÃO são protegidos.
    /// Por quê: a entrada "Uninstall\Foo" fica dentro de HKLM\SOFTWARE\Microsoft (protegido), mas é justamente
    /// uma sobra legítima que precisamos poder remover depois de desinstalar o programa.
    /// </summary>
    public IReadOnlyList<string> ExcecoesAosPrefixosProtegidos { get; init; } = new[]
    {
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",

        // Entradas de inicialização automática (valores em "Run"): comuns como resto de programas.
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
        @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
    };

    /// <summary>Configuração padrão recomendada.</summary>
    public static OpcoesClassificacao Padrao { get; } = new();
}

/// <summary>Maior nível de risco que ainda vem marcado automaticamente. (Protegido não é permitido de propósito.)</summary>
public enum NivelMaximoSelecao
{
    Nenhum = -1,
    Seguro = 0,
    Moderado = 1,
    Avancado = 2,
}
