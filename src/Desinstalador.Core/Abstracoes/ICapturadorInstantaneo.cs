using Desinstalador.Core.Monitor;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Tira a "foto" do sistema usada pelo monitor de instalações. Existe como interface para a tela ser testada sem Windows.</summary>
public interface ICapturadorInstantaneo
{
    Task<Instantaneo> CapturarAsync(CancellationToken cancelamento = default);
}
