using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Procura PASTAS que sobraram: a pasta de instalação e pastas com o nome do programa/editora nas raízes configuradas.
/// </summary>
/// <remarks>
/// Decisões importantes:
///  - SOMENTE LEITURA: só enumera, nunca apaga nem altera.
///  - Uma pasta que casa pelo NOME é devolvida inteira e NÃO é explorada por dentro: ela é um único candidato
///    (remover a pasta remove tudo dentro). Isso evita milhões de itens e mantém a revisão do usuário simples.
///  - Uma pasta que casa só pela EDITORA é devolvida, mas continua sendo explorada, pois o produto pode estar dentro dela.
///  - Links simbólicos/junções são ignorados: poderiam apontar para fora (ex.: para outra unidade) e criar laços infinitos.
/// </remarks>
public sealed class VarredorArquivos : IFonteResiduos
{
    private readonly OpcoesVarredura _opcoes;
    private readonly ILogger<VarredorArquivos> _log;

    public VarredorArquivos(OpcoesVarredura opcoes, ILogger<VarredorArquivos> log)
    {
        _opcoes = opcoes;
        _log = log;
    }

    public string Nome => "Pastas";

    public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento)
    {
        var total = 0;
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1) A pasta de instalação informada pelo próprio programa (se ainda existir).
        if (!string.IsNullOrWhiteSpace(alvo.LocalInstalacao) && Directory.Exists(alvo.LocalInstalacao)
            && vistos.Add(NormalizarCaminho(alvo.LocalInstalacao)))
        {
            total++;
            yield return new CandidatoResiduo(TipoResiduo.Pasta, alvo.LocalInstalacao);
        }

        // 2) Pastas com o nome do programa/editora nas raízes configuradas.
        foreach (var raiz in _opcoes.RaizesArquivos)
        {
            if (!Directory.Exists(raiz))
            {
                continue;
            }

            foreach (var candidato in Explorar(raiz, nivel: 1, termos, cancelamento))
            {
                if (!vistos.Add(NormalizarCaminho(candidato.Caminho)))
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
    }

    private IEnumerable<CandidatoResiduo> Explorar(string pasta, int nivel, TermosBusca termos, CancellationToken cancelamento)
    {
        IEnumerable<string> subpastas;
        try
        {
            // Materializamos a lista dentro do try: erros de acesso em enumeração preguiçosa aparecem só ao iterar.
            subpastas = Directory.EnumerateDirectories(pasta).ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // Registramos QUAL pasta falhou e seguimos: uma pasta sem permissão não pode abortar a varredura.
            _log.LogDebug(ex, "Pasta ignorada (sem acesso): {Pasta}", pasta);
            yield break;
        }

        foreach (var subpasta in subpastas)
        {
            cancelamento.ThrowIfCancellationRequested();

            if (EhLinkSimbolico(subpasta))
            {
                continue;
            }

            var correspondencia = termos.Avaliar(Path.GetFileName(subpasta));

            if (correspondencia != TipoCorrespondencia.Nenhuma)
            {
                yield return new CandidatoResiduo(TipoResiduo.Pasta, subpasta);
            }

            // Nome casou → a pasta toda é o candidato; não descemos. Senão, descemos até a profundidade máxima.
            if (correspondencia != TipoCorrespondencia.Nome && nivel < _opcoes.ProfundidadeArquivos)
            {
                foreach (var filho in Explorar(subpasta, nivel + 1, termos, cancelamento))
                {
                    yield return filho;
                }
            }
        }
    }

    private bool EhLinkSimbolico(string caminho)
    {
        try
        {
            return new DirectoryInfo(caminho).Attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _log.LogDebug(ex, "Não foi possível ler os atributos de {Pasta}; será ignorada.", caminho);
            return true; // na dúvida, não entra
        }
    }

    private static string NormalizarCaminho(string caminho)
        => Path.TrimEndingDirectorySeparator(caminho);
}
