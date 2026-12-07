using System.Text.RegularExpressions;

namespace Desinstalador.Core.Classificacao;

/// <summary>
/// Decide se um caminho está numa área crítica do Windows e identifica a "parte variável" do caminho.
/// </summary>
/// <remarks>
/// É a última barreira contra apagar algo vital. Por isso é independente da pontuação: um caminho
/// protegido é bloqueado mesmo que o nome do programa apareça nele.
/// </remarks>
internal sealed class PoliticaCaminhosProtegidos
{
    private static readonly Regex Unidade = new(@"^[A-Za-z]:$", RegexOptions.Compiled);

    private readonly string[][] _contenedores;
    private readonly string[][] _prefixos;
    private readonly string[][] _excecoes;

    public PoliticaCaminhosProtegidos(OpcoesClassificacao opcoes)
    {
        ArgumentNullException.ThrowIfNull(opcoes);
        _contenedores = opcoes.ContenedoresProtegidos.Select(p => Segmentar(p)).ToArray();
        _prefixos = opcoes.PrefixosProtegidos.Select(p => Segmentar(p)).ToArray();
        _excecoes = opcoes.ExcecoesAosPrefixosProtegidos.Select(p => Segmentar(p)).ToArray();
    }

    /// <summary>
    /// Divide o caminho em trechos. Aceita "\" e "/". Por padrão descarta a letra da unidade ("C:"),
    /// para que as regras valham em qualquer disco.
    /// </summary>
    public static string[] Segmentar(string caminho, bool manterUnidade = false)
    {
        var trechos = caminho.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (!manterUnidade && trechos.Length > 0 && Unidade.IsMatch(trechos[0]))
        {
            return trechos[1..];
        }

        return trechos;
    }

    public bool EhProtegido(string caminho)
    {
        // Caminho vazio ou de REDE (\\servidor\pasta): nunca mexemos. Caminhos de rede escapam de todas as regras locais.
        var bruto = caminho.TrimStart();
        if (bruto.Length == 0 || bruto.StartsWith(@"\\", StringComparison.Ordinal) || bruto.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        var trechos = Segmentar(caminho);

        // Raiz do disco: nunca mexer.
        if (trechos.Length == 0)
        {
            return true;
        }

        // Caminho AMBÍGUO é tratado como protegido. O Windows resolve vários "apelidos" para o mesmo lugar
        // ("..", "PROGRA~1", "Windows.", "\\?\C:\..."), o que permitiria contornar as regras abaixo, que comparam texto.
        // Recusar é seguro: um caminho legítimo encontrado pelo varredor nunca tem essas formas.
        if (trechos.Any(EhTrechoAmbiguo))
        {
            return true;
        }

        // Exceção: algo ESTRITAMENTE dentro de uma chave liberada (ex.: ...\Uninstall\Foo) não é protegido.
        if (_excecoes.Any(excecao => trechos.Length > excecao.Length && IniciaCom(trechos, excecao)))
        {
            return false;
        }

        if (_contenedores.Any(contenedor => trechos.Length == contenedor.Length && IniciaCom(trechos, contenedor)))
        {
            return true;
        }

        return _prefixos.Any(prefixo => trechos.Length >= prefixo.Length && IniciaCom(trechos, prefixo));
    }

    private static readonly Regex NomeCurto83 = new(@"~\d", RegexOptions.Compiled);

    private static bool EhTrechoAmbiguo(string trecho)
        => trecho is "." or ".."
           || trecho.IndexOfAny(new[] { '*', '?', '<', '>', '|', '"', ':' }) >= 0   // curingas, caracteres inválidos e fluxos alternativos (arquivo:fluxo)
           || NomeCurto83.IsMatch(trecho)                                           // nomes curtos 8.3 (PROGRA~1)
           || trecho.EndsWith('.') || trecho.EndsWith(' ');                         // o Windows ignora ponto/espaço no fim

    /// <summary>
    /// Trechos da pasta de instalação do programa, ou <c>null</c> se ela não for CONFIÁVEL.
    /// Muitos instaladores gravam valores genéricos ("C:\Program Files", "C:\Windows\Installer"); tratá-los como
    /// "pasta do programa" faria tudo dentro deles parecer resto.
    /// </summary>
    public string[]? LocalConfiavel(Modelos.ProgramaInstalado programa)
    {
        if (string.IsNullOrWhiteSpace(programa.LocalInstalacao) || EhProtegido(programa.LocalInstalacao))
        {
            return null;
        }

        var trechos = Segmentar(programa.LocalInstalacao, manterUnidade: true);
        return trechos.Length == 0 ? null : trechos;
    }

    /// <summary>
    /// Devolve só a parte do caminho DEPOIS do maior contêiner conhecido.
    /// Ex.: "\Users\Foo\AppData\Roaming\Acme\Foo" → ["Acme", "Foo"]; o "Foo" do nome de usuário é ignorado.
    /// </summary>
    public string[] ParteVariavel(string caminho)
    {
        var trechos = Segmentar(caminho);

        var maior = 0;
        foreach (var contenedor in _contenedores)
        {
            if (contenedor.Length <= trechos.Length && contenedor.Length > maior && IniciaCom(trechos, contenedor))
            {
                maior = contenedor.Length;
            }
        }

        return trechos[maior..];
    }

    /// <summary>Compara trecho a trecho, ignorando maiúsculas; "*" no padrão casa com qualquer trecho.</summary>
    private static bool IniciaCom(string[] trechos, string[] padrao)
    {
        for (var i = 0; i < padrao.Length; i++)
        {
            if (padrao[i] != "*" && !string.Equals(trechos[i], padrao[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}
