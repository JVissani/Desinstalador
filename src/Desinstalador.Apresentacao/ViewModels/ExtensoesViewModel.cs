using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Extensoes;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Uma extensão na lista, com textos prontos para a tela.</summary>
public sealed class ItemExtensaoViewModel
{
    public ItemExtensaoViewModel(ExtensaoNavegador extensao) => Extensao = extensao;

    public ExtensaoNavegador Extensao { get; }

    public string Nome => Extensao.Nome;

    public string Detalhe => $"{GerenciamentoNavegador.NomeAmigavel(Extensao.Navegador)} · perfil {Extensao.Perfil}"
                             + (Extensao.Versao is null ? string.Empty : $" · v{Extensao.Versao}")
                             + (Extensao.Habilitada ? string.Empty : " · desativada");

    public string RiscoTexto => Extensao.Risco switch
    {
        RiscoExtensao.Alto => "Risco alto: acessa todos os sites e dados sensíveis",
        RiscoExtensao.Medio => "Risco médio: permissões amplas",
        _ => "Risco baixo",
    };
}

/// <summary>Tela "Extensões de navegador": lista somente leitura, com atalho para a página de extensões do navegador.</summary>
public sealed partial class ExtensoesViewModel : ObservableObject
{
    private readonly IProvedorExtensoes _provedor;
    private readonly ILogger<ExtensoesViewModel> _log;
    private IReadOnlyList<ExtensaoNavegador> _todas = Array.Empty<ExtensaoNavegador>();

    public ExtensoesViewModel(IProvedorExtensoes provedor, ILogger<ExtensoesViewModel> log)
    {
        _provedor = provedor;
        _log = log;
    }

    public ObservableCollection<ItemExtensaoViewModel> Itens { get; } = new();

    [ObservableProperty]
    private bool _estaOcupado;

    [ObservableProperty]
    private string _mensagem = string.Empty;

    /// <summary>Mostra só as de risco médio/alto (útil para uma "faxina" rápida).</summary>
    [ObservableProperty]
    private bool _somenteArriscadas;

    partial void OnSomenteArriscadasChanged(bool value) => Aplicar();

    [RelayCommand]
    private async Task CarregarAsync()
    {
        EstaOcupado = true;
        try
        {
            _todas = await _provedor.ListarAsync();
            Aplicar();
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao listar extensões.");
            Mensagem = $"Erro ao listar: {ex.Message}";
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    private void Aplicar()
    {
        Itens.Clear();

        // Mais arriscadas primeiro: é o que o usuário quer revisar antes.
        foreach (var e in _todas
                     .Where(e => !SomenteArriscadas || e.Risco != RiscoExtensao.Baixo)
                     .OrderByDescending(e => e.Risco)
                     .ThenBy(e => e.Nome, StringComparer.CurrentCultureIgnoreCase))
        {
            Itens.Add(new ItemExtensaoViewModel(e));
        }

        Mensagem = Itens.Count == 0
            ? (SomenteArriscadas ? "Nenhuma extensão arriscada encontrada." : "Nenhuma extensão encontrada nos navegadores suportados.")
            : $"{Itens.Count} extensão(ões).";
    }
}
