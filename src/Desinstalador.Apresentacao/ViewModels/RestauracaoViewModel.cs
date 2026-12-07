using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Tela "Desfazer": lista os pontos de restauração e devolve ao sistema o que foi removido.</summary>
public sealed partial class RestauracaoViewModel : ObservableObject
{
    private readonly IServicoBackup _backup;
    private readonly ILogger<RestauracaoViewModel> _log;

    public RestauracaoViewModel(IServicoBackup backup, ILogger<RestauracaoViewModel> log)
    {
        _backup = backup;
        _log = log;
    }

    public ObservableCollection<PontoRestauracao> Pontos { get; } = new();

    public ObservableCollection<string> Falhas { get; } = new();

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
            var pontos = await _backup.ListarAsync();
            Pontos.Clear();
            foreach (var p in pontos)
            {
                Pontos.Add(p);
            }

            Mensagem = Pontos.Count == 0 ? "Nenhum ponto de restauração." : string.Empty;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao listar pontos de restauração.");
            Mensagem = $"Erro ao listar: {ex.Message}";
        }
        finally
        {
            EstaOcupado = false;
        }
    }

    [RelayCommand]
    private async Task RestaurarAsync(PontoRestauracao? ponto)
    {
        if (ponto is null || EstaOcupado)
        {
            return;
        }

        EstaOcupado = true;
        Falhas.Clear();
        try
        {
            var r = await _backup.RestaurarAsync(ponto);
            foreach (var f in r.Falhas)
            {
                Falhas.Add(f);
            }

            Mensagem = r.Completa
                ? $"{r.Restaurados} item(ns) restaurado(s)."
                : $"{r.Restaurados} restaurado(s), {r.Falhas.Count} falha(s).";
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao restaurar {Id}.", ponto.Id);
            Mensagem = $"Erro ao restaurar: {ex.Message}";
        }
        finally
        {
            EstaOcupado = false;
        }
    }
}
