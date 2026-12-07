using Microsoft.Win32;

namespace Desinstalador.Infrastructure.Windows.Registro;

/// <summary>Converte caminhos no formato "HKLM\SOFTWARE\..." em (hive, subcaminho).</summary>
internal static class CaminhoRegistro
{
    public static (RegistryHive? Hive, string Subcaminho) Separar(string caminho)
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
