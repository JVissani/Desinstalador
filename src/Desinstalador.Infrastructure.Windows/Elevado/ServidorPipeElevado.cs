using System.IO.Pipes;
using System.Threading.Channels;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Elevado;

/// <summary>Decide se o cliente que está do outro lado do pipe pode pedir operações.</summary>
public interface IAutorizadorPipe
{
    /// <summary>
    /// Chamado DEPOIS de ler o pedido (o Windows só permite identificar o cliente depois que o servidor leu algo do pipe).
    /// </summary>
    bool Autorizar(NamedPipeServerStream pipe);
}

/// <summary>
/// Servidor do named pipe. Cada conexão = um pedido e uma resposta. Falha de um cliente nunca derruba o serviço.
/// </summary>
public sealed class ServidorPipeElevado
{
    private readonly ProcessadorElevado _processador;
    private readonly IAutorizadorPipe _autorizador;
    private readonly Func<bool, NamedPipeServerStream> _fabricaPipe;
    private readonly OpcoesElevado _opcoes;
    private readonly ILogger<ServidorPipeElevado> _log;

    /// <param name="fabricaPipe">Cria uma instância do pipe (parâmetro: é a primeira?). No Windows aplica a ACL; nos testes é um pipe simples.</param>
    public ServidorPipeElevado(
        ProcessadorElevado processador,
        IAutorizadorPipe autorizador,
        Func<bool, NamedPipeServerStream> fabricaPipe,
        OpcoesElevado opcoes,
        ILogger<ServidorPipeElevado> log)
    {
        _processador = processador;
        _autorizador = autorizador;
        _fabricaPipe = fabricaPipe;
        _opcoes = opcoes;
        _log = log;
    }

    public async Task ExecutarAsync(CancellationToken cancelamento)
    {
        using var limite = new SemaphoreSlim(_opcoes.MaximoConexoes);
        var primeira = true;

        while (!cancelamento.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                await limite.WaitAsync(cancelamento);
                pipe = _fabricaPipe(primeira);
                primeira = false;
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                // Ex.: outro processo já criou o pipe com este nome (possível tentativa de se passar pelo serviço).
                _log.LogError(ex, "Não foi possível criar o pipe '{Nome}'.", _opcoes.NomePipe);
                limite.Release();
                throw;
            }

            try
            {
                await pipe.WaitForConnectionAsync(cancelamento);
            }
            catch (OperationCanceledException)
            {
                await pipe.DisposeAsync();
                break;
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Falha ao aceitar conexão no pipe.");
                await pipe.DisposeAsync();
                limite.Release();
                continue;
            }

            // Atende em paralelo; a próxima instância do pipe já fica disponível.
            _ = Task.Run(async () =>
            {
                try
                {
                    await AtenderAsync(pipe, cancelamento);
                }
                finally
                {
                    await pipe.DisposeAsync();
                    limite.Release();
                }
            }, CancellationToken.None);
        }
    }

    private async Task AtenderAsync(NamedPipeServerStream pipe, CancellationToken cancelamento)
    {
        try
        {
            RequisicaoElevada? pedido;
            using (var leitura = CancellationTokenSource.CreateLinkedTokenSource(cancelamento))
            {
                // Cliente que conecta e fica calado não pode prender uma vaga para sempre.
                leitura.CancelAfter(_opcoes.TempoLimiteLeituraPedido);
                pedido = await Protocolo.LerAsync<RequisicaoElevada>(pipe, _opcoes.TamanhoMaximoMensagem, leitura.Token);
            }

            if (pedido is null)
            {
                return;
            }

            if (!_autorizador.Autorizar(pipe))
            {
                _log.LogWarning("Pedido {Operacao} recusado: cliente não autorizado.", pedido.Operacao);
                await Protocolo.EscreverAsync(pipe, RespostaElevada.Falha("Acesso negado: este usuário não está autorizado a usar o serviço."), cancelamento);
                return;
            }

            // Progresso item a item: o processador reporta de qualquer thread; uma fila + UM escritor mantém a ordem
            // e garante que duas mensagens nunca se misturem no pipe.
            var fila = Channel.CreateUnbounded<RespostaElevada>(new UnboundedChannelOptions { SingleReader = true });
            var escritor = Task.Run(async () =>
            {
                await foreach (var mensagem in fila.Reader.ReadAllAsync(cancelamento))
                {
                    await Protocolo.EscreverAsync(pipe, mensagem, cancelamento);
                }
            }, CancellationToken.None);

            RespostaElevada resposta;
            try
            {
                var progresso = new ProgressoDireto<ProgressoItem>(p => fila.Writer.TryWrite(new RespostaElevada { Sucesso = true, Final = false, Progresso = p }));

                // O trabalho continua mesmo que o cliente desconecte no meio: parar uma remoção pela metade seria pior.
                resposta = await _processador.ProcessarAsync(pedido, cancelamento, progresso);
            }
            finally
            {
                fila.Writer.TryComplete();
            }

            // A resposta final é escrita depois de a fila esvaziar; se o cliente caiu, o escritor lança IOException (tratada abaixo).
            await escritor;
            await Protocolo.EscreverAsync(pipe, resposta, cancelamento);
        }
        catch (OperationCanceledException)
        {
            // Serviço parando ou cliente lento demais: sem resposta, sem erro.
        }
        catch (InvalidDataException ex)
        {
            _log.LogWarning("Mensagem inválida recebida: {Motivo}", ex.Message);
        }
        catch (IOException ex)
        {
            _log.LogDebug(ex, "Cliente desconectou antes de terminar.");
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro inesperado ao atender cliente.");
        }
    }
}
