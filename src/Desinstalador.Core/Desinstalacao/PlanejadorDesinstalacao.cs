using System.Text.RegularExpressions;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Desinstalacao;

/// <summary>
/// Decide COMO desinstalar um programa em cada modo (padrão, silencioso, forçado). Função pura: não executa nada.
/// </summary>
/// <remarks>
/// Por que separar o plano da execução: é a parte cheia de casos especiais (MSI, Inno, aspas, GUIDs) e a que mais precisa
/// de testes; separada, dá para testar tudo sem rodar nenhum desinstalador de verdade.
/// </remarks>
public sealed class PlanejadorDesinstalacao
{
    private static readonly Regex Guid = new(@"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}", RegexOptions.Compiled);
    private static readonly Regex NomeInno = new(@"^unins\d{3}\.exe$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex CaminhoComUnidade = new(@"^[A-Za-z]:\\", RegexOptions.Compiled);

    private readonly OpcoesDesinstalacao _opcoes;

    public PlanejadorDesinstalacao(OpcoesDesinstalacao? opcoes = null)
    {
        _opcoes = opcoes ?? new OpcoesDesinstalacao();
    }

    public PlanoDesinstalacao Planejar(ProgramaInstalado programa, ModoDesinstalacao modo)
    {
        ArgumentNullException.ThrowIfNull(programa);

        var exigeAdministrador = programa.Escopo == EscopoInstalacao.Maquina;

        // Forçado: nada a executar. A remoção acontecerá só pela varredura de restos.
        if (modo == ModoDesinstalacao.Forcado)
        {
            return new PlanoDesinstalacao(false, null, null, modo, exigeAdministrador, TipoDesinstalador.Nenhum,
                "Modo forçado: o desinstalador oficial não será executado; apenas os restos serão removidos.");
        }

        var silencioso = modo == ModoDesinstalacao.Silencioso;

        // Silencioso: o comando silencioso do próprio programa é sempre a melhor opção; senão, tentamos derivar um.
        var usouComandoSilencioso = silencioso && !string.IsNullOrWhiteSpace(programa.ComandoDesinstalacaoSilenciosa);
        var textoComando = usouComandoSilencioso ? programa.ComandoDesinstalacaoSilenciosa : programa.ComandoDesinstalacao;

        var comando = AnalisadorComando.Analisar(Expandir(textoComando));

        // Programas MSI às vezes não têm UninstallString, mas a chave do registro é o próprio GUID do produto.
        if (comando is null && programa.Origem == OrigemPrograma.WindowsInstaller)
        {
            var guidDaChave = GuidDaChave(programa.ChaveRegistro);
            if (guidDaChave is not null)
            {
                comando = new ComandoAnalisado("msiexec.exe", $"/x {guidDaChave}");
            }
        }

        if (comando is null)
        {
            return PlanoDesinstalacao.Falha(
                "O programa não informa um desinstalador. Use o modo forçado para remover apenas os restos.", modo);
        }

        var erroExecutavel = ValidarExecutavel(comando.Executavel);
        if (erroExecutavel is not null)
        {
            return PlanoDesinstalacao.Falha(erroExecutavel, modo);
        }

        var nomeArquivo = NomeDoArquivo(comando.Executavel);

        // ---- Windows Installer ----
        if (nomeArquivo.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) || nomeArquivo.Equals("msiexec", StringComparison.OrdinalIgnoreCase))
        {
            var guid = Guid.Match(comando.Argumentos);
            if (!guid.Success)
            {
                return PlanoDesinstalacao.Falha("O comando do Windows Installer não contém o identificador (GUID) do produto.", modo);
            }

            // Windows costuma gravar "/I{GUID}" (que abre "modificar/reparar"); o correto para remover é "/x".
            var argumentos = $"/x {guid.Value}";
            if (silencioso)
            {
                argumentos += " " + _opcoes.ArgumentosSilenciososMsi;
            }

            return new PlanoDesinstalacao(true, "msiexec.exe", argumentos, modo, exigeAdministrador,
                TipoDesinstalador.WindowsInstaller, $"Windows Installer: msiexec.exe {argumentos}");
        }

        // ---- Inno Setup (unins000.exe, unins001.exe...) ----
        if (NomeInno.IsMatch(nomeArquivo))
        {
            var argumentos = comando.Argumentos;
            if (silencioso && !usouComandoSilencioso && !argumentos.Contains("/SILENT", StringComparison.OrdinalIgnoreCase)
                && !argumentos.Contains("/VERYSILENT", StringComparison.OrdinalIgnoreCase))
            {
                argumentos = $"{argumentos} {_opcoes.ArgumentosSilenciososInno}".Trim();
            }

            return new PlanoDesinstalacao(true, comando.Executavel, argumentos, modo, exigeAdministrador,
                TipoDesinstalador.InnoSetup, $"Inno Setup: {nomeArquivo} {argumentos}".Trim());
        }

        // ---- Qualquer outro desinstalador ----
        if (silencioso && !usouComandoSilencioso)
        {
            // Não adivinhamos opções silenciosas de instaladores desconhecidas: uma opção errada pode ser ignorada
            // ou, pior, ter outro significado. Mostramos a tela do programa e avisamos.
            return new PlanoDesinstalacao(true, comando.Executavel, comando.Argumentos, ModoDesinstalacao.Padrao, exigeAdministrador,
                TipoDesinstalador.Generico, $"{nomeArquivo} {comando.Argumentos}".Trim(),
                Aviso: "Este programa não oferece desinstalação silenciosa; a tela do próprio desinstalador será exibida.");
        }

        return new PlanoDesinstalacao(true, comando.Executavel, comando.Argumentos, modo, exigeAdministrador,
            TipoDesinstalador.Generico, $"{nomeArquivo} {comando.Argumentos}".Trim());
    }

    private string? ValidarExecutavel(string executavel)
    {
        if (_opcoes.ExecutaveisDeSistemaPermitidos.Contains(executavel))
        {
            return null;
        }

        if (!CaminhoComUnidade.IsMatch(executavel))
        {
            return $"Executável não permitido: '{executavel}'. Só são aceitos caminhos completos (ex.: C:\\...) ou msiexec/rundll32.";
        }

        if (!executavel.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return $"Executável não permitido: '{executavel}'. Apenas arquivos .exe podem ser executados.";
        }

        return null;
    }

    /// <summary>Expande variáveis como %ProgramFiles% (o registro pode guardá-las sem expandir).</summary>
    private static string? Expandir(string? texto)
        => texto is null ? null : Environment.ExpandEnvironmentVariables(texto);

    private static string? GuidDaChave(string? chaveRegistro)
    {
        if (string.IsNullOrWhiteSpace(chaveRegistro))
        {
            return null;
        }

        var ultimo = chaveRegistro.Split('\\', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return ultimo is not null && Guid.IsMatch(ultimo) ? Guid.Match(ultimo).Value : null;
    }

    private static string NomeDoArquivo(string executavel)
    {
        var posicao = executavel.LastIndexOfAny(new[] { '\\', '/' });
        return posicao < 0 ? executavel : executavel[(posicao + 1)..];
    }
}
