using System.Runtime.Versioning;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Desinstalador.Infrastructure.Windows.Programas;

/// <summary>
/// Lista os programas lendo as chaves "Uninstall" do registro (a mesma fonte do "Aplicativos instalados" do Windows).
/// </summary>
/// <remarks>
/// Três locais precisam ser lidos, porque cada um guarda um conjunto diferente de programas:
///  1) HKLM\SOFTWARE\Microsoft\...\Uninstall                  → programas de 64 bits (todos os usuários)
///  2) HKLM\SOFTWARE\WOW6432Node\Microsoft\...\Uninstall      → programas de 32 bits em Windows de 64 bits
///  3) HKCU\Software\Microsoft\...\Uninstall                  → programas instalados só para o usuário atual
/// Ainda NÃO cobre: apps da Microsoft Store (PackageManager) — virá em uma etapa própria.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class ProvedorProgramasRegistro : IProvedorProgramas
{
    private const string CaminhoUninstall = @"Microsoft\Windows\CurrentVersion\Uninstall";

    private readonly ILogger<ProvedorProgramasRegistro> _log;

    public ProvedorProgramasRegistro(ILogger<ProvedorProgramasRegistro> log)
    {
        _log = log;
    }

    public Task<IReadOnlyList<ProgramaInstalado>> ListarAsync(CancellationToken cancelamento = default)
        // A leitura do registro é síncrona e pode levar centenas de ms: vai para outra thread para a interface não travar.
        => Task.Run(() => Listar(cancelamento), cancelamento);

    private IReadOnlyList<ProgramaInstalado> Listar(CancellationToken cancelamento)
    {
        var ehSistema64 = Environment.Is64BitOperatingSystem;
        var arquiteturaNativa = ehSistema64 ? ArquiteturaPrograma.X64 : ArquiteturaPrograma.X86;

        var fontes = new List<FonteRegistro>
        {
            new(RegistryHive.LocalMachine, "HKLM", $@"SOFTWARE\{CaminhoUninstall}", EscopoInstalacao.Maquina, arquiteturaNativa),
            new(RegistryHive.CurrentUser, "HKCU", $@"Software\{CaminhoUninstall}", EscopoInstalacao.Usuario, arquiteturaNativa),
        };

        if (ehSistema64)
        {
            fontes.Add(new(RegistryHive.LocalMachine, "HKLM", $@"SOFTWARE\WOW6432Node\{CaminhoUninstall}", EscopoInstalacao.Maquina, ArquiteturaPrograma.X86));
        }

        var programas = new Dictionary<string, ProgramaInstalado>(StringComparer.OrdinalIgnoreCase);

        foreach (var fonte in fontes)
        {
            // Sempre a visão de 64 bits + caminho explícito do WOW6432Node: evita a "mágica" do redirecionamento
            // do registro e garante que o caminho gravado em ChaveRegistro seja o real.
            using var raiz = RegistryKey.OpenBaseKey(fonte.Hive, ehSistema64 ? RegistryView.Registry64 : RegistryView.Default);
            using var chaveUninstall = raiz.OpenSubKey(fonte.Subchave);

            if (chaveUninstall is null)
            {
                continue;
            }

            foreach (var nomeSubchave in chaveUninstall.GetSubKeyNames())
            {
                cancelamento.ThrowIfCancellationRequested();

                var caminhoCompleto = $@"{fonte.Sigla}\{fonte.Subchave}\{nomeSubchave}";

                // Uma chave corrompida ou sem permissão NÃO pode derrubar a lista inteira:
                // registramos QUAL chave falhou e seguimos.
                try
                {
                    using var subchave = chaveUninstall.OpenSubKey(nomeSubchave);
                    if (subchave is null)
                    {
                        continue;
                    }

                    var valores = subchave.GetValueNames()
                        .ToDictionary(n => n, n => subchave.GetValue(n), StringComparer.OrdinalIgnoreCase);

                    var programa = MapeadorProgramaRegistro.Mapear(caminhoCompleto, valores, fonte.Escopo, fonte.Arquitetura);
                    if (programa is not null)
                    {
                        programas[programa.Id] = programa;
                    }
                }
                catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
                {
                    _log.LogWarning(ex, "Não foi possível ler a chave de desinstalação {Chave}; ela será ignorada.", caminhoCompleto);
                }
            }
        }

        return programas.Values
            .OrderBy(p => p.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private sealed record FonteRegistro(
        RegistryHive Hive,
        string Sigla,
        string Subchave,
        EscopoInstalacao Escopo,
        ArquiteturaPrograma Arquitetura);
}
