using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>
/// Tela "Exclusão segura": o usuário monta uma lista de arquivos/pastas e eles são sobrescritos e apagados de vez.
/// </summary>
/// <remarks>
/// IRREVERSÍVEL: nada aqui passa pelo backup. A tela precisa confirmar antes de chamar <see cref="TriturarCommand"/>.
/// </remarks>
public sealed partial class ExclusaoSeguraViewModel : ObservableObject
{
    private readonly ITrituradorArquivos _triturador;
    private readonly ILogger<ExclusaoSeguraViewModel> _log;
    private readonly Action<Action> _despachar;

    public ExclusaoSeguraViewModel(ITrituradorArquivos triturador, ILogger<ExclusaoSeguraViewModel> log, Action<Action>? despachar = null)
    {
        _triturador = triturador;
        _log = log;

        // O progresso chega de thread de trabalho; propriedades da tela só mudam na thread da interface.
        var contexto = SynchronizationContext.Current;
        _despachar = despachar ?? (acao =>
        {
            if (contexto is null)
            {
                acao();
            }
            else
            {
                contexto.Post(_ => acao(), null);
            }
        });
    }

    public ObservableCollection<string> Caminhos { get; } = new();

    public ObservableCollection<string> Falhas { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TriturarCommand))]
    private bool _estaOcupado;

    [ObservableProperty]
    private string _mensagem = string.Empty;

    [ObservableProperty]
    private double _percentual;

    /// <summary>Adiciona à lista (sem repetir). Devolve false se o caminho é vazio ou já estava na lista.</summary>
    public bool Adicionar(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || Caminhos.Contains(caminho, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        Caminhos.Add(caminho);
        TriturarCommand.NotifyCanExecuteChanged();
        return true;
    }

    [RelayCommand]
    private void Remover(string? caminho)
    {
        if (caminho is not null && Caminhos.Remove(caminho))
        {
            TriturarCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private void Limpar()
    {
        Caminhos.Clear();
        Falhas.Clear();
        Mensagem = string.Empty;
        Percentual = 0;
        TriturarCommand.NotifyCanExecuteChanged();
    }

    private bool PodeTriturar() => !EstaOcupado && Caminhos.Count > 0;

    [RelayCommand(CanExecute = nameof(PodeTriturar))]
    private async Task TriturarAsync()
    {
        EstaOcupado = true;
        Falhas.Clear();
        Percentual = 0;
        Mensagem = "Triturando...";
        try
        {
            var progresso = new ProgressoDireto<ProgressoItem>(p => _despachar(() =>
            {
                Percentual = p.Total == 0 ? 0 : 100.0 * (p.Estado == EstadoItem.Iniciado ? p.Indice - 1 : p.Indice) / p.Total;
            }));

            var r = await _triturador.TriturarAsync(Caminhos.ToList(), default, progresso);

            foreach (var f in r.Falhas)
            {
                Falhas.Add($"{f.Caminho}: {f.Erro}");
            }

            Mensagem = r.TeveFalhas
                ? $"{r.Arquivos} arquivo(s) triturado(s), {r.Falhas.Count} falha(s)."
                : $"{r.Arquivos} arquivo(s) triturado(s) com segurança.";
            Percentual = 100;

            // Mantém na lista só o que falhou, para o usuário poder tentar de novo ou revisar.
            var falharam = r.Falhas.Select(f => f.Caminho).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var i = Caminhos.Count - 1; i >= 0; i--)
            {
                if (!falharam.Contains(Caminhos[i]))
                {
                    Caminhos.RemoveAt(i);
                }
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha na exclusão segura.");
            Mensagem = $"Erro na exclusão segura: {ex.Message}";
        }
        finally
        {
            EstaOcupado = false;
        }
    }
}
