using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Procura CHAVES de configuração do programa (ex.: HKCU\SOFTWARE\Acme\Foo), a chave "Uninstall" que ficou
/// e entradas de inicialização automática (valores em "Run") ligadas ao programa.
/// </summary>
/// <remarks>
/// Mesma lógica das pastas: chave que casa pelo NOME é devolvida e não explorada; chave que casa só pela EDITORA é
/// devolvida e explorada (o produto está dentro dela). Subchaves "Microsoft", "Classes" etc. são puladas.
/// </remarks>
public sealed class VarredorRegistro : IFonteResiduos
{
    private readonly IRepositorioRegistro _registro;
    private readonly OpcoesVarredura _opcoes;
    private readonly ILogger<VarredorRegistro> _log;

    public VarredorRegistro(IRepositorioRegistro registro, OpcoesVarredura opcoes, ILogger<VarredorRegistro> log)
    {
        _registro = registro;
        _opcoes = opcoes;
        _log = log;
    }

    public string Nome => "Registro";

    public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento)
    {
        var total = 0;
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1) A chave de desinstalação do próprio programa, se ainda existir (sobra comum após desinstalação quebrada).
        if (!string.IsNullOrWhiteSpace(alvo.ChaveRegistro) && _registro.Existe(alvo.ChaveRegistro) && vistos.Add(alvo.ChaveRegistro))
        {
            total++;
            yield return new CandidatoResiduo(TipoResiduo.ChaveRegistro, alvo.ChaveRegistro);
        }

        // 2) Chaves de configuração com o nome do programa/editora.
        foreach (var raiz in _opcoes.RaizesRegistro)
        {
            foreach (var candidato in Explorar(raiz, nivel: 1, termos, cancelamento))
            {
                if (!vistos.Add(candidato.Caminho))
                {
                    continue;
                }

                if (++total > _opcoes.LimiteCandidatosPorFonte)
                {
                    _log.LogWarning("Limite de {Limite} candidatos atingido na fonte {Fonte}; busca interrompida.", _opcoes.LimiteCandidatosPorFonte, Nome);
                    yield break;
                }

                yield return candidato;
            }
        }

        // 3) Entradas de inicialização automática: o NOME do valor casa OU o comando aponta para a pasta do programa.
        foreach (var chaveRun in _opcoes.ChavesExecucaoAutomatica)
        {
            foreach (var (nomeValor, dado) in _registro.LerValores(chaveRun))
            {
                cancelamento.ThrowIfCancellationRequested();

                var comando = dado as string;
                if (termos.Avaliar(nomeValor) == TipoCorrespondencia.Nome || termos.ComandoApontaParaLocal(comando))
                {
                    yield return new CandidatoResiduo(TipoResiduo.ValorRegistro, $@"{chaveRun}\{nomeValor}", comando);
                }
            }
        }
    }

    private IEnumerable<CandidatoResiduo> Explorar(string chave, int nivel, TermosBusca termos, CancellationToken cancelamento)
    {
        foreach (var nome in _registro.ListarSubchaves(chave))
        {
            cancelamento.ThrowIfCancellationRequested();

            if (_opcoes.SubchavesIgnoradas.Contains(nome))
            {
                continue;
            }

            var caminho = $@"{chave}\{nome}";
            var correspondencia = termos.Avaliar(nome);

            if (correspondencia != TipoCorrespondencia.Nenhuma)
            {
                yield return new CandidatoResiduo(TipoResiduo.ChaveRegistro, caminho);
            }

            if (correspondencia != TipoCorrespondencia.Nome && nivel < _opcoes.ProfundidadeRegistro)
            {
                foreach (var filho in Explorar(caminho, nivel + 1, termos, cancelamento))
                {
                    yield return filho;
                }
            }
        }
    }
}
