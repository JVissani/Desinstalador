using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>
/// Estado e comandos da tela "Programas instalados" (padrão MVVM: a tela só exibe; a lógica fica aqui).
/// </summary>
public sealed partial class ProgramasViewModel : ObservableObject
{
    private readonly IProvedorProgramas _provedor;
    private readonly ILogger<ProgramasViewModel> _log;

    // Lista completa em memória; "Programas" é a visão já filtrada que a tela mostra.
    private IReadOnlyList<ProgramaInstalado> _todos = Array.Empty<ProgramaInstalado>();

    public ProgramasViewModel(IProvedorProgramas provedor, ILogger<ProgramasViewModel> log)
    {
        _provedor = provedor;
        _log = log;
    }

    public ObservableCollection<ProgramaInstalado> Programas { get; } = new();

    /// <summary>Lista completa (sem filtro). A classificação usa as "outras" instalações para não apagar o que é compartilhado.</summary>
    public IReadOnlyList<ProgramaInstalado> Todos => _todos;

    [ObservableProperty]
    private string _filtro = string.Empty;

    [ObservableProperty]
    private bool _estaCarregando;

    partial void OnFiltroChanged(string value) => AplicarFiltro();

    [RelayCommand]
    private async Task CarregarAsync()
    {
        EstaCarregando = true;
        try
        {
            _todos = await _provedor.ListarAsync();
            AplicarFiltro();
        }
        catch (Exception ex)
        {
            // Nunca deixamos uma exceção escapar de um comando assíncrono: ela derrubaria o aplicativo.
            _log.LogError(ex, "Falha ao carregar a lista de programas instalados.");
        }
        finally
        {
            EstaCarregando = false;
        }
    }

    private void AplicarFiltro()
    {
        Programas.Clear();

        var termo = Filtro.Trim();
        foreach (var programa in _todos)
        {
            if (termo.Length == 0
                || programa.Nome.Contains(termo, StringComparison.CurrentCultureIgnoreCase)
                || (programa.Editora?.Contains(termo, StringComparison.CurrentCultureIgnoreCase) ?? false))
            {
                Programas.Add(programa);
            }
        }
    }
}
