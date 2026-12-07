using System.ComponentModel;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Desinstalacao;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Desinstalacao;

/// <summary>
/// Executa o desinstalador OFICIAL de um programa e confirma que ele realmente foi removido.
/// </summary>
/// <remarks>
/// Fluxo: planejar (Core) → executar o processo → interpretar o código de saída (Core) → verificar se sumiu da lista.
/// O executor nunca lança exceção por falha do desinstalador: devolve um <see cref="ResultadoDesinstalacao"/>
/// com o motivo, sempre citando o programa afetado, para a interface e os logs mostrarem exatamente o que falhou.
/// Só o cancelamento pelo chamador propaga <see cref="OperationCanceledException"/>.
/// </remarks>
public sealed class ExecutorDesinstalacao : IExecutorDesinstalacao
{
    private const int CodigoUacNegado = 1223;

    private readonly IExecutorProcessos _processos;
    private readonly IProvedorProgramas _programas;
    private readonly OpcoesDesinstalacao _opcoes;
    private readonly PlanejadorDesinstalacao _planejador;
    private readonly ILogger<ExecutorDesinstalacao> _log;

    public ExecutorDesinstalacao(
        IExecutorProcessos processos,
        IProvedorProgramas programas,
        OpcoesDesinstalacao opcoes,
        ILogger<ExecutorDesinstalacao> log)
    {
        _processos = processos;
        _programas = programas;
        _opcoes = opcoes;
        _planejador = new PlanejadorDesinstalacao(opcoes);
        _log = log;
    }

    public async Task<ResultadoDesinstalacao> ExecutarAsync(
        ProgramaInstalado programa,
        ModoDesinstalacao modo,
        CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(programa);

        var plano = _planejador.Planejar(programa, modo);

        if (!plano.Valido)
        {
            _log.LogWarning("Desinstalação de '{Programa}' (Id {Id}) não planejada: {Erro}", programa.Nome, programa.Id, plano.Erro);
            return new ResultadoDesinstalacao(false, -1, plano.Erro);
        }

        if (!plano.Executar)
        {
            _log.LogInformation("'{Programa}' (Id {Id}): {Descricao}", programa.Nome, programa.Id, plano.Descricao);
            return new ResultadoDesinstalacao(true, 0, plano.Descricao);
        }

        _log.LogInformation("Desinstalando '{Programa}' (Id {Id}) — {Descricao}", programa.Nome, programa.Id, plano.Descricao);

        int codigo;
        try
        {
            codigo = await _processos.ExecutarAsync(
                new SolicitacaoProcesso(plano.Executavel!, plano.Argumentos ?? string.Empty, plano.ExigeAdministrador),
                _opcoes.TempoLimite,
                cancelamento);
        }
        catch (OperationCanceledException)
        {
            throw; // cancelamento pedido pelo usuário: quem chamou decide o que fazer
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == CodigoUacNegado)
        {
            _log.LogWarning(ex, "UAC negado ao desinstalar '{Programa}' (Id {Id}).", programa.Nome, programa.Id);
            return Falha(programa, plano, CodigoUacNegado, InterpretadorCodigoSaida.Interpretar(plano.Tipo, CodigoUacNegado).Mensagem);
        }
        catch (TimeoutException ex)
        {
            _log.LogWarning(ex, "Tempo esgotado ao desinstalar '{Programa}' (Id {Id}).", programa.Nome, programa.Id);
            return Falha(programa, plano, -2, ex.Message + " Ele pode ainda estar em execução.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            _log.LogError(ex, "Não foi possível iniciar o desinstalador de '{Programa}' (Id {Id}): {Descricao}", programa.Nome, programa.Id, plano.Descricao);
            return Falha(programa, plano, -3, $"Não foi possível iniciar o desinstalador: {ex.Message}");
        }

        var saida = InterpretadorCodigoSaida.Interpretar(plano.Tipo, codigo);

        if (!saida.Sucesso)
        {
            _log.LogWarning("Desinstalação de '{Programa}' (Id {Id}) falhou: código {Codigo} — {Mensagem}", programa.Nome, programa.Id, codigo, saida.Mensagem);
            return new ResultadoDesinstalacao(false, codigo, saida.Mensagem);
        }

        // O código de saída "ok" não prova que acabou (desinstaladores que se copiam para o Temp); confirmamos pela lista.
        if (_opcoes.VerificarRemocao && !saida.JaRemovido)
        {
            var removido = await AguardarRemocaoAsync(programa, cancelamento);
            if (!removido)
            {
                var mensagem = "O desinstalador terminou, mas o programa ainda aparece como instalado. "
                               + "A remoção pode ter sido cancelada ou ainda estar sendo concluída em segundo plano.";
                _log.LogWarning("'{Programa}' (Id {Id}) ainda está instalado após o desinstalador (código {Codigo}).", programa.Nome, programa.Id, codigo);
                return new ResultadoDesinstalacao(false, codigo, mensagem, saida.PrecisaReiniciar);
            }
        }

        var textoFinal = plano.Aviso is null ? saida.Mensagem : $"{saida.Mensagem} {plano.Aviso}";
        return new ResultadoDesinstalacao(true, codigo, textoFinal, saida.PrecisaReiniciar);
    }

    /// <summary>Consulta a lista de programas até o alvo sumir ou o tempo da verificação acabar.</summary>
    private async Task<bool> AguardarRemocaoAsync(ProgramaInstalado programa, CancellationToken cancelamento)
    {
        var limite = DateTime.UtcNow + _opcoes.TempoVerificacao;

        while (true)
        {
            cancelamento.ThrowIfCancellationRequested();

            var instalados = await _programas.ListarAsync(cancelamento);
            if (!instalados.Any(p => string.Equals(p.Id, programa.Id, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (DateTime.UtcNow >= limite)
            {
                return false;
            }

            await Task.Delay(_opcoes.IntervaloVerificacao, cancelamento);
        }
    }

    private static ResultadoDesinstalacao Falha(ProgramaInstalado programa, PlanoDesinstalacao plano, int codigo, string mensagem)
        => new(false, codigo, $"{programa.Nome}: {mensagem}");
}
