using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>
/// Procura candidatos a resto de um programa (arquivos, registro, serviços, tarefas).
/// </summary>
/// <remarks>
/// Retorna <see cref="IAsyncEnumerable{T}"/> para a interface poder mostrar resultados conforme
/// são encontrados, em vez de congelar até a varredura inteira terminar. O varredor NÃO decide
/// o que é seguro: só encontra. Quem decide é o <see cref="IClassificadorResiduos"/>.
/// </remarks>
public interface IVarredorResiduos
{
    IAsyncEnumerable<CandidatoResiduo> VarrerAsync(ProgramaInstalado alvo, CancellationToken cancelamento = default);
}
