using Desinstalador.Core.Modelos;
using Desinstalador.Core.Monitor;
using Desinstalador.Infrastructure.Windows.Monitor;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class RepositorioPerfisTests : IDisposable
{
    private readonly PastaTemporaria _pasta = new();

    public void Dispose() => _pasta.Dispose();

    private RepositorioPerfisJson Criar() => new(Path.Combine(_pasta.Caminho, "perfis"), NullLogger<RepositorioPerfisJson>.Instance);

    private static PerfilInstalacao Perfil(string nome, string? programaId = null) => new()
    {
        Nome = nome,
        ProgramaId = programaId,
        Itens = { new ItemPerfil(TipoResiduo.Pasta, @"C:\Program Files\" + nome) },
    };

    [Fact]
    public async Task Salva_e_lista_preservando_os_dados()
    {
        var repo = Criar();
        var perfil = Perfil("Acme", "{ID}");

        await repo.SalvarAsync(perfil);
        var lidos = await repo.ListarAsync();

        var lido = Assert.Single(lidos);
        Assert.Equal(perfil.Id, lido.Id);
        Assert.Equal("{ID}", lido.ProgramaId);
        Assert.Equal(TipoResiduo.Pasta, lido.Itens[0].Tipo);
        Assert.Equal(@"C:\Program Files\Acme", lido.Itens[0].Caminho);
    }

    [Fact]
    public async Task Lista_vazia_quando_a_pasta_nao_existe()
        => Assert.Empty(await Criar().ListarAsync());

    [Fact]
    public async Task Busca_por_programa_ignora_maiusculas()
    {
        var repo = Criar();
        await repo.SalvarAsync(Perfil("A", "{abc}"));
        await repo.SalvarAsync(Perfil("B", "{xyz}"));

        var achado = await repo.BuscarPorProgramaAsync("{ABC}");

        Assert.Equal("A", achado!.Nome);
        Assert.Null(await repo.BuscarPorProgramaAsync("{nada}"));
    }

    [Fact]
    public async Task Perfil_corrompido_e_ignorado_sem_esconder_os_outros()
    {
        var repo = Criar();
        await repo.SalvarAsync(Perfil("Bom"));
        File.WriteAllText(Path.Combine(_pasta.Caminho, "perfis", "ruim.json"), "{ isto não é json");

        var lidos = await repo.ListarAsync();

        Assert.Equal("Bom", Assert.Single(lidos).Nome);
    }

    [Fact]
    public async Task Excluir_remove_so_o_perfil_pedido()
    {
        var repo = Criar();
        var a = Perfil("A");
        await repo.SalvarAsync(a);
        await repo.SalvarAsync(Perfil("B"));

        await repo.ExcluirAsync(a.Id);

        Assert.Equal("B", Assert.Single(await repo.ListarAsync()).Nome);
    }

    [Fact]
    public async Task Salvar_nao_deixa_arquivo_temporario()
    {
        var repo = Criar();
        await repo.SalvarAsync(Perfil("A"));

        Assert.Empty(Directory.GetFiles(Path.Combine(_pasta.Caminho, "perfis"), "*.tmp"));
    }
}
