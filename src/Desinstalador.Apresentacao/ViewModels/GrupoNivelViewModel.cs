using System.Collections.ObjectModel;
using System.ComponentModel;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Grupo de restos de um mesmo nível de segurança (um "cabeçalho" na tela de revisão).</summary>
public sealed class GrupoNivelViewModel
{
    public GrupoNivelViewModel(NivelSeguranca nivel, IEnumerable<ResiduoItemViewModel> itens)
    {
        Nivel = nivel;
        Itens = new ObservableCollection<ResiduoItemViewModel>(itens);
    }

    public NivelSeguranca Nivel { get; }

    public ObservableCollection<ResiduoItemViewModel> Itens { get; }

    public string Titulo => Nivel switch
    {
        NivelSeguranca.Seguro => "Seguro",
        NivelSeguranca.Moderado => "Moderado",
        NivelSeguranca.Avancado => "Avançado",
        _ => "Protegido",
    };

    public string Descricao => Nivel switch
    {
        NivelSeguranca.Seguro => "Pertencem claramente ao programa. Marcados por padrão.",
        NivelSeguranca.Moderado => "Provavelmente do programa, mas confira antes de remover.",
        NivelSeguranca.Avancado => "Menos certeza (ex.: só a editora coincide). Remova só se souber o que é.",
        _ => "Áreas do sistema ou de outros programas. Nunca são removidos.",
    };

    /// <summary>Protegidos começam recolhidos: são só informativos e não devem distrair da revisão.</summary>
    public bool ExpandidoPorPadrao => Nivel != NivelSeguranca.Protegido;

    public string Resumo => $"{Titulo} ({Itens.Count})";

    /// <summary>Marca/desmarca todos os itens removíveis do grupo; protegidos continuam intocados.</summary>
    public void DefinirTodos(bool selecionado)
    {
        foreach (var item in Itens)
        {
            item.Selecionado = selecionado;
        }
    }
}
