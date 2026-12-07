using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class RestauracaoViewModelTests
{
    private readonly BackupFalso _backup = new();

    private RestauracaoViewModel Criar() => new(_backup, NullLogger<RestauracaoViewModel>.Instance, new Desinstalador.Core.Limpeza.ExpiracaoBackups(_backup));

    [Fact]
    public async Task Excluir_apaga_so_o_ponto_escolhido_e_recarrega()
    {
        var a = new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, "a", "x");
        var b = new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, "b", "x");
        _backup.Pontos.Add(a);
        _backup.Pontos.Add(b);
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);

        await vm.ExcluirCommand.ExecuteAsync(a);

        Assert.Equal(new[] { a.Id }, _backup.Excluidos);
        Assert.Equal(b.Id, Assert.Single(vm.Pontos).Id);
        Assert.Contains("excluído", vm.Mensagem);
    }

    [Fact]
    public async Task Limpar_antigos_respeita_o_minimo_e_informa_a_quantidade()
    {
        for (var i = 0; i < 5; i++)
        {
            _backup.Pontos.Add(new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(-200 - i), $"p{i}", "x"));
        }

        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);
        await vm.LimparAntigosCommand.ExecuteAsync(null);

        Assert.Equal(2, _backup.Excluidos.Count);   // 5 velhos - 3 mantidos
        Assert.Equal(3, vm.Pontos.Count);
        Assert.Contains("2 ponto(s)", vm.Mensagem);
    }

    [Fact]
    public async Task Limpar_antigos_sem_nada_a_limpar_avisa()
    {
        _backup.Pontos.Add(new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, "novo", "x"));
        var vm = Criar();

        await vm.LimparAntigosCommand.ExecuteAsync(null);

        Assert.Contains("Nenhum ponto antigo", vm.Mensagem);
    }

    [Fact]
    public async Task Carregar_lista_os_pontos()
    {
        _backup.Pontos.Add(new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, "a", "x"));
        var vm = Criar();

        await vm.CarregarCommand.ExecuteAsync(null);

        Assert.Single(vm.Pontos);
        Assert.Equal(string.Empty, vm.Mensagem);
        Assert.False(vm.EstaOcupado);
    }

    [Fact]
    public async Task Carregar_sem_pontos_avisa()
    {
        var vm = Criar();
        await vm.CarregarCommand.ExecuteAsync(null);
        Assert.Contains("Nenhum", vm.Mensagem);
    }

    [Fact]
    public async Task Restaurar_com_falhas_mostra_cada_uma()
    {
        _backup.Restauracao = new ResultadoRestauracao(2, new[] { "a: em uso" });
        var vm = Criar();

        await vm.RestaurarCommand.ExecuteAsync(new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, "a", "x"));

        Assert.Equal(1, _backup.Restauracoes);
        Assert.Contains("a: em uso", vm.Falhas);
        Assert.Contains("1 falha", vm.Mensagem);
    }

    [Fact]
    public async Task Restaurar_nulo_nao_faz_nada()
    {
        var vm = Criar();
        await vm.RestaurarCommand.ExecuteAsync(null);
        Assert.Equal(0, _backup.Restauracoes);
    }
}
