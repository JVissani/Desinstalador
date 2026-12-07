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

/// <summary>Registro falso: por padrão o programa já saiu (o caso feliz). Os testes trocam a situação entre as chamadas.</summary>
internal sealed class VerificadorFalso : IVerificadorInstalacao
{
    public SituacaoInstalacao Situacao { get; set; } = SituacaoInstalacao.NaoInstalado;

    public Exception? Lancar { get; set; }

    public int Chamadas { get; private set; }

    public Task<SituacaoInstalacao> VerificarAsync(ProgramaInstalado programa, CancellationToken cancelamento = default)
    {
        Chamadas++;
        if (Lancar is not null)
        {
            throw Lancar;
        }

        return Task.FromResult(Situacao);
    }
}

internal sealed class VarredorFalso : IVarredorResiduos
{
    public List<CandidatoResiduo> Candidatos { get; } = new();

    public Exception? Lancar { get; set; }

    public int Chamadas { get; private set; }

    public async IAsyncEnumerable<CandidatoResiduo> VarrerAsync(ProgramaInstalado alvo, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancelamento = default)
    {
        Chamadas++;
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

    public Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        var i = 0;
        foreach (var item in itens)
        {
            i++;
            progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, i, itens.Count, item.Tipo, item.Caminho, EstadoItem.Iniciado));

            if (FalharCriar is not null)
            {
                progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, i, itens.Count, item.Tipo, item.Caminho, EstadoItem.Falhou, FalharCriar.Message));
                throw FalharCriar;
            }

            progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, i, itens.Count, item.Tipo, item.Caminho, EstadoItem.Concluido));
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

    public List<Guid> Excluidos { get; } = new();

    public Task ExcluirAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        Excluidos.Add(ponto.Id);
        Pontos.RemoveAll(p => p.Id == ponto.Id);
        return Task.CompletedTask;
    }
}

internal sealed class RemovedorFalso : IRemovedorResiduos
{
    public List<ItemResidual> Removidos { get; } = new();

    /// <summary>Caminhos que "falham" ao remover (para simular arquivo em uso).</summary>
    public HashSet<string> FalharEm { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Caminhos "em uso" que o sistema agenda para apagar no próximo reinício.</summary>
    public HashSet<string> AgendarEm { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Suporta(TipoResiduo tipo) => true;

    public Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        var falhas = new List<FalhaRemocao>();
        var i = 0;
        var agendados = 0;
        foreach (var item in itens)
        {
            i++;
            progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, i, itens.Count, item.Tipo, item.Caminho, EstadoItem.Iniciado));

            if (AgendarEm.Contains(item.Caminho))
            {
                agendados++;
                progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, i, itens.Count, item.Tipo, item.Caminho, EstadoItem.AgendadoNoReinicio));
                continue;
            }

            if (FalharEm.Contains(item.Caminho))
            {
                falhas.Add(new FalhaRemocao(item, "em uso"));
                progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, i, itens.Count, item.Tipo, item.Caminho, EstadoItem.Falhou, "em uso"));
                continue;
            }

            Removidos.Add(item);
            progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, i, itens.Count, item.Tipo, item.Caminho, EstadoItem.Concluido));
        }

        return Task.FromResult(new ResultadoRemocao(itens.Count - falhas.Count - agendados, falhas, agendados));
    }
}
