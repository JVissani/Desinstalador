using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Infrastructure.Windows.Programas;
using Desinstalador.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

namespace Desinstalador.UI;

public partial class App : Application
{
    private Window? _janela;

    /// <summary>
    /// Contêiner de injeção de dependência. O Core define os contratos (interfaces);
    /// aqui, na "raiz de composição", escolhemos as implementações — a UI nunca cria o provedor do registro diretamente.
    /// </summary>
    public static IServiceProvider Servicos { get; } = ConfigurarServicos();

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _janela = new MainWindow();
        _janela.Activate();
    }

    private static IServiceProvider ConfigurarServicos()
    {
        var servicos = new ServiceCollection();

        servicos.AddLogging();
        servicos.AddSingleton<IProvedorProgramas, ProvedorProgramasRegistro>();
        servicos.AddSingleton<IClassificadorResiduos>(_ => new ClassificadorResiduos());
        servicos.AddTransient<ProgramasViewModel>();

        return servicos.BuildServiceProvider();
    }
}
