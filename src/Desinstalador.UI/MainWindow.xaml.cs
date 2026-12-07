using Desinstalador.UI.Views;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Desinstalador.UI;

public sealed partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        AplicarFundo();

        // Barra de título estendida: o conteúdo vai até o topo e "BarraTitulo" (ícone + nome) vira a área de arrastar.
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(BarraTitulo);

        // Seleciona "Programas" ao abrir (dispara SelectionChanged e navega).
        Menu.SelectedItem = Menu.MenuItems[0];
    }

    /// <summary>Navegação para a tela do assistente, chamada pela lista de programas.</summary>
    public void Navegar(Type pagina, object? parametro = null) => Conteudo.Navigate(pagina, parametro);

    /// <summary>
    /// Mica (Windows 11) acompanha o papel de parede. No Windows 10 não há Mica: usa Acrylic e, se nem isso existir,
    /// a cor de fundo do tema (senão a janela ficaria preta/transparente).
    /// </summary>
    private void AplicarFundo()
    {
        if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
        }
        else if (DesktopAcrylicController.IsSupported())
        {
            SystemBackdrop = new DesktopAcrylicBackdrop();
        }
        else if (Application.Current.Resources.TryGetValue("ApplicationPageBackgroundThemeBrush", out var fundo) && fundo is Brush pincel)
        {
            Raiz.Background = pincel;
        }
    }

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
