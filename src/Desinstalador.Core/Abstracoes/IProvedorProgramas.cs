using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Lista os programas instalados (Win32, MSI, Store, por usuário).</summary>
public interface IProvedorProgramas
{
    Task<IReadOnlyList<ProgramaInstalado>> ListarAsync(CancellationToken cancelamento = default);
}
