namespace Desinstalador.Core.Monitor;

/// <summary>
/// Descarta mudanças que o Windows faz sozinho enquanto o instalador roda (arquivos temporários, logs, caches, histórico).
/// </summary>
/// <remarks>
/// POR QUE existe: a foto antes/depois não sabe QUEM mexeu. Sem filtro, o perfil de um programa viria cheio de
/// itens do sistema e a remoção apagaria coisas que não são dele. Na dúvida, o filtro descarta: é melhor o monitor
/// "esquecer" um item (o varredor por nome ainda o acha depois) do que sugerir apagar algo do Windows.
/// </remarks>
public sealed class FiltroRuido
{
    private readonly string[] _trechos;
    private readonly string[] _sufixos;

    public FiltroRuido(IEnumerable<string>? trechos = null, IEnumerable<string>? sufixos = null)
    {
        _trechos = (trechos ?? TrechosPadrao).ToArray();
        _sufixos = (sufixos ?? SufixosPadrao).ToArray();
    }

    /// <summary>Trechos de caminho (comparados sem diferenciar maiúsculas) que indicam ruído do sistema.</summary>
    public static IReadOnlyList<string> TrechosPadrao { get; } = new[]
    {
        @"\Temp\",
        @"\Windows\Prefetch\",
        @"\Windows\Logs\",
        @"\Windows\WinSxS\",
        @"\Windows\servicing\",
        @"\Windows\SoftwareDistribution\",
        @"\Windows\assembly\",
        @"\Microsoft\Windows\Recent\",
        @"\Microsoft\Windows\INetCache\",
        @"\Microsoft\Windows\WER\",
        @"\Microsoft\Windows Defender\",
        @"\Package Cache\",
        @"\CrashDumps\",
        @"\$Recycle.Bin\",
        @"\System Volume Information\",
        @"\CurrentVersion\Installer\UserData\",
        @"\CurrentVersion\WindowsUpdate\",
        @"\CurrentVersion\Explorer\RecentDocs",
        @"\CurrentVersion\Explorer\UserAssist",
        @"\CurrentVersion\Explorer\ComDlg32",
        @"\Windows\CurrentVersion\Group Policy\",
        @"\Control\Session Manager\PendingFileRenameOperations",
        @"\Control\Session Manager\AppCompatCache",
    };

    public static IReadOnlyList<string> SufixosPadrao { get; } = new[]
    {
        ".log", ".tmp", ".etl", ".pf", ".dmp", ".bak", ".lock",
    };

    /// <summary>true se o caminho é ruído e deve ser ignorado.</summary>
    public bool EhRuido(string caminho)
    {
        // Precisa de uma barra no começo para casar "\Temp\" também quando "Temp" é a última pasta ("...\Temp").
        var alvo = caminho + "\\";

        foreach (var trecho in _trechos)
        {
            if (alvo.Contains(trecho, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (var sufixo in _sufixos)
        {
            if (caminho.EndsWith(sufixo, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
