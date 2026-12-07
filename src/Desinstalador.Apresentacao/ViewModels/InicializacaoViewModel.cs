using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Inicializacao;
using Desinstalador.Core.Limpeza;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Uma linha da lista de inicialização.</summary>
public sealed partial class ItemInicializacaoViewModel : ObservableObject
{
    public ItemInicializacaoViewModel(EntradaInicializacao entrada)
    {
        Entrada = entrada;
        _habilitada = entrada.Habilitada;
    }

    public EntradaInicializacao Entrada { get; }

    public string Nome => Entrada.Nome;

    public string Comando => Entrada.Comando;

    /// <summary>Texto curto da origem para a tela.</summary>
    public string OrigemTexto => Entrada.Origem switch
    {
        OrigemInicializacao.RegistroUsuario => "Usuário atual",
        OrigemInicializacao.RegistroMaquina => "Todos os usuários",
        OrigemInicializacao.RegistroMaquina32 => "Todos os usuários (32 bits)",
        OrigemInicializacao.PastaUsuario => "Pasta Inicializar (usuário)",
        _ => "Pasta Inicializar (todos)",
    };

    /// <summary>Aviso exibido quando a entrada não pode ser mexida pelo app.</summary>
    public string? Aviso => Entrada.Protegida
        ? "Item do Windows: protegido contra alterações."
        : Entrada.RequerAdministrador ? "Alterar exige administrador." : null;

    public bool PodeAlterar => !Entrada.Protegida;

    [ObservableProperty]
    private bool _habilitada;
}

/// <summary>Tela "Inicialização": lista, ativa/desativa (reversível) e remove (com backup) os programas que abrem com o Windows.</summary>
public sealed partial class InicializacaoViewModel : ObservableObject
{
    private readonly IGerenciadorInicializacao _gerenciador;
    private readonly ServicoLimpezaResiduos _limpeza;
    private readonly ILogger<InicializacaoViewModel> _log;

    public InicializacaoViewModel(IGerenciadorInicializacao gerenciador, ServicoLimpezaResiduos limpeza, ILogger<InicializacaoViewModel> log)
    {
        _gerenciador = gerenciador;
        _limpeza = limpeza;
        _log = log;
    }

    public ObservableCollection<ItemInicializacaoViewModel> Itens { get; } = new();

    [ObservableProperty]
    private bool _estaOcupado;

    [ObservableProperty]
    private string _mensagem = string.Empty;

    [RelayCommand]
    private async Task CarregarAsync()
    {
        EstaOcupado = true;
        try
        {
            // Ler registro e pastas é E/S: fora da thread da tela para não travar a interface.
            var lista = await Task.Run(() => _gerenciador.Listar());
            Itens.Clear();
            foreach (var e in lista)
            {
                Itens.Add(new ItemInicializacaoViewModel(e));
            }

            Mensagem = Itens.Count == 0 ? "Nenhum programa inicia automaticamente." : string.Empty;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao listar a inicialização.");
            Mensagem = $"Erro ao listar: {ex.Message}";
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    /// <summary>Liga/desliga o item. Em caso de erro (ex.: sem administrador) a lista é recarregada para a chave voltar ao estado real.</summary>
    public async Task DefinirHabilitadaAsync(ItemInicializacaoViewModel item, bool habilitada)
    {
        if (item.Habilitada == habilitada && item.Entrada.Habilitada == habilitada)
        {
            return;
        }

        try
        {
            await Task.Run(() => _gerenciador.DefinirHabilitada(item.Entrada, habilitada));
            item.Habilitada = habilitada;
            Mensagem = $"'{item.Nome}' {(habilitada ? "vai iniciar" : "não vai mais iniciar")} com o Windows.";
            await CarregarAsync();   // relê o estado real do sistema
            Mensagem = $"'{item.Nome}' {(habilitada ? "vai iniciar" : "não vai mais iniciar")} com o Windows.";
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Falha ao alterar a inicialização de {Nome}", item.Nome);
            await CarregarAsync();
            Mensagem = $"Não foi possível alterar '{item.Nome}': {ex.Message}";
        }
    }

    /// <summary>Remove a entrada de vez. Passa pelo backup (dá para desfazer na tela "Desfazer").</summary>
    [RelayCommand]
    private async Task RemoverAsync(ItemInicializacaoViewModel? item)
    {
        if (item is null || !item.Entrada.PodeRemover)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            var residuo = _gerenciador.ParaItemResidual(item.Entrada);
            var r = await _limpeza.LimparAsync($"Inicialização: {item.Nome}", new[] { residuo });

            Mensagem = r.BackupFalhou
                ? $"Nada foi removido: o backup falhou ({r.ErroBackup})."
                : r.Remocao.TeveFalhas
                    ? $"Não foi possível remover '{item.Nome}': {r.Remocao.Falhas[0].Erro}"
                    : $"'{item.Nome}' foi removido. Você pode desfazer na tela \"Desfazer\".";
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao remover a entrada de inicialização {Nome}", item.Nome);
            Mensagem = $"Erro ao remover: {ex.Message}";
        }
        finally
        {
            EstaOcupado = false;
        }

        var aviso = Mensagem;
        await CarregarAsync();
        Mensagem = aviso;
    }
}
