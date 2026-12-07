using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Tests;

public class ExpiracaoBackupsTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 7, 0, 0, 0, TimeSpan.Zero);

    private sealed class BackupFalso : IServicoBackup
    {
        public List<PontoRestauracao> Pontos { get; } = new();

        public HashSet<Guid> FalharEm { get; } = new();

        public List<Guid> Excluidos { get; } = new();

        public Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default)
            => Task.FromResult<IReadOnlyList<PontoRestauracao>>(Pontos.ToList());

        public Task ExcluirAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
        {
            if (FalharEm.Contains(ponto.Id))
            {
                throw new IOException("em uso");
            }

            Excluidos.Add(ponto.Id);
            return Task.CompletedTask;
        }

        public Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
            => throw new NotSupportedException();

        public Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
            => throw new NotSupportedException();
    }

    private readonly BackupFalso _backup = new();

    private PontoRestauracao Ponto(int diasAtras, string nome = "p")
    {
        var p = new PontoRestauracao(Guid.NewGuid(), Agora.AddDays(-diasAtras), nome, "/b");
        _backup.Pontos.Add(p);
        return p;
    }

    private ExpiracaoBackups Criar() => new(_backup, () => Agora);

    [Fact]
    public async Task Expira_so_os_mais_velhos_que_a_idade_maxima()
    {
        Ponto(1); Ponto(2); Ponto(3);                 // os 3 mais recentes: protegidos pelo mínimo
        var velho = Ponto(200);
        var medio = Ponto(100);
        var novo = Ponto(30);

        var r = await Criar().ExpirarAsync(new PoliticaExpiracao(TimeSpan.FromDays(90), MinimoManter: 3));

        Assert.Equal(2, r.Excluidos);
        Assert.Contains(velho.Id, _backup.Excluidos);
        Assert.Contains(medio.Id, _backup.Excluidos);
        Assert.DoesNotContain(novo.Id, _backup.Excluidos);
    }

    [Fact]
    public async Task Os_mais_recentes_nunca_expiram_mesmo_velhos()
    {
        Ponto(400); Ponto(500); Ponto(600); Ponto(700);

        var r = await Criar().ExpirarAsync(new PoliticaExpiracao(TimeSpan.FromDays(90), MinimoManter: 3));

        Assert.Equal(1, r.Excluidos);   // só o mais antigo: os 3 mais recentes ficam
    }

    [Fact]
    public async Task Minimo_zero_deixa_tudo_expirar()
    {
        Ponto(400); Ponto(500);

        var r = await Criar().ExpirarAsync(new PoliticaExpiracao(TimeSpan.FromDays(90), MinimoManter: 0));

        Assert.Equal(2, r.Excluidos);
    }

    [Fact]
    public async Task Nada_a_expirar_nao_exclui_nada()
    {
        Ponto(1); Ponto(2);

        var r = await Criar().ExpirarAsync(PoliticaExpiracao.Padrao);

        Assert.Equal(0, r.Excluidos);
        Assert.Empty(_backup.Excluidos);
    }

    [Fact]
    public async Task Falha_em_um_ponto_nao_impede_os_outros_e_e_reportada()
    {
        var ruim = Ponto(300, "ruim");
        var bom = Ponto(301, "bom");

        _backup.FalharEm.Add(ruim.Id);
        var r = await Criar().ExpirarAsync(new PoliticaExpiracao(TimeSpan.FromDays(90), MinimoManter: 0));

        Assert.Equal(1, r.Excluidos);
        Assert.Contains(bom.Id, _backup.Excluidos);
        Assert.Contains("ruim", Assert.Single(r.Falhas));
        Assert.True(r.TeveFalhas);
    }

    [Fact]
    public async Task Listar_expirados_nao_apaga_nada()
    {
        Ponto(300); Ponto(1); Ponto(2); Ponto(3);

        var lista = await Criar().ListarExpiradosAsync(PoliticaExpiracao.Padrao);

        Assert.Single(lista);
        Assert.Empty(_backup.Excluidos);
    }
}
