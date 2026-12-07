using Desinstalador.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Desinstalador.UI;

public sealed partial class MainWindow : Window
{
    public ProgramasViewModel ViewModel { get; }

    public MainWindow()
    {
        ViewModel = App.Servicos.GetRequiredService<ProgramasViewModel>();

        InitializeComponent();

        // Mica: fundo translúcido do Windows 11, que acompanha o papel de parede.
        SystemBackdrop = new MicaBackdrop();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(BarraTitulo);
    }

    private async void Raiz_Loaded(object sender, RoutedEventArgs e)
    {
        // Carrega a lista assim que a janela aparece. O comando já trata erros e não lança exceção.
        await ViewModel.CarregarCommand.ExecuteAsync(null);
    }
}
