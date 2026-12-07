using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Colunas pelas quais a lista pode ser ordenada.</summary>
public enum CriterioOrdenacao
{
    Nome = 0,
    Editora = 1,
    Versao = 2,
    Tamanho = 3,
    DataInstalacao = 4,
}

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

    [ObservableProperty]
    private CriterioOrdenacao _criterio = CriterioOrdenacao.Nome;

    [ObservableProperty]
    private bool _decrescente;

    /// <summary>Programa escolhido na lista (a tela informa). Detalhes e Desinstalar só ficam ativos com um selecionado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TemSelecao))]
    private ProgramaInstalado? _programaSelecionado;

    public bool TemSelecao => ProgramaSelecionado is not null;

    /// <summary>Texto do cabeçalho: quantos programas aparecem e, se houver, o tamanho somado (ex.: "42 programas · 3,1 GB").</summary>
    [ObservableProperty]
    private string _resumo = string.Empty;

    partial void OnFiltroChanged(string value) => AplicarFiltro();

    partial void OnCriterioChanged(CriterioOrdenacao value) => AplicarFiltro();

    partial void OnDecrescenteChanged(bool value) => AplicarFiltro();

    /// <summary>Clicar na mesma coluna inverte o sentido; clicar em outra começa crescente (como o cabeçalho de uma tabela).</summary>
    [RelayCommand]
    private void OrdenarPor(CriterioOrdenacao criterio)
    {
        if (criterio == Criterio)
        {
            Decrescente = !Decrescente;
        }
        else
        {
            // Atribuição única de cada propriedade dispara AplicarFiltro; Decrescente primeiro evita ordenar duas vezes à toa.
            Decrescente = false;
            Criterio = criterio;
        }
    }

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
        var filtrados = _todos.Where(programa => termo.Length == 0
            || programa.Nome.Contains(termo, StringComparison.CurrentCultureIgnoreCase)
            || (programa.Editora?.Contains(termo, StringComparison.CurrentCultureIgnoreCase) ?? false));

        foreach (var programa in Ordenar(filtrados))
        {
            Programas.Add(programa);
        }

        Resumo = MontarResumo(Programas, _todos.Count);
    }

    /// <summary>"1 programa", "42 programas · 3,1 GB" ou, com filtro, "3 de 42 programas · 120 MB".</summary>
    public static string MontarResumo(IReadOnlyCollection<ProgramaInstalado> visiveis, int total)
    {
        var quantidade = visiveis.Count == total
            ? $"{total} {(total == 1 ? "programa" : "programas")}"
            : $"{visiveis.Count} de {total} {(total == 1 ? "programa" : "programas")}";

        var kb = visiveis.Sum(p => p.TamanhoEstimadoKb is > 0 ? p.TamanhoEstimadoKb.Value : 0);
        return kb > 0 ? $"{quantidade} · {DetalhesProgramaViewModel.FormatarTamanho(kb)}" : quantidade;
    }

    /// <summary>
    /// Ordena pelo critério escolhido. Regras: itens SEM o dado (ex.: sem tamanho) ficam sempre no fim, nos dois sentidos;
    /// empates desfazem-se pelo nome, para a ordem ser estável e previsível a cada atualização.
    /// </summary>
    private IEnumerable<ProgramaInstalado> Ordenar(IEnumerable<ProgramaInstalado> origem)
    {
        var textos = StringComparer.CurrentCultureIgnoreCase;
        var comNome = (IOrderedEnumerable<ProgramaInstalado> o) => o.ThenBy(p => p.Nome, textos);

        var lista = Criterio switch
        {
            CriterioOrdenacao.Editora => OrdenarComNulos(origem, p => string.IsNullOrWhiteSpace(p.Editora) ? null : p.Editora, textos),
            CriterioOrdenacao.Versao => OrdenarComNulos(origem, p => ChaveVersao(p.Versao), Comparer<(int, int, int, int)?>.Default),
            CriterioOrdenacao.Tamanho => OrdenarComNulos(origem, p => p.TamanhoEstimadoKb, Comparer<long?>.Default),
            CriterioOrdenacao.DataInstalacao => OrdenarComNulos(origem, p => p.DataInstalacao, Comparer<DateOnly?>.Default),
            _ => OrdenarComNulos(origem, p => p.Nome, textos),
        };

        // O desempate por nome vale sempre crescente, independentemente do sentido escolhido.
        return comNome(lista);
    }

    private IOrderedEnumerable<ProgramaInstalado> OrdenarComNulos<TChave>(
        IEnumerable<ProgramaInstalado> origem, Func<ProgramaInstalado, TChave?> chave, IComparer<TChave?> comparador)
    {
        // 1º nível: "tem dado" antes de "não tem" (sempre); 2º nível: o dado, no sentido pedido.
        var ordenado = origem.OrderBy(p => chave(p) is null ? 1 : 0);
        return Decrescente
            ? ordenado.ThenByDescending(chave, comparador)
            : ordenado.ThenBy(chave, comparador);
    }

    /// <summary>Converte "1.10.2" em números comparáveis (para 1.10 vir DEPOIS de 1.9, o que a ordem de texto erra).</summary>
    public static (int, int, int, int)? ChaveVersao(string? versao)
    {
        if (string.IsNullOrWhiteSpace(versao))
        {
            return null;
        }

        var partes = new int[4];
        var textos = versao.Split(new[] { '.', '-', '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < 4 && i < textos.Length; i++)
        {
            // Só os dígitos iniciais ("2b" -> 2); sem dígitos conta 0.
            var digitos = new string(textos[i].TakeWhile(char.IsDigit).ToArray());
            partes[i] = int.TryParse(digitos, out var n) ? n : 0;
        }

        return (partes[0], partes[1], partes[2], partes[3]);
    }
}
