namespace Desinstalador.Infrastructure.Windows.Monitor;

/// <summary>Onde o monitor tira a "foto". Só as áreas onde instaladores costumam escrever, para a captura ser rápida.</summary>
public sealed class OpcoesMonitor
{
    /// <summary>Pastas percorridas recursivamente.</summary>
    public IList<string> PastasArquivos { get; set; } = PastasPadrao();

    /// <summary>Chaves de registro percorridas (com a sigla do hive).</summary>
    public IList<string> ChavesRegistro { get; set; } = new List<string>
    {
        @"HKLM\SOFTWARE",
        @"HKLM\SOFTWARE\WOW6432Node",
        @"HKCU\SOFTWARE",
        @"HKLM\SYSTEM\CurrentControlSet\Services",
    };

    /// <summary>Profundidade máxima no registro (HKLM\SOFTWARE tem milhares de chaves; mais fundo que isso é só ruído).</summary>
    public int ProfundidadeRegistro { get; set; } = 4;

    /// <summary>Profundidade máxima de pastas.</summary>
    public int ProfundidadeArquivos { get; set; } = 8;

    /// <summary>Limite de entradas por foto. Passou disso, a foto é marcada como truncada em vez de consumir memória sem fim.</summary>
    public int MaximoEntradas { get; set; } = 500_000;

    private static List<string> PastasPadrao()
    {
        var lista = new List<string>();
        foreach (var pasta in new[]
        {
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.CommonStartMenu,
            Environment.SpecialFolder.StartMenu,
            Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.DesktopDirectory,
        })
        {
            var caminho = Environment.GetFolderPath(pasta);
            if (!string.IsNullOrEmpty(caminho) && !lista.Contains(caminho, StringComparer.OrdinalIgnoreCase))
            {
                lista.Add(caminho);
            }
        }

        // Tarefas agendadas são arquivos XML em System32\Tasks.
        var sistema = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (!string.IsNullOrEmpty(sistema))
        {
            lista.Add(Path.Combine(sistema, "Tasks"));
        }

        return lista;
    }
}
