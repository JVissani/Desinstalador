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

    private async void Excluir_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: PontoRestauracao ponto }
            && await Confirmar("Excluir este ponto?", "Depois disso não será mais possível desfazer essa limpeza."))
        {
            await ViewModel.ExcluirCommand.ExecuteAsync(ponto);
        }
    }

    private async void LimparAntigos_Click(object sender, RoutedEventArgs e)
    {
        if (await Confirmar("Limpar backups antigos?", "Serão apagados os pontos com mais de 90 dias. Os 3 mais recentes sempre ficam."))
        {
            await ViewModel.LimparAntigosCommand.ExecuteAsync(null);
        }
    }

    private async Task<bool> Confirmar(string titulo, string texto)
    {
        var dialogo = new ContentDialog
        {
            Title = titulo,
            Content = texto,
            PrimaryButtonText = "Excluir",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };

        return await dialogo.ShowAsync() == ContentDialogResult.Primary;
    }
}
