using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Desinstalador.UI.Controles;

/// <summary>
/// Ícone 32x32 de um programa da lista. Mostra um ícone genérico (Segoe Fluent Icons) na hora e troca pelo ícone real
/// quando ele termina de carregar (em segundo plano, com cache). Sem ícone ou com erro, o genérico fica.
/// </summary>
/// <remarks>
/// A lista recicla as linhas ao rolar: por isso, ao terminar a carga, confere se a linha ainda é do mesmo programa
/// antes de trocar a imagem (senão um ícone "atrasado" apareceria no programa errado).
/// </remarks>
public sealed class IconePrograma : Grid
{
    public static readonly DependencyProperty CaminhoProperty = DependencyProperty.Register(
        nameof(Caminho), typeof(string), typeof(IconePrograma), new PropertyMetadata(null, (d, _) => ((IconePrograma)d).Atualizar()));

    private readonly FontIcon _generico;
    private readonly Image _imagem;

    public IconePrograma()
    {
        Width = 32;
        Height = 32;

        _generico = new FontIcon
        {
            Glyph = "\uECAA", // AppIconDefault (Segoe Fluent Icons / MDL2)
            FontSize = 24,
            Opacity = 0.75,
        };
        _imagem = new Image
        {
            Width = 32,
            Height = 32,
            Stretch = Stretch.Uniform,
            Visibility = Visibility.Collapsed,
        };

        Children.Add(_generico);
        Children.Add(_imagem);
    }

    /// <summary>Valor bruto de DisplayIcon do programa (pode ser nulo).</summary>
    public string? Caminho
    {
        get => (string?)GetValue(CaminhoProperty);
        set => SetValue(CaminhoProperty, value);
    }

    private async void Atualizar()
    {
        var pedido = Caminho;
        MostrarGenerico();

        if (string.IsNullOrWhiteSpace(pedido))
        {
            return;
        }

        try
        {
            var fonte = await ServicoIcones.ObterAsync(pedido);

            // A linha pode ter sido reciclada para outro programa enquanto carregava.
            if (fonte is null || !string.Equals(pedido, Caminho, StringComparison.Ordinal))
            {
                return;
            }

            _imagem.Source = fonte;
            _imagem.Visibility = Visibility.Visible;
            _generico.Visibility = Visibility.Collapsed;
        }
        catch (Exception)
        {
            // async void não pode deixar exceção escapar (derrubaria o app); fica o ícone genérico.
            MostrarGenerico();
        }
    }

    private void MostrarGenerico()
    {
        _imagem.Source = null;
        _imagem.Visibility = Visibility.Collapsed;
        _generico.Visibility = Visibility.Visible;
    }
}
