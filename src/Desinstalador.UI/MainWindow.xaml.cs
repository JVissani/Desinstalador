using Desinstalador.UI.Views;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Desinstalador.UI;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Mica: fundo translúcido do Windows 11, que acompanha o papel de parede.
        SystemBackdrop = new MicaBackdrop();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(BarraTitulo);

        // Seleciona "Programas" ao abrir (dispara SelectionChanged e navega).
        Menu.SelectedItem = Menu.MenuItems[0];
    }

    /// <summary>Navegação para a tela do assistente, chamada pela lista de programas.</summary>
    public void Navegar(Type pagina, object? parametro = null) => Conteudo.Navigate(pagina, parametro);

    private void Menu_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string tag })
        {
            var pagina = tag switch
            {
                "desfazer" => typeof(RestauracaoPage),
                "monitor" => typeof(MonitorPage),
                "triturar" => typeof(ExclusaoSeguraPage),
                "extensoes" => typeof(ExtensoesPage),
                "inicializacao" => typeof(InicializacaoPage),
                _ => typeof(ProgramasPage),
            };
            Conteudo.Navigate(pagina);
        }
    }
}
