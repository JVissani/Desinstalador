using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace Desinstalador.Infrastructure.Windows.Registro;

/// <summary>Implementação real: abre as chaves SOMENTE para leitura (o <c>OpenSubKey</c> padrão não pede escrita).</summary>
[SupportedOSPlatform("windows")]
public sealed class RepositorioRegistroWindows : IRepositorioRegistro
{
    private readonly ILogger<RepositorioRegistroWindows> _log;

    public RepositorioRegistroWindows(ILogger<RepositorioRegistroWindows> log)
    {
        _log = log;
    }

    public IReadOnlyList<string> ListarSubchaves(string caminho)
        => Ler(caminho, chave => (IReadOnlyList<string>)chave.GetSubKeyNames(), Array.Empty<string>());

    public IReadOnlyDictionary<string, object?> LerValores(string caminho)
        => Ler(
            caminho,
            chave => (IReadOnlyDictionary<string, object?>)chave.GetValueNames()
                .Where(n => n.Length > 0)
                .ToDictionary(n => n, n => chave.GetValue(n), StringComparer.OrdinalIgnoreCase),
            new Dictionary<string, object?>());

    public bool Existe(string caminho) => Ler(caminho, _ => true, false);

    private T Ler<T>(string caminho, Func<RegistryKey, T> leitura, T padrao)
    {
        var (hive, subcaminho) = Separar(caminho);
        if (hive is null)
        {
            return padrao;
        }

        try
        {
            // Registry64: sempre a visão real de 64 bits. O WOW6432Node é endereçado explicitamente pelo caminho.
            using var raiz = RegistryKey.OpenBaseKey(hive.Value, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var chave = subcaminho.Length == 0 ? raiz : raiz.OpenSubKey(subcaminho);
            return chave is null ? padrao : leitura(chave);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            // Registramos QUAL chave falhou; uma chave ilegível não pode derrubar a varredura.
            _log.LogDebug(ex, "Chave de registro ilegível: {Chave}", caminho);
            return padrao;
        }
    }

    private static (RegistryHive? Hive, string Subcaminho) Separar(string caminho)
    {
        var posicao = caminho.IndexOf('\\');
        var sigla = posicao < 0 ? caminho : caminho[..posicao];
        var resto = posicao < 0 ? string.Empty : caminho[(posicao + 1)..];

        RegistryHive? hive = sigla.ToUpperInvariant() switch
        {
            "HKLM" => RegistryHive.LocalMachine,
            "HKCU" => RegistryHive.CurrentUser,
            "HKCR" => RegistryHive.ClassesRoot,
            "HKU" => RegistryHive.Users,
            _ => null,
        };

        return (hive, resto);
    }
}
