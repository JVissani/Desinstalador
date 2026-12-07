using Desinstalador.Apresentacao.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Desinstalador.UI.Views;

public sealed partial class InicializacaoPage : Page
{
    public InicializacaoViewModel ViewModel { get; } = App.Servicos.GetRequiredService<InicializacaoViewModel>();

    public InicializacaoPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.CarregarCommand.ExecuteAsync(null);
    }

    private async void Alternar_Toggled(object sender, RoutedEventArgs e)
    {
        // Toggled também dispara quando a lista é recarregada; o ViewModel ignora se o estado já é o pedido.
        if (sender is ToggleSwitch { DataContext: ItemInicializacaoViewModel item } chave)
        {
            await ViewModel.DefinirHabilitadaAsync(item, chave.IsOn);
        }
    }

    private async void Remover_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ItemInicializacaoViewModel item })
        {
            return;
        }

        // Confirmação antes de apagar (mesmo havendo backup, o usuário deve saber o que está fazendo).
        var dialogo = new ContentDialog
        {
            Title = $"Remover '{item.Nome}'?",
            Content = "A entrada será apagada da inicialização. Um backup é guardado e você pode desfazer na tela Desfazer.",
            PrimaryButtonText = "Remover",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };

        if (await dialogo.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.RemoverCommand.ExecuteAsync(item);
        }
    }
}
