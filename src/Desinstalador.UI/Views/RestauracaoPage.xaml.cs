using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Desinstalador.UI.Views;

public sealed partial class RestauracaoPage : Page
{
    public RestauracaoViewModel ViewModel { get; }

    public RestauracaoPage()
    {
        ViewModel = App.Servicos.GetRequiredService<RestauracaoViewModel>();
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.CarregarCommand.ExecuteAsync(null);
    }

    private async void Restaurar_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PontoRestauracao ponto })
        {
            await ViewModel.RestaurarCommand.ExecuteAsync(ponto);
        }
    }
}
