using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Desinstalacao;

/// <summary>Executa processos reais no Windows.</summary>
/// <remarks>
/// Usa <c>UseShellExecute = true</c> de propósito: é o ShellExecute quem trata corretamente desinstaladores cujo
/// manifesto exige administrador (com <c>UseShellExecute = false</c> o Windows falha com o erro 740).
/// Isso NÃO passa pelo cmd.exe: o executável e os argumentos são entregues diretamente, sem interpretação de shell
/// (sem &amp;, |, redirecionamentos). A restrição a ".exe"/msiexec/rundll32 é feita antes, no planejador.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class ExecutorProcessosWindows : IExecutorProcessos
{
    private readonly ILogger<ExecutorProcessosWindows> _log;

    public ExecutorProcessosWindows(ILogger<ExecutorProcessosWindows> log)
    {
        _log = log;
    }

    public async Task<int> ExecutarAsync(SolicitacaoProcesso solicitacao, TimeSpan limite, CancellationToken cancelamento = default)
    {
        var info = new ProcessStartInfo
        {
            FileName = solicitacao.Executavel,
            Arguments = solicitacao.Argumentos,
            UseShellExecute = true,
            // "runas" só quando necessário: se já somos administradores, não há novo aviso do UAC.
            Verb = solicitacao.ComoAdministrador && !EstaElevado() ? "runas" : string.Empty,
        };

        _log.LogInformation("Executando {Executavel} {Argumentos} (elevação: {Verbo})", info.FileName, info.Arguments, info.Verb);

        using var processo = Process.Start(info)
            ?? throw new InvalidOperationException($"O Windows não iniciou o processo '{solicitacao.Executavel}'.");

        using var limiteTempo = new CancellationTokenSource(limite);
        using var combinado = CancellationTokenSource.CreateLinkedTokenSource(cancelamento, limiteTempo.Token);

        try
        {
            await processo.WaitForExitAsync(combinado.Token);
        }
        catch (OperationCanceledException) when (limiteTempo.IsCancellationRequested && !cancelamento.IsCancellationRequested)
        {
            // Estouro do tempo limite: NÃO matamos o desinstalador (poderia deixar o programa pela metade);
            // apenas deixamos de esperar e avisamos quem chamou.
            throw new TimeoutException($"O desinstalador não terminou em {limite.TotalMinutes:0} minuto(s).");
        }

        return processo.ExitCode;
    }

    private static bool EstaElevado()
    {
        using var identidade = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
