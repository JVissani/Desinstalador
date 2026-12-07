using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Desinstalador.UI.Views;

public sealed partial class FluxoPage : Page
{
    public FluxoDesinstalacaoViewModel ViewModel { get; }

    public FluxoPage()
    {
        ViewModel = App.Servicos.GetRequiredService<FluxoDesinstalacaoViewModel>();
        InitializeComponent();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is ParametroFluxo p)
        {
            ViewModel.Iniciar(p.Programa, p.Outros);
        }
    }

    private void Modos_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Modos.SelectedItem is RadioButton { Tag: string tag } && Enum.TryParse<ModoDesinstalacao>(tag, out var modo))
        {
            ViewModel.Modo = modo;
        }
    }

    /// <summary>
    /// Confirmação ANTES de remover: a ação é a mais destrutiva do app. Itens "Avançado" ganham um aviso extra.
    /// (O backup automático torna reversível, mas o usuário deve saber o que está acontecendo.)
    /// </summary>
    private async void Remover_Click(object sender, RoutedEventArgs e)
    {
        var aviso = ViewModel.TemItensAvancadosSelecionados
            ? "\n\nAtenção: há itens do nível Avançado marcados. Remova-os só se tiver certeza do que são."
            : string.Empty;

        var dialogo = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Remover itens selecionados?",
            Content = $"{ViewModel.TotalSelecionado} item(ns) serão removidos. Um backup é criado antes; você poderá desfazer.{aviso}",
            PrimaryButtonText = "Remover",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
        };

        if (await dialogo.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.RemoverSelecionadosCommand.ExecuteAsync(null);
        }
    }

    private void Voltar_Click(object sender, RoutedEventArgs e)
    {
        // Durante uma operação o usuário precisa cancelar primeiro (evita abandonar uma remoção no meio).
        if (!ViewModel.EstaOcupado && Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }
}
