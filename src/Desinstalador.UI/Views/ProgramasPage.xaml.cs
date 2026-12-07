using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Desinstalador.UI.Views;

public sealed partial class ProgramasPage : Page
{
    public ProgramasViewModel ViewModel { get; }

    public ProgramasPage()
    {
        ViewModel = App.Servicos.GetRequiredService<ProgramasViewModel>();
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            // Só carrega na primeira vez (a página fica em cache); "Atualizar" recarrega sob demanda.
            if (ViewModel.Todos.Count == 0)
            {
                await ViewModel.CarregarCommand.ExecuteAsync(null);
            }
        };
    }

    private void Lista_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Detalhes/Desinstalar seguem ViewModel.TemSelecao (binding): sem programa selecionado, ficam desativados.
        ViewModel.ProgramaSelecionado = Lista.SelectedItem as ProgramaInstalado;
    }

    private void Desinstalar_Click(object sender, RoutedEventArgs e) => Abrir(typeof(FluxoPage));

    private void Detalhes_Click(object sender, RoutedEventArgs e) => Abrir(typeof(DetalhesPage));

    // Clique duplo = olhar os detalhes primeiro (mais seguro do que já abrir o assistente de remoção).
    private void Lista_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e) => Abrir(typeof(DetalhesPage));

    private void Abrir(Type pagina)
    {
        if (Lista.SelectedItem is not ProgramaInstalado programa)
        {
            return;
        }

        // A lista completa vai junto: o classificador usa as OUTRAS instalações para não tratar como resto
        // algo que outro programa instalado ainda usa.
        var outros = ViewModel.Todos.Where(p => p.Id != programa.Id).ToList();
        Frame.Navigate(pagina, new ParametroFluxo(programa, outros));
    }

    private void Ordem_Changed(object sender, SelectionChangedEventArgs e)
    {
        // Só troca o critério; o sentido é do botão "Decrescente". Evita o OrdenarPor, que inverteria o sentido ao reselecionar.
        if (SeletorOrdem.SelectedItem is ComboBoxItem { Tag: string tag }
            && Enum.TryParse<CriterioOrdenacao>(tag, out var criterio))
        {
            ViewModel.Criterio = criterio;
        }
    }
}
