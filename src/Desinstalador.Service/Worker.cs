using Desinstalador.Infrastructure.Windows.Elevado;

namespace Desinstalador.Service;

/// <summary>
/// Hospeda o servidor do named pipe: a interface (usuário comum) pede backup, restauração e remoção, e este processo
/// (elevado) executa — assim o Windows mostra o aviso do UAC uma vez (ao instalar o serviço), e não a cada operação.
/// </summary>
/// <remarks>
/// Ainda no roteiro: monitor de instalações via ETW (arquivos e registro criados durante um instalador).
/// </remarks>
public sealed class Worker : BackgroundService
{
    private readonly ServidorPipeElevado _servidor;
    private readonly ILogger<Worker> _log;

    public Worker(ServidorPipeElevado servidor, ILogger<Worker> log)
    {
        _servidor = servidor;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken cancelamento)
    {
        _log.LogInformation("Serviço do Desinstalador iniciado.");

        try
        {
            await _servidor.ExecutarAsync(cancelamento);
        }
        catch (OperationCanceledException)
        {
            // Parada solicitada: não é erro.
        }

        _log.LogInformation("Serviço do Desinstalador encerrado.");
    }
}
