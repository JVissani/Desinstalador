using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Varredura;

/// <summary>Como um nome de pasta/chave se relaciona com o programa buscado.</summary>
public enum TipoCorrespondencia
{
    /// <summary>Nada a ver com o programa.</summary>
    Nenhuma = 0,

    /// <summary>Corresponde só à editora (ex.: "Acme"). É um contêiner: o produto pode estar DENTRO dele.</summary>
    Editora = 1,

    /// <summary>Corresponde ao nome do programa (igual ou contido). É o próprio item: não precisa descer mais.</summary>
    Nome = 2,
}

/// <summary>
/// "Filtro grosso" usado pelos varredores para decidir o que vale a pena devolver como candidato.
/// </summary>
/// <remarks>
/// O varredor passa por MILHARES de pastas/chaves; esta checagem barata evita criar candidatos para tudo.
/// A decisão FINAL (e o nível de risco) continua sendo do <see cref="ClassificadorResiduos"/>, que usa as mesmas
/// regras de normalização e tamanhos mínimos — por isso ambos recebem as mesmas <see cref="OpcoesClassificacao"/>.
/// </remarks>
public sealed class TermosBusca
{
    private readonly OpcoesClassificacao _opcoes;
    private readonly string[]? _localConfiavel;

    public TermosBusca(ProgramaInstalado alvo, OpcoesClassificacao? opcoes = null)
    {
        ArgumentNullException.ThrowIfNull(alvo);

        _opcoes = opcoes ?? OpcoesClassificacao.Padrao;
        NomeNormalizado = NormalizadorTexto.Normalizar(alvo.Nome, _opcoes.PalavrasIgnoradas);
        EditoraNormalizada = NormalizadorTexto.Normalizar(alvo.Editora, _opcoes.PalavrasIgnoradas);
        _localConfiavel = new PoliticaCaminhosProtegidos(_opcoes).LocalConfiavel(alvo);
    }

    public string NomeNormalizado { get; }

    public string EditoraNormalizada { get; }

    /// <summary>Classifica um único nome (um trecho de caminho, nome de serviço, de valor...).</summary>
    public TipoCorrespondencia Avaliar(string? trecho)
    {
        var normalizado = NormalizadorTexto.Normalizar(trecho, _opcoes.PalavrasIgnoradas);
        if (normalizado.Length == 0)
        {
            return TipoCorrespondencia.Nenhuma;
        }

        if (NomeNormalizado.Length >= _opcoes.MinimoCaracteresIgualdade
            && (normalizado == NomeNormalizado
                || (NomeNormalizado.Length >= _opcoes.MinimoCaracteresParcial
                    && normalizado.Contains(NomeNormalizado, StringComparison.Ordinal))))
        {
            return TipoCorrespondencia.Nome;
        }

        if (EditoraNormalizada.Length >= _opcoes.MinimoCaracteresIgualdade
            && (normalizado == EditoraNormalizada
                || (EditoraNormalizada.Length >= _opcoes.MinimoCaracteresParcial
                    && normalizado.Contains(EditoraNormalizada, StringComparison.Ordinal))))
        {
            return TipoCorrespondencia.Editora;
        }

        return TipoCorrespondencia.Nenhuma;
    }

    /// <summary>Se o executável citado numa linha de comando está dentro da pasta de instalação (confiável) do programa.</summary>
    public bool ComandoApontaParaLocal(string? comando)
    {
        var executavel = ComandoUtil.ExtrairCaminhoExecutavel(comando);
        if (executavel is null || _localConfiavel is null)
        {
            return false;
        }

        var trechos = PoliticaCaminhosProtegidos.Segmentar(executavel, manterUnidade: true);
        if (trechos.Length < _localConfiavel.Length)
        {
            return false;
        }

        for (var i = 0; i < _localConfiavel.Length; i++)
        {
            if (!string.Equals(trechos[i], _localConfiavel[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}
