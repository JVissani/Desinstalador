namespace Desinstalador.Core.Desinstalacao;

/// <summary>Parâmetros do executor do desinstalador oficial. Nada fixo no código: tudo ajustável e testável.</summary>
public sealed record OpcoesDesinstalacao
{
    /// <summary>
    /// Executáveis que podem ser citados SEM caminho completo (o Windows os encontra em System32).
    /// Qualquer outro executável precisa de caminho absoluto com letra de unidade.
    /// Por quê: um nome solto como "setup.exe" seria resolvido a partir da pasta atual — vetor clássico de execução indevida.
    /// </summary>
    public IReadOnlySet<string> ExecutaveisDeSistemaPermitidos { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "msiexec.exe", "msiexec", "rundll32.exe", "rundll32",
    };

    /// <summary>Opções silenciosas do desinstalador do Inno Setup (unins000.exe) — padrão público e estável do Inno.</summary>
    public string ArgumentosSilenciososInno { get; init; } = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART";

    /// <summary>Opções adicionadas ao msiexec em modo silencioso: sem interface e sem reiniciar sozinho.</summary>
    public string ArgumentosSilenciososMsi { get; init; } = "/qn /norestart";

    /// <summary>Tempo máximo esperando o desinstalador terminar (a tela dele pode ficar aberta com o usuário).</summary>
    public TimeSpan TempoLimite { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Depois de o desinstalador terminar, confirma que o programa realmente saiu da lista.
    /// Por quê: muitos desinstaladores (NSIS, alguns Inno) copiam-se para a pasta Temp e encerram o processo original
    /// IMEDIATAMENTE, enquanto a remoção real continua em segundo plano; o código de saída 0 não prova que acabou.
    /// </summary>
    public bool VerificarRemocao { get; init; } = true;

    /// <summary>Quanto tempo esperar a remoção aparecer na verificação.</summary>
    public TimeSpan TempoVerificacao { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Intervalo entre as consultas da verificação.</summary>
    public TimeSpan IntervaloVerificacao { get; init; } = TimeSpan.FromSeconds(2);
}
