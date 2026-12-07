using Desinstalador.Apresentacao.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Desinstalador.UI.Views;

public sealed partial class ExclusaoSeguraPage : Page
{
    public ExclusaoSeguraViewModel ViewModel { get; } = App.Servicos.GetRequiredService<ExclusaoSeguraViewModel>();

    public ExclusaoSeguraPage()
    {
        InitializeComponent();
    }

    private async void AdicionarArquivos_Click(object sender, RoutedEventArgs e)
    {
        var seletor = new FileOpenPicker();
        seletor.FileTypeFilter.Add("*");
        Preparar(seletor);

        // Seleção múltipla: o usuário costuma triturar vários arquivos de uma vez.
        var arquivos = await seletor.PickMultipleFilesAsync();
        if (arquivos is null)
        {
            return;
        }

        foreach (var arquivo in arquivos)
        {
            ViewModel.Adicionar(arquivo.Path);
        }
    }

    private async void AdicionarPasta_Click(object sender, RoutedEventArgs e)
    {
        var seletor = new FolderPicker();
        seletor.FileTypeFilter.Add("*");
        Preparar(seletor);

        var pasta = await seletor.PickSingleFolderAsync();
        if (pasta is not null)
        {
            ViewModel.Adicionar(pasta.Path);
        }
    }

    /// <summary>Em apps desktop (sem pacote), os seletores precisam ser ligados à janela pelo HWND.</summary>
    private static void Preparar(object seletor)
    {
        if (App.JanelaPrincipal is { } janela)
        {
            InitializeWithWindow.Initialize(seletor, WindowNative.GetWindowHandle(janela));
        }
    }

    private void Tirar_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string caminho })
        {
            ViewModel.RemoverCommand.Execute(caminho);
        }
    }

    private async void Triturar_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.TriturarCommand.CanExecute(null))
        {
            return;
        }

        // Confirmação explícita: esta ação não tem desfazer.
        var dialogo = new ContentDialog
        {
            Title = $"Triturar {ViewModel.Caminhos.Count} item(ns) para sempre?",
            Content = "Os dados serão sobrescritos e apagados definitivamente. Não existe backup nem como desfazer.",
            PrimaryButtonText = "Triturar",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot,
        };

        if (await dialogo.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.TriturarCommand.ExecuteAsync(null);
        }
    }
}
