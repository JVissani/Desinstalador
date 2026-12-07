using Desinstalador.Infrastructure.Windows.Registro;

namespace Desinstalador.Infrastructure.Windows.Tests;

/// <summary>Registro em memória para testes: chaves e valores definidos pelo próprio teste.</summary>
internal sealed class RegistroFalso : IRepositorioRegistro
{
    private readonly Dictionary<string, Dictionary<string, object?>> _chaves = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Cria a chave (e todas as ancestrais), opcionalmente com valores.</summary>
    public RegistroFalso Adicionar(string caminho, IDictionary<string, object?>? valores = null)
    {
        var partes = caminho.Split('\\');
        for (var i = 1; i <= partes.Length; i++)
        {
            var parcial = string.Join('\\', partes.Take(i));
            if (!_chaves.ContainsKey(parcial))
            {
                _chaves[parcial] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            }
        }

        if (valores is not null)
        {
            foreach (var (nome, valor) in valores)
            {
                _chaves[caminho][nome] = valor;
            }
        }

        return this;
    }

    public IReadOnlyList<string> ListarSubchaves(string caminho)
    {
        var prefixo = caminho + "\\";
        return _chaves.Keys
            .Where(k => k.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase) && !k[prefixo.Length..].Contains('\\'))
            .Select(k => k[prefixo.Length..])
            .ToList();
    }

    public IReadOnlyDictionary<string, object?> LerValores(string caminho)
        => _chaves.TryGetValue(caminho, out var valores) ? valores : new Dictionary<string, object?>();

    public bool Existe(string caminho) => _chaves.ContainsKey(caminho);
}
