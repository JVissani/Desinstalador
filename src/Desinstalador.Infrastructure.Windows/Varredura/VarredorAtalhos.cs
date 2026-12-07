using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Procura atalhos (.lnk) no Menu Iniciar e na Área de Trabalho cujo nome corresponde ao programa.
/// </summary>
/// <remarks>
/// Compara só o NOME do arquivo (barato). Ler o destino do atalho exige COM (IShellLink) e fica para uma etapa futura.
/// Pastas do Menu Iniciar com o nome do programa (ex.: "Programas\Foo") também são candidatas.
/// </remarks>
public sealed class VarredorAtalhos : IFonteResiduos
{
    private readonly OpcoesVarredura _opcoes;
    private readonly ILogger<VarredorAtalhos> _log;

    public VarredorAtalhos(OpcoesVarredura opcoes, ILogger<VarredorAtalhos> log)
    {
        _opcoes = opcoes;
        _log = log;
    }

    public string Nome => "Atalhos";

    public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento)
    {
        foreach (var raiz in _opcoes.RaizesAtalhos)
        {
            if (!Directory.Exists(raiz))
            {
                continue;
            }

            // Atalhos soltos na raiz e na primeira subpasta (Menu Iniciar costuma ser "Programas\Editora\Atalho.lnk").
            foreach (var atalho in Listar(raiz, "*.lnk", SearchOption.TopDirectoryOnly))
            {
                cancelamento.ThrowIfCancellationRequested();
                if (termos.Avaliar(Path.GetFileNameWithoutExtension(atalho)) == TipoCorrespondencia.Nome)
                {
                    yield return new CandidatoResiduo(TipoResiduo.Atalho, atalho);
                }
            }

            IEnumerable<string> subpastas;
            try
            {
                subpastas = Directory.EnumerateDirectories(raiz).ToList();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                _log.LogDebug(ex, "Pasta de atalhos ignorada (sem acesso): {Pasta}", raiz);
                continue;
            }

            foreach (var subpasta in subpastas)
            {
                cancelamento.ThrowIfCancellationRequested();
                var correspondencia = termos.Avaliar(Path.GetFileName(subpasta));

                if (correspondencia == TipoCorrespondencia.Nome)
                {
                    // Pasta inteira do Menu Iniciar dedicada ao programa.
                    yield return new CandidatoResiduo(TipoResiduo.Pasta, subpasta);
                    continue;
                }

                foreach (var atalho in Listar(subpasta, "*.lnk", SearchOption.TopDirectoryOnly))
                {
                    if (termos.Avaliar(Path.GetFileNameWithoutExtension(atalho)) == TipoCorrespondencia.Nome)
                    {
                        yield return new CandidatoResiduo(TipoResiduo.Atalho, atalho);
                    }
                }
            }
        }
    }

    private IEnumerable<string> Listar(string pasta, string padrao, SearchOption opcao)
    {
        try
        {
            return Directory.EnumerateFiles(pasta, padrao, opcao).ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _log.LogDebug(ex, "Atalhos ignorados (sem acesso): {Pasta}", pasta);
            return Array.Empty<string>();
        }
    }
}
