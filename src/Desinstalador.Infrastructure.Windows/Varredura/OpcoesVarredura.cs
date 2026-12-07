namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Onde e até que profundidade o varredor procura. Tudo parametrizado: nenhum caminho fica "chumbado" nos varredores.
/// </summary>
public sealed record OpcoesVarredura
{
    /// <summary>Pastas-raiz onde programas costumam deixar dados (Program Files, ProgramData, AppData...).</summary>
    public IReadOnlyList<string> RaizesArquivos { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Profundidade máxima abaixo de cada raiz. 2 cobre "Raiz\Editora\Produto".
    /// Mais fundo custa muito e quase não acha nada novo: o item relevante costuma estar perto da raiz.
    /// </summary>
    public int ProfundidadeArquivos { get; init; } = 2;

    /// <summary>Pastas de atalhos (Menu Iniciar e Área de Trabalho) — procuramos arquivos .lnk.</summary>
    public IReadOnlyList<string> RaizesAtalhos { get; init; } = Array.Empty<string>();

    /// <summary>Chaves-raiz do registro onde programas gravam configurações (ex.: "HKCU\SOFTWARE").</summary>
    public IReadOnlyList<string> RaizesRegistro { get; init; } = new[]
    {
        @"HKCU\SOFTWARE",
        @"HKLM\SOFTWARE",
        @"HKLM\SOFTWARE\WOW6432Node",
    };

    public int ProfundidadeRegistro { get; init; } = 2;

    /// <summary>
    /// Subchaves que NUNCA são exploradas. São enormes, de propriedade do Windows, e já estão protegidas;
    /// pular economiza muito tempo de varredura.
    /// </summary>
    public IReadOnlySet<string> SubchavesIgnoradas { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Classes", "Policies", "WOW6432Node", "Windows",
    };

    /// <summary>Chaves "Run" (inicialização automática): examinamos os VALORES delas.</summary>
    public IReadOnlyList<string> ChavesExecucaoAutomatica { get; init; } = new[]
    {
        @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
    };

    /// <summary>Chave do registro com os serviços do Windows.</summary>
    public string ChaveServicos { get; init; } = @"HKLM\SYSTEM\CurrentControlSet\Services";

    /// <summary>Pasta onde o Agendador de Tarefas guarda as definições (um arquivo XML por tarefa).</summary>
    public string? PastaTarefas { get; init; }

    /// <summary>Trava de segurança: interrompe a busca ao atingir este total de candidatos por fonte.</summary>
    public int LimiteCandidatosPorFonte { get; init; } = 5000;

    /// <summary>Monta as opções a partir das pastas reais do Windows em execução.</summary>
    public static OpcoesVarredura DoAmbiente()
    {
        static string? Pasta(Environment.SpecialFolder pasta)
        {
            var caminho = Environment.GetFolderPath(pasta);
            return string.IsNullOrWhiteSpace(caminho) ? null : caminho;
        }

        var raizes = new[]
            {
                Pasta(Environment.SpecialFolder.ProgramFiles),
                Pasta(Environment.SpecialFolder.ProgramFilesX86),
                Pasta(Environment.SpecialFolder.CommonApplicationData),   // C:\ProgramData
                Pasta(Environment.SpecialFolder.LocalApplicationData),    // ...\AppData\Local
                Pasta(Environment.SpecialFolder.ApplicationData),         // ...\AppData\Roaming
                Pasta(Environment.SpecialFolder.CommonProgramFiles),
                Pasta(Environment.SpecialFolder.CommonProgramFilesX86),
            }
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var atalhos = new[]
            {
                Pasta(Environment.SpecialFolder.CommonPrograms),
                Pasta(Environment.SpecialFolder.Programs),
                Pasta(Environment.SpecialFolder.CommonDesktopDirectory),
                Pasta(Environment.SpecialFolder.DesktopDirectory),
            }
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var sistema = Pasta(Environment.SpecialFolder.System);

        return new OpcoesVarredura
        {
            RaizesArquivos = raizes,
            RaizesAtalhos = atalhos,
            PastaTarefas = sistema is null ? null : Path.Combine(sistema, "Tasks"),
        };
    }
}
