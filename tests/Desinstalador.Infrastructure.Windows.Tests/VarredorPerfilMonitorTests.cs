using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Monitor;
using Desinstalador.Core.Varredura;
using Desinstalador.Infrastructure.Windows.Varredura;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class VarredorPerfilMonitorTests : IDisposable
{
    private readonly PastaTemporaria _area = new();
    private readonly RegistroFalso _registro = new();
    private readonly PerfisFalso _perfis = new();

    public void Dispose() => _area.Dispose();

    private sealed class PerfisFalso : IRepositorioPerfis
    {
        public List<PerfilInstalacao> Lista { get; } = new();

        public Task SalvarAsync(PerfilInstalacao perfil, CancellationToken cancelamento = default) { Lista.Add(perfil); return Task.CompletedTask; }

        public Task<IReadOnlyList<PerfilInstalacao>> ListarAsync(CancellationToken cancelamento = default) => Task.FromResult<IReadOnlyList<PerfilInstalacao>>(Lista);

        public Task<PerfilInstalacao?> BuscarPorProgramaAsync(string programaId, CancellationToken cancelamento = default)
            => Task.FromResult(Lista.FirstOrDefault(p => p.ProgramaId == programaId));

        public Task ExcluirAsync(Guid id, CancellationToken cancelamento = default) => Task.CompletedTask;
    }

    private List<CandidatoResiduo> Buscar(string programaId)
    {
        var alvo = new ProgramaInstalado { Id = programaId, Nome = "Zeta", Editora = "Z" };
        return new VarredorPerfilMonitor(_perfis, _registro)
            .Buscar(alvo, new TermosBusca(alvo), CancellationToken.None).ToList();
    }

    [Fact]
    public void Devolve_so_o_que_ainda_existe_marcado_como_confirmado()
    {
        var pasta = _area.Criar("Zeta");
        _registro.Adicionar(@"HKLM\SOFTWARE\Zeta", new Dictionary<string, object?> { ["V"] = "1" });
        _perfis.Lista.Add(new PerfilInstalacao
        {
            ProgramaId = "zeta",
            Itens =
            {
                new ItemPerfil(TipoResiduo.Pasta, pasta),
                new ItemPerfil(TipoResiduo.Pasta, Path.Combine(_area.Caminho, "ja-removida")),
                new ItemPerfil(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Zeta"),
                new ItemPerfil(TipoResiduo.ValorRegistro, @"HKLM\SOFTWARE\Zeta\V"),
                new ItemPerfil(TipoResiduo.ValorRegistro, @"HKLM\SOFTWARE\Zeta\NaoExiste"),
            },
        });

        var candidatos = Buscar("zeta");

        Assert.Equal(3, candidatos.Count);
        Assert.All(candidatos, c => Assert.True(c.ConfirmadoPeloMonitor));
        Assert.DoesNotContain(candidatos, c => c.Caminho.EndsWith("ja-removida") || c.Caminho.EndsWith("NaoExiste"));
    }

    [Fact]
    public void Programa_sem_perfil_nao_devolve_nada()
        => Assert.Empty(Buscar("outro"));
}
