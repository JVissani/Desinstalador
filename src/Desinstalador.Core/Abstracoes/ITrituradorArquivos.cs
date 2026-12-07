using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Resultado da exclusão segura. <paramref name="Falhas"/> traz o caminho e o motivo de cada item que não foi triturado.</summary>
public sealed record ResultadoTrituracao(int Arquivos, long Bytes, IReadOnlyList<FalhaTrituracao> Falhas)
{
    public bool TeveFalhas => Falhas.Count > 0;
}

public sealed record FalhaTrituracao(string Caminho, string Erro);

/// <summary>
/// Apaga arquivos de modo que o conteúdo não possa ser recuperado: sobrescreve os dados antes de excluir.
/// </summary>
/// <remarks>
/// IRREVERSÍVEL por definição: não há backup nem "desfazer" (seria contraditório). Por isso existe separado da limpeza
/// de restos, que SEMPRE faz backup, e só atua sobre o que o usuário escolher explicitamente.
/// LIMITAÇÃO: em SSDs, discos com wear leveling, pastas sincronizadas, snapshots e cópias de sombra o sistema pode manter
/// cópias antigas fora do alcance da sobrescrita; para esses casos a defesa real é criptografia de disco.
/// </remarks>
public interface ITrituradorArquivos
{
    Task<ResultadoTrituracao> TriturarAsync(
        IReadOnlyCollection<string> caminhos,
        CancellationToken cancelamento = default,
        IProgress<ProgressoItem>? progresso = null);
}
