using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Junta todas as <see cref="IFonteResiduos"/> em um único <see cref="IVarredorResiduos"/>.
/// </summary>
/// <remarks>
/// A varredura é bloqueante (disco/registro), então roda em outra thread e entrega os candidatos por um canal
/// (<see cref="Channel{T}"/>). Resultado: a interface recebe itens conforme são encontrados, sem congelar.
/// Se UMA fonte falhar, as outras continuam e o erro é registrado com o nome da fonte.
/// </remarks>
public sealed class VarredorResiduosComposto : IVarredorResiduos
{
    private readonly IReadOnlyList<IFonteResiduos> _fontes;
    private readonly OpcoesClassificacao _opcoesClassificacao;
    private readonly ILogger<VarredorResiduosComposto> _log;

    public VarredorResiduosComposto(
        IEnumerable<IFonteResiduos> fontes,
        OpcoesClassificacao? opcoesClassificacao,
        ILogger<VarredorResiduosComposto> log)
    {
        _fontes = fontes.ToList();
        _opcoesClassificacao = opcoesClassificacao ?? OpcoesClassificacao.Padrao;
        _log = log;
    }

    public async IAsyncEnumerable<CandidatoResiduo> VarrerAsync(
        ProgramaInstalado alvo,
        [EnumeratorCancellation] CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(alvo);

        var termos = new TermosBusca(alvo, _opcoesClassificacao);
        var canal = Channel.CreateUnbounded<CandidatoResiduo>(new UnboundedChannelOptions { SingleReader = true });

        var produtor = Task.Run(() =>
        {
            try
            {
                foreach (var fonte in _fontes)
                {
                    cancelamento.ThrowIfCancellationRequested();
                    try
                    {
                        foreach (var candidato in fonte.Buscar(alvo, termos, cancelamento))
                        {
                            canal.Writer.TryWrite(candidato);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // Falha isolada: registra qual fonte e para qual programa, e segue com as demais.
                        _log.LogError(ex, "A fonte '{Fonte}' falhou ao varrer restos de '{Programa}' (Id {Id}).", fonte.Nome, alvo.Nome, alvo.Id);
                    }
                }

                canal.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                canal.Writer.TryComplete(ex);
            }
        }, CancellationToken.None);

        await foreach (var candidato in canal.Reader.ReadAllAsync(cancelamento))
        {
            yield return candidato;
        }

        await produtor;
    }
}
