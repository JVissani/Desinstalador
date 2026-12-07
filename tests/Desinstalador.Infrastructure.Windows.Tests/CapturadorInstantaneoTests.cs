using Desinstalador.Core.Modelos;
using Desinstalador.Core.Monitor;
using Desinstalador.Infrastructure.Windows.Monitor;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class CapturadorInstantaneoTests : IDisposable
{
    private readonly PastaTemporaria _area = new();
    private readonly RegistroFalso _registro = new();

    public void Dispose() => _area.Dispose();

    private CapturadorInstantaneo Criar(Action<OpcoesMonitor>? ajustar = null)
    {
        var opcoes = new OpcoesMonitor
        {
            PastasArquivos = new List<string> { _area.Caminho },
            ChavesRegistro = new List<string> { @"HKLM\SOFTWARE" },
        };
        ajustar?.Invoke(opcoes);
        return new CapturadorInstantaneo(_registro, opcoes, NullLogger<CapturadorInstantaneo>.Instance);
    }

    [Fact]
    public void Captura_arquivos_pastas_chaves_e_valores()
    {
        File.WriteAllText(_area.CriarArquivo("Acme", "app.dll"), "abc");
        _registro.Adicionar(@"HKLM\SOFTWARE\Acme", new Dictionary<string, object?> { ["Versao"] = "1.0" });

        var foto = Criar().Capturar();

        Assert.True(foto.TentarObter(TipoResiduo.Pasta, Path.Combine(_area.Caminho, "Acme"), out _));
        Assert.True(foto.TentarObter(TipoResiduo.Arquivo, Path.Combine(_area.Caminho, "Acme", "app.dll"), out var arq));
        Assert.StartsWith("3|", arq!.Assinatura);
        Assert.True(foto.TentarObter(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\Acme", out _));
        Assert.True(foto.TentarObter(TipoResiduo.ValorRegistro, @"HKLM\SOFTWARE\Acme\Versao", out _));
    }

    [Fact]
    public void Antes_e_depois_de_instalar_a_diferenca_mostra_o_que_o_instalador_criou()
    {
        var capturador = Criar();
        var antes = capturador.Capturar();

        File.WriteAllText(_area.CriarArquivo("Acme", "app.exe"), "x");
        _registro.Adicionar(@"HKLM\SOFTWARE\Acme", new Dictionary<string, object?> { ["Caminho"] = @"C:\Acme" });
        var depois = capturador.Capturar();

        var dif = ComparadorInstantaneos.Comparar(antes, depois);

        Assert.Contains(dif.Adicionados, e => e.Tipo == TipoResiduo.Arquivo && e.Caminho.EndsWith("app.exe"));
        Assert.Contains(dif.Adicionados, e => e.Tipo == TipoResiduo.ChaveRegistro && e.Caminho == @"HKLM\SOFTWARE\Acme");
        Assert.Contains(dif.Adicionados, e => e.Tipo == TipoResiduo.ValorRegistro && e.Caminho == @"HKLM\SOFTWARE\Acme\Caminho");
        Assert.Empty(dif.Removidos);
    }

    [Fact]
    public void Valor_de_registro_mudado_aparece_como_alterado()
    {
        _registro.Adicionar(@"HKLM\SOFTWARE\Acme", new Dictionary<string, object?> { ["V"] = "1" });
        var capturador = Criar();
        var antes = capturador.Capturar();

        _registro.Adicionar(@"HKLM\SOFTWARE\Acme", new Dictionary<string, object?> { ["V"] = "2" });
        var dif = ComparadorInstantaneos.Comparar(antes, capturador.Capturar());

        Assert.Equal(new[] { @"HKLM\SOFTWARE\Acme\V" }, dif.Alterados.Select(e => e.Caminho));
    }

    [Fact]
    public void Respeita_a_profundidade_maxima_do_registro()
    {
        _registro.Adicionar(@"HKLM\SOFTWARE\A\B\C");

        var foto = Criar(o => o.ProfundidadeRegistro = 2).Capturar();   // níveis abaixo da raiz monitorada

        Assert.True(foto.TentarObter(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\A", out _));
        Assert.True(foto.TentarObter(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\A\B", out _));
        Assert.False(foto.TentarObter(TipoResiduo.ChaveRegistro, @"HKLM\SOFTWARE\A\B\C", out _));
    }

    [Fact]
    public void Passou_do_limite_a_foto_e_marcada_como_truncada()
    {
        for (var i = 0; i < 10; i++)
        {
            _area.CriarArquivo($"f{i}.txt");
        }

        var foto = Criar(o => o.MaximoEntradas = 5).Capturar();

        Assert.True(foto.Truncado);
        Assert.Equal(5, foto.Quantidade);
    }

    [Fact]
    public void Pasta_inexistente_e_ignorada_sem_erro()
    {
        var foto = Criar(o => o.PastasArquivos = new List<string> { Path.Combine(_area.Caminho, "nao-existe") }).Capturar();

        Assert.False(foto.Truncado);
    }

    [Fact]
    public void Captura_cancelada_lanca_operacao_cancelada()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => Criar().Capturar(cts.Token));
    }

    [Fact]
    public void Assinatura_de_dados_binarios_e_listas_e_estavel_e_distingue_conteudo()
    {
        Assert.Equal(CapturadorInstantaneo.AssinaturaDe(new byte[] { 1, 2 }), CapturadorInstantaneo.AssinaturaDe(new byte[] { 1, 2 }));
        Assert.NotEqual(CapturadorInstantaneo.AssinaturaDe(new byte[] { 1, 2 }), CapturadorInstantaneo.AssinaturaDe(new byte[] { 1, 3 }));
        Assert.NotEqual(CapturadorInstantaneo.AssinaturaDe(new[] { "a", "b" }), CapturadorInstantaneo.AssinaturaDe(new[] { "ab" }));
    }
}
