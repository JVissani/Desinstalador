using System.Diagnostics;
using Desinstalador.Apresentacao.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Desinstalador.UI.Views;

public sealed partial class DetalhesPage : Page
{
    public DetalhesProgramaViewModel ViewModel { get; }

    public DetalhesPage()
    {
        ViewModel = App.Servicos.GetRequiredService<DetalhesProgramaViewModel>();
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

    private void Desinstalar_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ParaAssistente is { } parametro)
        {
            Frame.Navigate(typeof(FluxoPage), parametro);
        }
    }

    private void Voltar_Click(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack)
        {
            Frame.GoBack();
        }
    }

    private async void AbrirPasta_Click(object sender, RoutedEventArgs e)
    {
        var pasta = ViewModel.LocalInstalacao;

        // O registro pode apontar para uma pasta que já não existe (instalação quebrada); avisamos em vez de falhar calado.
        if (string.IsNullOrWhiteSpace(pasta) || !Directory.Exists(pasta))
        {
            await new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Pasta não encontrada",
                Content = "A pasta de instalação registrada não existe mais neste computador.",
                CloseButtonText = "OK",
            }.ShowAsync();
            return;
        }

        // Sem shell para interpretar o caminho: o Explorer recebe o caminho entre aspas como argumento único.
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{pasta}\"") { UseShellExecute = false });
    }
}
