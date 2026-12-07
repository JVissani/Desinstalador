using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Desinstalador.Infrastructure.Windows.Registro;

/// <summary>Implementação real de <see cref="IRegistroEscrita"/>. Sempre usa a visão de 64 bits do registro.</summary>
[SupportedOSPlatform("windows")]
public sealed class RegistroEscritaWindows : IRegistroEscrita
{
    public bool Existe(string caminho)
    {
        using var chave = Abrir(caminho, escrita: false);
        return chave is not null;
    }

    public IReadOnlyList<string> ListarSubchaves(string caminho)
    {
        using var chave = Abrir(caminho, escrita: false);
        return chave?.GetSubKeyNames() ?? Array.Empty<string>();
    }

    public IReadOnlyList<ValorRegistroSalvo> LerValores(string caminho)
    {
        using var chave = Abrir(caminho, escrita: false);
        if (chave is null)
        {
            return Array.Empty<ValorRegistroSalvo>();
        }

        var lista = new List<ValorRegistroSalvo>();
        foreach (var nome in chave.GetValueNames())
        {
            // DoNotExpandEnvironmentNames: salvamos "%ProgramFiles%\Foo" como está, não "C:\Program Files\Foo".
            var dado = chave.GetValue(nome, null, RegistryValueOptions.DoNotExpandEnvironmentNames);

            lista.Add(chave.GetValueKind(nome) switch
            {
                RegistryValueKind.String => new ValorRegistroSalvo(nome, TipoValorRegistro.String, Texto: dado as string ?? string.Empty),
                RegistryValueKind.ExpandString => new ValorRegistroSalvo(nome, TipoValorRegistro.ExpandString, Texto: dado as string ?? string.Empty),
                RegistryValueKind.MultiString => new ValorRegistroSalvo(nome, TipoValorRegistro.MultiString, Linhas: dado as string[] ?? Array.Empty<string>()),
                RegistryValueKind.DWord => new ValorRegistroSalvo(nome, TipoValorRegistro.DWord, Numero: Convert.ToInt32(dado)),
                RegistryValueKind.QWord => new ValorRegistroSalvo(nome, TipoValorRegistro.QWord, Numero: Convert.ToInt64(dado)),
                // Binary, None e qualquer tipo desconhecido: guardamos os bytes brutos.
                _ => new ValorRegistroSalvo(nome, TipoValorRegistro.Binary, Binario: dado as byte[] ?? Array.Empty<byte>()),
            });
        }

        return lista;
    }

    public void CriarChave(string caminho)
    {
        var (hive, subcaminho) = CaminhoRegistro.Separar(caminho);
        ExigirHive(hive, caminho);

        using var raiz = RegistryKey.OpenBaseKey(hive!.Value, RegistryView.Registry64);
        using var chave = raiz.CreateSubKey(subcaminho)
            ?? throw new IOException($"Não foi possível criar a chave '{caminho}'.");
    }

    public void DefinirValor(string caminho, ValorRegistroSalvo valor)
    {
        using var chave = Abrir(caminho, escrita: true)
            ?? throw new IOException($"A chave '{caminho}' não existe.");

        switch (valor.Tipo)
        {
            case TipoValorRegistro.String:
                chave.SetValue(valor.Nome, valor.Texto ?? string.Empty, RegistryValueKind.String);
                break;
            case TipoValorRegistro.ExpandString:
                chave.SetValue(valor.Nome, valor.Texto ?? string.Empty, RegistryValueKind.ExpandString);
                break;
            case TipoValorRegistro.MultiString:
                chave.SetValue(valor.Nome, valor.Linhas ?? Array.Empty<string>(), RegistryValueKind.MultiString);
                break;
            case TipoValorRegistro.DWord:
                // O DWORD é salvo como inteiro COM sinal; unchecked preserva o padrão de bits (ex.: 0xFFFFFFFF).
                chave.SetValue(valor.Nome, unchecked((int)(valor.Numero ?? 0)), RegistryValueKind.DWord);
                break;
            case TipoValorRegistro.QWord:
                chave.SetValue(valor.Nome, valor.Numero ?? 0L, RegistryValueKind.QWord);
                break;
            default:
                chave.SetValue(valor.Nome, valor.Binario ?? Array.Empty<byte>(), RegistryValueKind.Binary);
                break;
        }
    }

    public void ExcluirChaveComSubchaves(string caminho)
    {
        var (hive, subcaminho) = CaminhoRegistro.Separar(caminho);
        ExigirHive(hive, caminho);

        // Nunca apagar a raiz de um hive (subcaminho vazio): seria catastrófico. Segunda barreira, além da proteção de caminhos.
        if (subcaminho.Length == 0)
        {
            throw new InvalidOperationException($"Recusado: '{caminho}' é a raiz de um hive do registro.");
        }

        using var raiz = RegistryKey.OpenBaseKey(hive!.Value, RegistryView.Registry64);
        raiz.DeleteSubKeyTree(subcaminho, throwOnMissingSubKey: false);
    }

    public void ExcluirValor(string caminho, string nome)
    {
        using var chave = Abrir(caminho, escrita: true);
        chave?.DeleteValue(nome, throwOnMissingValue: false);
    }

    private static RegistryKey? Abrir(string caminho, bool escrita)
    {
        var (hive, subcaminho) = CaminhoRegistro.Separar(caminho);
        ExigirHive(hive, caminho);

        using var raiz = RegistryKey.OpenBaseKey(hive!.Value, RegistryView.Registry64);
        return subcaminho.Length == 0 ? raiz.OpenSubKey(string.Empty, escrita) : raiz.OpenSubKey(subcaminho, escrita);
    }

    private static void ExigirHive(RegistryHive? hive, string caminho)
    {
        if (hive is null)
        {
            throw new ArgumentException($"Caminho de registro inválido: '{caminho}'.", nameof(caminho));
        }
    }
}
