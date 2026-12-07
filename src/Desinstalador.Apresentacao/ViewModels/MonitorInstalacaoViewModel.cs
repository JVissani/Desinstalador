using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Monitor;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Etapas da tela do monitor de instalações (uma de cada vez na tela).</summary>
public enum EtapaMonitor
{
    /// <summary>Explica o que o monitor faz e oferece o botão de começar.</summary>
    Inicio,
    FotografandoAntes,
    /// <summary>A foto "antes" está guardada; o usuário instala o programa e volta para finalizar.</summary>
    Aguardando,
    FotografandoDepois,
    /// <summary>Mostra o que foi detectado; o usuário nomeia, desmarca o que não for do programa e salva.</summary>
    Revisao,
    Salvo,
    Falha,
}

/// <summary>Um item detectado, com caixa de seleção.</summary>
public sealed partial class ItemDetectadoViewModel : ObservableObject
{
    public ItemDetectadoViewModel(ItemPerfil item)
    {
        Item = item;
    }

    public ItemPerfil Item { get; }

    public string Caminho => Item.Caminho;

    public TipoResiduo Tipo => Item.Tipo;

    [ObservableProperty]
    private bool _selecionado = true;
}

/// <summary>
/// Fluxo do monitor: foto antes → usuário instala → foto depois → revisão → perfil salvo.
/// </summary>
/// <remarks>
/// A foto "antes" fica só em memória: se o app fechar durante a instalação, o monitor recomeça (melhor do que
/// comparar com uma foto velha e atribuir ao programa mudanças que não são dele).
/// </remarks>
public sealed partial class MonitorInstalacaoViewModel : ObservableObject
{
    private readonly ICapturadorInstantaneo _capturador;
    private readonly IRepositorioPerfis _perfis;
    private readonly ILogger<MonitorInstalacaoViewModel> _log;
    private Instantaneo? _antes;
    private DiferencaInstalacao? _diferenca;

    public MonitorInstalacaoViewModel(ICapturadorInstantaneo capturador, IRepositorioPerfis perfis, ILogger<MonitorInstalacaoViewModel> log)
    {
        _capturador = capturador;
        _perfis = perfis;
        _log = log;
    }

    public ObservableCollection<ItemDetectadoViewModel> Itens { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstaOcupado), nameof(MostrarInicio), nameof(MostrarAguardando), nameof(MostrarRevisao), nameof(MostrarSalvo), nameof(MostrarFalha))]
    [NotifyCanExecuteChangedFor(nameof(IniciarCommand), nameof(FinalizarCommand), nameof(SalvarCommand))]
    private EtapaMonitor _etapa = EtapaMonitor.Inicio;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SalvarCommand))]
    private string _nome = string.Empty;

    [ObservableProperty]
    private string _mensagem = string.Empty;

    /// <summary>A foto passou do limite de itens: o resultado pode estar incompleto (a tela avisa).</summary>
    [ObservableProperty]
    private bool _incompleto;

    public bool EstaOcupado => Etapa is EtapaMonitor.FotografandoAntes or EtapaMonitor.FotografandoDepois;

    public bool MostrarInicio => Etapa == EtapaMonitor.Inicio;

    public bool MostrarAguardando => Etapa == EtapaMonitor.Aguardando;

    public bool MostrarRevisao => Etapa == EtapaMonitor.Revisao;

    public bool MostrarSalvo => Etapa == EtapaMonitor.Salvo;

    public bool MostrarFalha => Etapa == EtapaMonitor.Falha;

    [RelayCommand(CanExecute = nameof(PodeIniciar))]
    private async Task IniciarAsync()
    {
        Etapa = EtapaMonitor.FotografandoAntes;
        try
        {
            _antes = await _capturador.CapturarAsync();
            Etapa = EtapaMonitor.Aguardando;
        }
        catch (Exception ex)
        {
            Falhar("Não foi possível tirar a foto inicial do sistema.", ex);
        }
    }

    private bool PodeIniciar() => Etapa is EtapaMonitor.Inicio or EtapaMonitor.Falha or EtapaMonitor.Salvo;

    [RelayCommand(CanExecute = nameof(PodeFinalizar))]
    private async Task FinalizarAsync()
    {
        Etapa = EtapaMonitor.FotografandoDepois;
        try
        {
            var depois = await _capturador.CapturarAsync();
            _diferenca = ComparadorInstantaneos.Comparar(_antes!, depois, new FiltroRuido());

            Itens.Clear();
            foreach (var item in ConstrutorPerfil.Compactar(_diferenca.Adicionados))
            {
                Itens.Add(new ItemDetectadoViewModel(item));
            }

            Incompleto = _diferenca.Incompleta;
            Mensagem = Itens.Count == 0
                ? "Nada novo foi detectado. O programa já estava instalado antes de você iniciar o monitor?"
                : string.Empty;
            Etapa = EtapaMonitor.Revisao;
        }
        catch (Exception ex)
        {
            Falhar("Não foi possível comparar o sistema depois da instalação.", ex);
        }
    }

    private bool PodeFinalizar() => Etapa == EtapaMonitor.Aguardando && _antes is not null;

    [RelayCommand(CanExecute = nameof(PodeSalvar))]
    private async Task SalvarAsync()
    {
        try
        {
            // Só os itens que o usuário deixou marcados entram no perfil. Reaproveitamos o construtor para
            // detectar o Id do programa (chave Uninstall nova) e herdar o aviso de foto incompleta.
            var marcados = Itens.Where(i => i.Selecionado)
                .Select(i => new EntradaInstantaneo(i.Tipo, i.Caminho))
                .ToList();
            var dif = new DiferencaInstalacao(
                marcados, Array.Empty<EntradaInstantaneo>(), Array.Empty<EntradaInstantaneo>(), _diferenca?.Incompleta ?? false);

            // O Id do programa pode estar numa chave Uninstall que o usuário desmarcou ou que foi compactada;
            // por isso detectamos sobre TUDO o que foi adicionado, e não só sobre o que ficou marcado.
            var perfil = ConstrutorPerfil.Construir(Nome, dif);
            perfil.ProgramaId ??= ConstrutorPerfil.Construir(Nome, _diferenca ?? dif).ProgramaId;

            await _perfis.SalvarAsync(perfil);
            Mensagem = perfil.ProgramaId is null
                ? "Perfil salvo, mas não foi possível ligá-lo a um programa da lista (nenhuma entrada de desinstalação nova foi detectada)."
                : $"Perfil salvo com {perfil.Itens.Count} itens.";
            Etapa = EtapaMonitor.Salvo;
        }
        catch (Exception ex)
        {
            Falhar("Não foi possível salvar o perfil.", ex);
        }
    }

    private bool PodeSalvar() => Etapa == EtapaMonitor.Revisao && !string.IsNullOrWhiteSpace(Nome);

    /// <summary>Descarta a foto e volta ao começo, sem salvar nada.</summary>
    [RelayCommand]
    private void Cancelar()
    {
        _antes = null;
        _diferenca = null;
        Itens.Clear();
        Nome = string.Empty;
        Mensagem = string.Empty;
        Incompleto = false;
        Etapa = EtapaMonitor.Inicio;
    }

    private void Falhar(string resumo, Exception ex)
    {
        _log.LogError(ex, "Monitor de instalações: {Resumo}", resumo);
        Mensagem = $"{resumo} {ex.Message}";
        Etapa = EtapaMonitor.Falha;
    }
}
