using Desinstalador.Infrastructure.Windows.Registro;

namespace Desinstalador.Infrastructure.Windows.Tests;

/// <summary>Registro em memória com leitura e ESCRITA, para testar backup e remoção sem tocar o registro real.</summary>
internal sealed class RegistroEscritaFalso : IRegistroEscrita
{
    private readonly Dictionary<string, Dictionary<string, ValorRegistroSalvo>> _chaves = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Caminhos cuja exclusão deve falhar (para simular "sem permissão").</summary>
    public HashSet<string> FalharAoExcluir { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Exclusoes { get; } = new();

    public RegistroEscritaFalso Adicionar(string caminho, params ValorRegistroSalvo[] valores)
    {
        CriarChave(caminho);
        foreach (var valor in valores)
        {
            DefinirValor(caminho, valor);
        }

        return this;
    }

    public bool Existe(string caminho) => _chaves.ContainsKey(caminho);

    public IReadOnlyList<string> ListarSubchaves(string caminho)
    {
        var prefixo = caminho + "\\";
        return _chaves.Keys
            .Where(k => k.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase) && !k[prefixo.Length..].Contains('\\'))
            .Select(k => k[prefixo.Length..])
            .ToList();
    }

    public IReadOnlyList<ValorRegistroSalvo> LerValores(string caminho)
        => _chaves.TryGetValue(caminho, out var valores) ? valores.Values.ToList() : new List<ValorRegistroSalvo>();

    public void CriarChave(string caminho)
    {
        var partes = caminho.Split('\\');
        for (var i = 1; i <= partes.Length; i++)
        {
            var parcial = string.Join('\\', partes.Take(i));
            if (!_chaves.ContainsKey(parcial))
            {
                _chaves[parcial] = new Dictionary<string, ValorRegistroSalvo>(StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    public void DefinirValor(string caminho, ValorRegistroSalvo valor)
    {
        if (!_chaves.TryGetValue(caminho, out var valores))
        {
            throw new IOException($"A chave '{caminho}' não existe.");
        }

        valores[valor.Nome] = valor;
    }

    public void ExcluirChaveComSubchaves(string caminho)
    {
        if (FalharAoExcluir.Contains(caminho))
        {
            throw new UnauthorizedAccessException("acesso negado (simulado)");
        }

        Exclusoes.Add(caminho);
        foreach (var chave in _chaves.Keys.Where(k => k.Equals(caminho, StringComparison.OrdinalIgnoreCase)
                                                      || k.StartsWith(caminho + "\\", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            _chaves.Remove(chave);
        }
    }

    public void ExcluirValor(string caminho, string nome)
    {
        if (FalharAoExcluir.Contains(caminho + "\\" + nome))
        {
            throw new UnauthorizedAccessException("acesso negado (simulado)");
        }

        Exclusoes.Add(caminho + "\\" + nome);
        if (_chaves.TryGetValue(caminho, out var valores))
        {
            valores.Remove(nome);
        }
    }
}
