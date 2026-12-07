using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class ExcluirBackupTests : IDisposable
{
    private readonly PastaTemporaria _area = new();
    private readonly PastaTemporaria _backups = new();
    private readonly RegistroEscritaFalso _registro = new();

    public void Dispose()
    {
        _area.Dispose();
        _backups.Dispose();
    }

    private ServicoBackup Criar() => new(new OpcoesBackup { PastaRaiz = _backups.Caminho }, _registro, NullLogger<ServicoBackup>.Instance);

    private async Task<PontoRestauracao> NovoPonto(ServicoBackup s)
    {
        var pasta = _area.Criar("Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "x");
        return await s.CriarAsync("t", new[] { new ItemResidual(TipoResiduo.Pasta, pasta, NivelSeguranca.Seguro, 90, new[] { "m" }, true) });
    }

    [Fact]
    public async Task Exclui_a_pasta_do_ponto_e_ele_some_da_lista()
    {
        var s = Criar();
        var ponto = await NovoPonto(s);

        await s.ExcluirAsync(ponto);

        Assert.False(Directory.Exists(ponto.CaminhoArquivoBackup));
        Assert.Empty(await s.ListarAsync());
    }

    [Fact]
    public async Task Excluir_ponto_que_nao_existe_mais_nao_falha()
    {
        var s = Criar();
        var ponto = await NovoPonto(s);
        await s.ExcluirAsync(ponto);

        await s.ExcluirAsync(ponto);   // segunda vez: idempotente
    }

    [Fact]
    public async Task Usa_o_Id_e_ignora_o_caminho_do_objeto_recebido()
    {
        var s = Criar();
        var ponto = await NovoPonto(s);
        var alheia = _area.Criar("NaoApagar");
        File.WriteAllText(Path.Combine(alheia, "importante.txt"), "x");

        // Um objeto adulterado aponta para uma pasta fora dos backups, mas com o Id de um ponto real.
        await s.ExcluirAsync(ponto with { CaminhoArquivoBackup = alheia });

        Assert.True(File.Exists(Path.Combine(alheia, "importante.txt")));   // a pasta alheia ficou intacta
        Assert.False(Directory.Exists(ponto.CaminhoArquivoBackup));                          // quem foi apagado é o backup do Id
    }

    [Fact]
    public async Task Apaga_copias_somente_leitura()
    {
        var s = Criar();
        var ponto = await NovoPonto(s);
        foreach (var f in Directory.EnumerateFiles(ponto.CaminhoArquivoBackup, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(f, FileAttributes.ReadOnly);
        }

        await s.ExcluirAsync(ponto);

        Assert.False(Directory.Exists(ponto.CaminhoArquivoBackup));
    }

    [Fact]
    public async Task Excluir_um_ponto_nao_mexe_nos_outros()
    {
        var s = Criar();
        var a = await NovoPonto(s);
        _area.Criar("Foo");   // a pasta de origem ainda existe: o segundo backup é válido
        var b = await s.CriarAsync("b", new[] { new ItemResidual(TipoResiduo.Pasta, _area.Criar("Foo"), NivelSeguranca.Seguro, 90, new[] { "m" }, true) });

        await s.ExcluirAsync(a);

        Assert.Equal(b.Id, Assert.Single(await s.ListarAsync()).Id);
    }
}
