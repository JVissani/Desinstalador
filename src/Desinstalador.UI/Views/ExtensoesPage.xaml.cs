using System.Diagnostics;
using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Extensoes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Desinstalador.UI.Views;

public sealed partial class ExtensoesPage : Page
{
    public ExtensoesViewModel ViewModel { get; } = App.Servicos.GetRequiredService<ExtensoesViewModel>();

    public ExtensoesPage()
    {
        InitializeComponent();
        Loaded += async (_, _) => await ViewModel.CarregarCommand.ExecuteAsync(null);
    }

    private void Abrir_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ItemExtensaoViewModel item })
        {
            return;
        }

        try
        {
            // ShellExecute encontra o navegador pelo registro "App Paths"; os dois argumentos são fixos (nunca vêm de texto do usuário).
            Process.Start(new ProcessStartInfo(
                GerenciamentoNavegador.Executavel(item.Extensao.Navegador),
                GerenciamentoNavegador.PaginaDeExtensoes(item.Extensao.Navegador))
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            ViewModel.Mensagem = $"Não foi possível abrir o navegador: {ex.Message}";
        }
    }
}
