using System.Globalization;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Infrastructure.Windows.Programas;

/// <summary>
/// Converte os valores de UMA subchave "Uninstall" em um <see cref="ProgramaInstalado"/>.
/// </summary>
/// <remarks>
/// É uma função pura (recebe um dicionário, não lê o registro): isso permite testá-la sem Windows
/// e separa "como ler" (provedor) de "como interpretar" (aqui).
/// </remarks>
internal static class MapeadorProgramaRegistro
{
    /// <returns>O programa, ou <c>null</c> se a entrada não deve aparecer na lista (atualização, componente oculto, sem nome).</returns>
    public static ProgramaInstalado? Mapear(
        string caminhoChave,
        IReadOnlyDictionary<string, object?> valores,
        EscopoInstalacao escopo,
        ArquiteturaPrograma arquitetura)
    {
        var nome = Texto(valores, "DisplayName");

        // Sem nome não há o que mostrar ao usuário (são entradas técnicas/órfãs).
        if (string.IsNullOrWhiteSpace(nome))
        {
            return null;
        }

        // Componentes marcados como de sistema e correções do Windows poluem a lista: o Revo e similares também os ocultam.
        var ehComponente = Numero(valores, "SystemComponent") == 1;
        var ehAtualizacao = !string.IsNullOrWhiteSpace(Texto(valores, "ParentKeyName"))
                            || Texto(valores, "ReleaseType") is "Update" or "Hotfix" or "Security Update" or "Update Rollup";

        if (ehComponente || ehAtualizacao)
        {
            return null;
        }

        var ehMsi = Numero(valores, "WindowsInstaller") == 1;

        return new ProgramaInstalado
        {
            Id = caminhoChave,
            ChaveRegistro = caminhoChave,
            Nome = nome.Trim(),
            Editora = Texto(valores, "Publisher"),
            Versao = Texto(valores, "DisplayVersion"),
            LocalInstalacao = Texto(valores, "InstallLocation")?.Trim('"'),
            ComandoDesinstalacao = Texto(valores, "UninstallString"),
            ComandoDesinstalacaoSilenciosa = Texto(valores, "QuietUninstallString"),
            Origem = ehMsi ? OrigemPrograma.WindowsInstaller : OrigemPrograma.RegistroWin32,
            Escopo = escopo,
            Arquitetura = arquitetura,
            TamanhoEstimadoKb = Numero(valores, "EstimatedSize"),
            DataInstalacao = Data(Texto(valores, "InstallDate")),
            // Guardado bruto (com aspas, índice e %VARIAVEIS%): quem exibe interpreta com ReferenciaIcone.
            CaminhoIcone = Texto(valores, "DisplayIcon")?.Trim(),
            EhComponenteDeSistema = false,
        };
    }

    private static string? Texto(IReadOnlyDictionary<string, object?> valores, string nome)
        => valores.TryGetValue(nome, out var valor) && valor is string texto && !string.IsNullOrWhiteSpace(texto)
            ? texto
            : null;

    private static long? Numero(IReadOnlyDictionary<string, object?> valores, string nome)
        => valores.TryGetValue(nome, out var valor) && valor is not null
            ? valor switch
            {
                int inteiro => inteiro,
                long longo => longo,
                string texto when long.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
                _ => null,
            }
            : null;

    // O Windows grava a data como texto "yyyyMMdd" (ex.: "20240131").
    private static DateOnly? Data(string? texto)
        => DateOnly.TryParseExact(texto, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data)
            ? data
            : null;
}
