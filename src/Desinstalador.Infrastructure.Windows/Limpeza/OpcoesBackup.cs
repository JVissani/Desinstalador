namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>Parâmetros do backup. Tudo ajustável; nada fixo no código.</summary>
public sealed record OpcoesBackup
{
    /// <summary>Pasta onde cada ponto de restauração vira uma subpasta (uma por backup).</summary>
    public string PastaRaiz { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Desinstalador", "Backups");

    /// <summary>
    /// Tamanho máximo (em bytes) de arquivos copiados em UM backup. Padrão: 2 GiB.
    /// Se for ultrapassado, o backup FALHA e nada é removido — melhor recusar do que apagar sem ter como desfazer.
    /// </summary>
    public long LimiteBytes { get; init; } = 2L * 1024 * 1024 * 1024;

    /// <summary>Máximo de chaves exportadas por item de registro (evita exportar uma árvore gigante sem querer).</summary>
    public int LimiteChavesRegistro { get; init; } = 50_000;

    /// <summary>Profundidade máxima de subchaves exportadas.</summary>
    public int ProfundidadeMaximaRegistro { get; init; } = 64;

    /// <summary>Configuração padrão para o computador atual.</summary>
    public static OpcoesBackup PadraoDoAmbiente() => new();
}
