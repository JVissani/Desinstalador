using CommunityToolkit.Mvvm.ComponentModel;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Um resto na tela de revisão: o item classificado + o estado da caixa de seleção.</summary>
public sealed partial class ResiduoItemViewModel : ObservableObject
{
    private bool _selecionado;

    public ResiduoItemViewModel(ItemResidual item)
    {
        Item = item;
        // Regra de segurança aplicada AQUI e não só na tela: protegido nunca nasce marcado.
        _selecionado = item.PodeSerRemovido && item.SelecionadoPorPadrao;
    }

    public ItemResidual Item { get; }

    public string Caminho => Item.Caminho;

    public TipoResiduo Tipo => Item.Tipo;

    public NivelSeguranca Nivel => Item.Nivel;

    /// <summary>Habilita/desabilita a caixa na tela. Protegidos aparecem (transparência), mas travados.</summary>
    public bool PodeSelecionar => Item.PodeSerRemovido;

    /// <summary>Por que o classificador chegou a este nível — mostrado como dica para o usuário decidir.</summary>
    public string Motivos => string.Join(Environment.NewLine, Item.Motivos);

    public bool Selecionado
    {
        get => _selecionado;
        // Ignora silenciosamente tentativas de marcar um protegido (ex.: "selecionar todos").
        set => SetProperty(ref _selecionado, value && PodeSelecionar);
    }
}
