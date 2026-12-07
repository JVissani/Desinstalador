using CommunityToolkit.Mvvm.ComponentModel;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Uma linha da lista de progresso: o item e o que está acontecendo com ele agora.</summary>
public sealed partial class ItemProgressoViewModel : ObservableObject
{
    public ItemProgressoViewModel(ItemResidual item)
    {
        Item = item;
    }

    public ItemResidual Item { get; }

    public string Caminho => Item.Caminho;

    public TipoResiduo Tipo => Item.Tipo;

    [ObservableProperty]
    private string _situacao = "Aguardando";

    /// <summary>Motivo da falha (vazio quando não falhou).</summary>
    [ObservableProperty]
    private string _erro = string.Empty;

    [ObservableProperty]
    private bool _falhou;

    [ObservableProperty]
    private bool _removido;

    /// <summary>Verdadeiro enquanto este item está sendo processado (a tela pode destacar a linha).</summary>
    [ObservableProperty]
    private bool _emAndamento;

    /// <summary>O arquivo estava em uso: o Windows o apagará no próximo reinício.</summary>
    [ObservableProperty]
    private bool _agendado;

    public bool Corresponde(ProgressoItem progresso)
        => progresso.Tipo == Item.Tipo && string.Equals(progresso.Caminho, Item.Caminho, StringComparison.OrdinalIgnoreCase);

    /// <summary>Atualiza a linha com o passo recebido (ver <see cref="ProgressoItem"/>).</summary>
    public void Aplicar(ProgressoItem p)
    {
        EmAndamento = p.Estado == EstadoItem.Iniciado;

        switch (p.Fase, p.Estado)
        {
            case (FaseLimpeza.Backup, EstadoItem.Iniciado):
                Situacao = "Salvando backup…";
                break;
            case (FaseLimpeza.Backup, EstadoItem.Concluido):
                Situacao = "Backup salvo";
                break;
            case (FaseLimpeza.Backup, EstadoItem.Falhou):
                Situacao = "Falha no backup";
                Falhou = true;
                break;
            case (FaseLimpeza.Remocao, EstadoItem.Iniciado):
                Situacao = "Removendo…";
                break;
            case (FaseLimpeza.Remocao, EstadoItem.Concluido):
                Situacao = "Removido";
                Removido = true;
                break;
            case (FaseLimpeza.Remocao, EstadoItem.AgendadoNoReinicio):
                Situacao = "Em uso: será removido ao reiniciar";
                Agendado = true;
                break;
            default:
                Situacao = "Não removido";
                Falhou = true;
                break;
        }

        if (p.Estado == EstadoItem.Falhou)
        {
            Erro = p.Erro ?? string.Empty;
        }
    }
}
