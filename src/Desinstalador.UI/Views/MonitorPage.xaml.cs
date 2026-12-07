using Desinstalador.Apresentacao.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;

namespace Desinstalador.UI.Views;

public sealed partial class MonitorPage : Page
{
    // Singleton no contêiner: a foto "antes" vive no ViewModel, e o usuário navega para outras telas enquanto instala.
    // Se a página recriasse o ViewModel a cada visita, a foto inicial se perderia.
    public MonitorInstalacaoViewModel ViewModel { get; } = App.Servicos.GetRequiredService<MonitorInstalacaoViewModel>();

    public MonitorPage()
    {
        InitializeComponent();
    }
}
