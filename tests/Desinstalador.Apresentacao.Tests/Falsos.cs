using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Apresentacao.Tests;

internal static class Dados
{
    public static ProgramaInstalado Programa(string nome = "Foo") => new() { Id = nome, Nome = nome, Editora = "Acme" };

    public static ItemResidual Item(string caminho, NivelSeguranca nivel, bool padrao = false, TipoResiduo tipo = TipoResiduo.Pasta)
        => new(tipo, caminho, nivel, 50, new[] { "motivo" }, padrao);
}

internal sealed class ExecutorFalso : IExecutorDesinstalacao
{
    public ResultadoDesinstalacao Resultado { get; set; } = new(true, 0);

    public Exception? Lancar { get; set; }

    public int Chamadas { get; private set; }

    public Task<ResultadoDesinstalacao> ExecutarAsync(ProgramaInstalado programa, ModoDesinstalacao modo, CancellationToken cancelamento = default)
    {
        Chamadas++;
        if (Lancar is not null)
        {
            throw Lancar;
        }

        return Task.FromResult(Resultado);
    }
}

internal sealed class VarredorFalso : IVarredorResiduos
{
    public List<CandidatoResiduo> Candidatos { get; } = new();

    public Exception? Lancar { get; set; }

    public async IAsyncEnumerable<CandidatoResiduo> VarrerAsync(ProgramaInstalado alvo, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelamento = default)
    {
        await Task.Yield();
        if (Lancar is not null)
        {
            throw Lancar;
        }

        foreach (var c in Candidatos)
        {
            yield return c;
        }
    }
}

/// <summary>Classificador falso: devolve os itens prontos, sem regra (a regra real já é testada no Core).</summary>
internal sealed class ClassificadorFalso : IClassificadorResiduos
{
    public List<ItemResidual> Itens { get; } = new();

    public ItemResidual? Classificar(ContextoClassificacao contexto, CandidatoResiduo candidato) => null;

    public IReadOnlyList<ItemResidual> ClassificarLote(ContextoClassificacao contexto, IEnumerable<CandidatoResiduo> candidatos) => Itens;
}

internal sealed class BackupFalso : IServicoBackup
{
    public List<PontoRestauracao> Pontos { get; } = new();

    public Exception? FalharCriar { get; set; }

    public ResultadoRestauracao Restauracao { get; set; } = new(0, Array.Empty<string>());

    public int Restauracoes { get; private set; }

    public IReadOnlyCollection<ItemResidual>? Salvos { get; private set; }

    public Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default)
    {
        if (FalharCriar is not null)
        {
            throw FalharCriar;
        }

        Salvos = itens;
        var p = new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, descricao, "x");
        Pontos.Add(p);
        return Task.FromResult(p);
    }

    public Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        Restauracoes++;
        return Task.FromResult(Restauracao);
    }

    public Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default)
        => Task.FromResult<IReadOnlyList<PontoRestauracao>>(Pontos);
}

internal sealed class RemovedorFalso : IRemovedorResiduos
{
    public List<ItemResidual> Removidos { get; } = new();

    public bool Suporta(TipoResiduo tipo) => true;

    public Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default)
    {
        Removidos.AddRange(itens);
        return Task.FromResult(new ResultadoRemocao(itens.Count, Array.Empty<FalhaRemocao>()));
    }
}
