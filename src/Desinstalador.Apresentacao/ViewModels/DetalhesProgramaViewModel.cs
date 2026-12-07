using CommunityToolkit.Mvvm.ComponentModel;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Um par "rótulo: valor" da tela de detalhes.</summary>
public sealed record CampoDetalhe(string Rotulo, string Valor);

/// <summary>
/// Tela de detalhes de um programa instalado: mostra tudo que o Windows registrou sobre ele, avisa sobre casos
/// delicados (componente do sistema, sem desinstalador) ANTES de o usuário iniciar o assistente.
/// </summary>
public sealed partial class DetalhesProgramaViewModel : ObservableObject
{
    [ObservableProperty]
    private ProgramaInstalado? _programa;

    [ObservableProperty]
    private IReadOnlyList<CampoDetalhe> _campos = Array.Empty<CampoDetalhe>();

    [ObservableProperty]
    private IReadOnlyList<string> _avisos = Array.Empty<string>();

    [ObservableProperty]
    private IReadOnlyCollection<ProgramaInstalado> _outros = Array.Empty<ProgramaInstalado>();

    public bool TemAvisos => Avisos.Count > 0;

    /// <summary>Pasta de instalação conhecida (a tela confere se ela existe antes de abrir).</summary>
    public string? LocalInstalacao => Programa?.LocalInstalacao;

    public bool TemLocalInstalacao => !string.IsNullOrWhiteSpace(LocalInstalacao);

    public ParametroFluxo? ParaAssistente => Programa is null ? null : new ParametroFluxo(Programa, Outros);

    public void Iniciar(ProgramaInstalado programa, IReadOnlyCollection<ProgramaInstalado>? outros = null)
    {
        Programa = programa;
        Outros = outros ?? Array.Empty<ProgramaInstalado>();
        Campos = MontarCampos(programa);
        Avisos = MontarAvisos(programa);

        OnPropertyChanged(nameof(TemAvisos));
        OnPropertyChanged(nameof(LocalInstalacao));
        OnPropertyChanged(nameof(TemLocalInstalacao));
        OnPropertyChanged(nameof(ParaAssistente));
    }

    public static IReadOnlyList<CampoDetalhe> MontarCampos(ProgramaInstalado p)
    {
        // Campos vazios aparecem como "—" (e não somem): o usuário vê que o Windows simplesmente não registrou aquilo.
        static string Ou(string? valor) => string.IsNullOrWhiteSpace(valor) ? "—" : valor.Trim();

        return new List<CampoDetalhe>
        {
            new("Nome", p.Nome),
            new("Editora", Ou(p.Editora)),
            new("Versão", Ou(p.Versao)),
            new("Tamanho estimado", FormatarTamanho(p.TamanhoEstimadoKb)),
            new("Instalado em", p.DataInstalacao is { } d ? $"{d.Day:00}/{d.Month:00}/{d.Year:0000}" : "—"),
            new("Pasta de instalação", Ou(p.LocalInstalacao)),
            new("Origem", p.Origem switch
            {
                OrigemPrograma.WindowsInstaller => "Windows Installer (MSI)",
                OrigemPrograma.LojaMicrosoft => "Microsoft Store",
                _ => "Instalador próprio (registro do Windows)",
            }),
            new("Instalado para", p.Escopo == EscopoInstalacao.Usuario ? "Somente o usuário atual" : "Todos os usuários (máquina)"),
            new("Arquitetura", p.Arquitetura switch
            {
                ArquiteturaPrograma.X86 => "32 bits (x86)",
                ArquiteturaPrograma.X64 => "64 bits (x64)",
                ArquiteturaPrograma.Arm64 => "ARM64",
                _ => "—",
            }),
            new("Comando de desinstalação", Ou(p.ComandoDesinstalacao)),
            new("Comando silencioso", Ou(p.ComandoDesinstalacaoSilenciosa)),
            new("Chave no registro", Ou(p.ChaveRegistro)),
        };
    }

    public static IReadOnlyList<string> MontarAvisos(ProgramaInstalado p)
    {
        var avisos = new List<string>();

        if (p.EhComponenteDeSistema)
        {
            avisos.Add("Este item é marcado como componente do sistema. Removê-lo pode afetar o Windows ou outros programas.");
        }

        if (string.IsNullOrWhiteSpace(p.ComandoDesinstalacao) && string.IsNullOrWhiteSpace(p.ComandoDesinstalacaoSilenciosa))
        {
            avisos.Add("Não há desinstalador registrado. No assistente, clique em \"Desinstalar\": confirmada a falta do desinstalador, ele oferece remover a entrada órfã e os restos, com aviso.");
        }

        if (p.Origem == OrigemPrograma.LojaMicrosoft)
        {
            avisos.Add("Aplicativos da Microsoft Store ainda não têm desinstalação própria aqui; use o Windows (Configurações > Aplicativos) e depois procure os restos.");
        }

        return avisos;
    }

    /// <summary>1536 KB → "1,5 MB". Sem usar a cultura do sistema, para o resultado ser sempre o mesmo (e testável).</summary>
    public static string FormatarTamanho(long? kb)
    {
        if (kb is null or <= 0)
        {
            return "—";
        }

        string[] unidades = { "KB", "MB", "GB", "TB" };
        double valor = kb.Value;
        var i = 0;
        while (valor >= 1024 && i < unidades.Length - 1)
        {
            valor /= 1024;
            i++;
        }

        var texto = valor.ToString(i == 0 ? "0" : "0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
        return $"{texto} {unidades[i]}";
    }
}
