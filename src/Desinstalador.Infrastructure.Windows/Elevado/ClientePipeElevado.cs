using System.IO.Pipes;
using System.Security.Principal;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Infrastructure.Windows.Elevado;

/// <summary>Lado da interface: abre uma conexão por pedido, envia e espera a resposta.</summary>
public sealed class ClientePipeElevado
{
    private readonly OpcoesElevado _opcoes;

    public ClientePipeElevado(OpcoesElevado opcoes)
    {
        _opcoes = opcoes;
    }

    public async Task<RespostaElevada> EnviarAsync(RequisicaoElevada pedido, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
        => await EnviarAsync(pedido, _opcoes.TempoLimiteConexao, cancelamento, progresso);

    public async Task<RespostaElevada> EnviarAsync(RequisicaoElevada pedido, TimeSpan tempoConexao, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        try
        {
            // Identification: o serviço pode saber QUEM somos, mas não age em nosso nome com nossas credenciais.
            await using var pipe = new NamedPipeClientStream(".", _opcoes.NomePipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);

            using var conexao = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
            conexao.CancelAfter(tempoConexao);
            await pipe.ConnectAsync(conexao.Token);

            using var operacao = CancellationTokenSource.CreateLinkedTokenSource(cancelamento);
            operacao.CancelAfter(_opcoes.TempoLimiteOperacao);

            await Protocolo.EscreverAsync(pipe, pedido, operacao.Token);

            // Lê mensagens de progresso (Final = false) até chegar a resposta final.
            while (true)
            {
                var resposta = await Protocolo.LerAsync<RespostaElevada>(pipe, _opcoes.TamanhoMaximoMensagem, operacao.Token);
                if (resposta is null)
                {
                    return RespostaElevada.Falha("O serviço fechou a conexão sem responder.");
                }

                if (resposta.Final)
                {
                    return resposta;
                }

                if (resposta.Progresso is not null)
                {
                    progresso?.Report(resposta.Progresso);
                }
            }
        }
        catch (OperationCanceledException) when (!cancelamento.IsCancellationRequested)
        {
            return RespostaElevada.Falha("Tempo esgotado ao falar com o serviço elevado (ele está instalado e em execução?).");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or TimeoutException)
        {
            return RespostaElevada.Falha("Não foi possível falar com o serviço elevado: " + ex.Message);
        }
    }

    /// <summary>Verifica se o serviço responde; devolve os tipos de resto que ele sabe remover (ou null se indisponível).</summary>
    public async Task<IReadOnlyList<Desinstalador.Core.Modelos.TipoResiduo>?> TentarConectarAsync(TimeSpan tempo, CancellationToken cancelamento = default)
    {
        var r = await EnviarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Ping }, tempo, cancelamento);
        return r.Sucesso ? r.TiposSuportados ?? new List<Desinstalador.Core.Modelos.TipoResiduo>() : null;
    }
}
