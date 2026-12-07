using Desinstalador.Core.Abstracoes;
using Desinstalador.Infrastructure.Windows;
using Desinstalador.Apresentacao.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

namespace Desinstalador.UI;

public partial class App : Application
{
    private Window? _janela;

    /// <summary>Janela principal; os seletores de arquivo/pasta do WinUI precisam do identificador dela (HWND).</summary>
    public static Window? JanelaPrincipal { get; private set; }

    /// <summary>
    /// Contêiner de injeção de dependência. O Core define os contratos (interfaces);
    /// aqui, na "raiz de composição", escolhemos as implementações — a UI nunca cria o provedor do registro diretamente.
    /// </summary>
    public static IServiceProvider Servicos { get; } = ConfigurarServicos();

    /// <summary>Verdadeiro quando o serviço elevado foi encontrado na partida (a tela pode informar o usuário).</summary>
    public static bool ModoElevadoAtivo { get; private set; }

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _janela = new MainWindow();
        JanelaPrincipal = _janela;
        _janela.Activate();
    }

    private static IServiceProvider ConfigurarServicos()
    {
        var servicos = new ServiceCollection();

        servicos.AddLogging();
        servicos.AddInfraestruturaWindows();

        // Se o serviço elevado estiver instalado e respondendo, backup e remoção passam por ele (sem UAC a cada operação).
        // Se não estiver, o app segue com as implementações locais.
        ModoElevadoAtivo = servicos.UsarServicoElevadoSeDisponivel();
        // Singleton: a lista de programas fica em cache ao navegar entre telas (não relê o registro toda vez).
        servicos.AddSingleton<ProgramasViewModel>();
        // Transient: cada desinstalação começa com um assistente limpo.
        servicos.AddTransient<DetalhesProgramaViewModel>();
        servicos.AddTransient<FluxoDesinstalacaoViewModel>();
        servicos.AddSingleton(p => new Desinstalador.Core.Limpeza.ExpiracaoBackups(p.GetRequiredService<IServicoBackup>()));
        servicos.AddTransient<RestauracaoViewModel>();
        // Singleton: guarda a foto "antes" enquanto o usuário instala o programa e navega por outras telas.
        servicos.AddSingleton<MonitorInstalacaoViewModel>();
        servicos.AddTransient<InicializacaoViewModel>();
        servicos.AddTransient<ExclusaoSeguraViewModel>();
        servicos.AddTransient<ExtensoesViewModel>();

        return servicos.BuildServiceProvider();
    }
}
