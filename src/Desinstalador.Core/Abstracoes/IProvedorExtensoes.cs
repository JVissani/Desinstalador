using Desinstalador.Core.Extensoes;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Lista as extensões dos navegadores instalados. SOMENTE LEITURA: nunca altera os navegadores.</summary>
public interface IProvedorExtensoes
{
    Task<IReadOnlyList<ExtensaoNavegador>> ListarAsync(CancellationToken cancelamento = default);
}
