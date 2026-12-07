namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>
/// Textos curtos de cada linha da lista de programas (a tela chama via x:Bind). Dado ausente vira texto vazio,
/// para a linha não mostrar "—" solto; a tela de detalhes continua mostrando "—".
/// </summary>
public static class FormatoLista
{
    /// <summary>"Acme · 1.2", só "Acme", só "1.2" ou vazio.</summary>
    public static string EditoraVersao(string? editora, string? versao)
    {
        var partes = new[] { editora?.Trim(), versao?.Trim() }.Where(t => !string.IsNullOrEmpty(t));
        return string.Join(" · ", partes);
    }

    public static string Tamanho(long? kb)
        => kb is > 0 ? DetalhesProgramaViewModel.FormatarTamanho(kb) : string.Empty;

    public static string Data(DateOnly? data)
        => data is { } d ? $"{d.Day:00}/{d.Month:00}/{d.Year:0000}" : string.Empty;
}
