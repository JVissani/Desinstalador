using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Executa o desinstalador oficial do programa (UninstallString, msiexec ou PackageManager).</summary>
public interface IExecutorDesinstalacao
{
    Task<ResultadoDesinstalacao> ExecutarAsync(
        ProgramaInstalado programa,
        ModoDesinstalacao modo,
        CancellationToken cancelamento = default);
}
