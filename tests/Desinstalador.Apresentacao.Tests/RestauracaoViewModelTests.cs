using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class RestauracaoViewModelTests
{
    private readonly BackupFalso _backup = new();

    private RestauracaoViewModel Criar() => new(_backup, NullLogger<RestauracaoViewModel>.Instance);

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
