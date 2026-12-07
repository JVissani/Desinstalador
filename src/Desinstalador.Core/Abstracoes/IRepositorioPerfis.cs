using Desinstalador.Core.Monitor;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Guarda os perfis de instalação gerados pelo monitor.</summary>
public interface IRepositorioPerfis
{
    Task SalvarAsync(PerfilInstalacao perfil, CancellationToken cancelamento = default);

    Task<IReadOnlyList<PerfilInstalacao>> ListarAsync(CancellationToken cancelamento = default);

    /// <summary>Perfil ligado ao programa (pelo <see cref="PerfilInstalacao.ProgramaId"/>), ou null.</summary>
    Task<PerfilInstalacao?> BuscarPorProgramaAsync(string programaId, CancellationToken cancelamento = default);

    Task ExcluirAsync(Guid id, CancellationToken cancelamento = default);
}
