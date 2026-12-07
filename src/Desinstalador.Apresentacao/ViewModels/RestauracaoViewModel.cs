using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Tela "Desfazer": lista os pontos de restauração e devolve ao sistema o que foi removido.</summary>
public sealed partial class RestauracaoViewModel : ObservableObject
{
    private readonly IServicoBackup _backup;
    private readonly ILogger<RestauracaoViewModel> _log;
    private readonly ExpiracaoBackups? _expiracao;

    public RestauracaoViewModel(IServicoBackup backup, ILogger<RestauracaoViewModel> log, ExpiracaoBackups? expiracao = null)
    {
        _backup = backup;
        _log = log;
        _expiracao = expiracao;
    }

    /// <summary>Política usada por "Limpar antigos". Ajustável (a tela pode oferecer o prazo).</summary>
    public PoliticaExpiracao Politica { get; set; } = PoliticaExpiracao.Padrao;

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

    /// <summary>Apaga UM ponto de restauração (não dá para desfazer depois). A tela confirma antes de chamar.</summary>
    [RelayCommand]
    private async Task ExcluirAsync(PontoRestauracao? ponto)
    {
        if (ponto is null || EstaOcupado)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            await _backup.ExcluirAsync(ponto);
            Mensagem = "Ponto de restauração excluído.";
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao excluir {Id}.", ponto.Id);
            Mensagem = $"Erro ao excluir: {ex.Message}";
        }
        finally
        {
            EstaOcupado = false;
        }

        var aviso = Mensagem;
        await CarregarAsync();
        Mensagem = aviso;
    }

    /// <summary>Apaga os pontos que passaram do prazo, sempre mantendo os mais recentes.</summary>
    [RelayCommand]
    private async Task LimparAntigosAsync()
    {
        if (_expiracao is null || EstaOcupado)
        {
            return;
        }

        EstaOcupado = true;
        try
        {
            var r = await _expiracao.ExpirarAsync(Politica);
            Falhas.Clear();
            foreach (var f in r.Falhas)
            {
                Falhas.Add(f);
            }

            Mensagem = r.Excluidos == 0 && !r.TeveFalhas
                ? "Nenhum ponto antigo para limpar."
                : $"{r.Excluidos} ponto(s) antigo(s) excluído(s)" + (r.TeveFalhas ? $", {r.Falhas.Count} falha(s)." : ".");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Falha ao limpar backups antigos.");
            Mensagem = $"Erro ao limpar: {ex.Message}";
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
