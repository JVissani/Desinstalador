namespace Desinstalador.Service;

/// <summary>
/// Esqueleto do serviço elevado. Hoje apenas mantém o processo vivo.
/// </summary>
/// <remarks>
/// Próximas etapas (ver docs/ARQUITETURA.md):
///  - Servidor de "named pipe" com ACL restrita, para a interface enviar comandos (remover restos, criar backup);
///  - Monitor de instalações via ETW (arquivos e registro criados durante um instalador).
/// </remarks>
public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _log;

    public Worker(ILogger<Worker> log)
    {
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken cancelamento)
    {
        _log.LogInformation("Serviço do Desinstalador iniciado.");

        try
        {
            // Espera indefinidamente até o serviço ser parado.
            await Task.Delay(Timeout.Infinite, cancelamento);
        }
        catch (OperationCanceledException)
        {
            // Parada solicitada: não é erro.
        }

        _log.LogInformation("Serviço do Desinstalador encerrado.");
    }
}
