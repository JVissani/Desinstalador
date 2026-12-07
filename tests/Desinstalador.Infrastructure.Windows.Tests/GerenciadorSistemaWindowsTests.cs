using Desinstalador.Infrastructure.Windows.Desinstalacao;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

/// <summary>Confere os comandos montados para sc.exe/schtasks.exe e a leitura dos códigos de saída (sem executar nada).</summary>
public class GerenciadorSistemaWindowsTests
{
    private sealed class Processos : IExecutorProcessos
    {
        public List<SolicitacaoProcesso> Pedidos { get; } = new();

        public Func<SolicitacaoProcesso, int> Resposta { get; set; } = _ => 0;

        public Task<int> ExecutarAsync(SolicitacaoProcesso s, TimeSpan limite, CancellationToken ct = default)
        {
            Pedidos.Add(s);
            return Task.FromResult(Resposta(s));
        }
    }

    private readonly Processos _processos = new();

    private GerenciadorSistemaWindows Criar()
        => new(_processos, new OpcoesSistema(), NullLogger<GerenciadorSistemaWindows>.Instance);

    [Fact]
    public async Task Servico_para_e_depois_exclui_com_nome_entre_aspas_e_como_administrador()
    {
        await Criar().ExcluirServicoAsync("Foo Svc");

        Assert.Equal(new[] { "stop \"Foo Svc\"", "delete \"Foo Svc\"" }, _processos.Pedidos.Select(p => p.Argumentos));
        Assert.All(_processos.Pedidos, p =>
        {
            Assert.True(p.ComoAdministrador);
            Assert.EndsWith("sc.exe", p.Executavel);
            Assert.True(Path.IsPathRooted(p.Executavel) || p.Executavel.Contains("sc.exe"));
        });
    }

    [Theory]
    [InlineData(1062)]   // já estava parado
    [InlineData(1060)]   // não existe
    [InlineData(5)]      // não conseguiu parar: seguimos para excluir mesmo assim
    public async Task Falha_ao_parar_nao_impede_a_exclusao(int codigoStop)
    {
        _processos.Resposta = p => p.Argumentos.StartsWith("stop") ? codigoStop : 0;

        await Criar().ExcluirServicoAsync("Foo");

        Assert.Equal(2, _processos.Pedidos.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1060)]   // já não existe
    [InlineData(1072)]   // marcado para exclusão (sai no reinício)
    public async Task Codigos_que_significam_servico_excluido_sao_aceitos(int codigo)
    {
        _processos.Resposta = p => p.Argumentos.StartsWith("delete") ? codigo : 0;

        await Criar().ExcluirServicoAsync("Foo");   // não lança
    }

    [Fact]
    public async Task Exclusao_que_falha_lanca_com_o_codigo()
    {
        _processos.Resposta = p => p.Argumentos.StartsWith("delete") ? 5 : 0;

        var erro = await Assert.ThrowsAsync<IOException>(() => Criar().ExcluirServicoAsync("Foo"));

        Assert.Contains("5", erro.Message);
    }

    [Theory]
    [InlineData("Foo\" /f & calc")]
    [InlineData("-Foo")]
    [InlineData("")]
    public async Task Nome_de_servico_suspeito_nem_chega_ao_sistema(string nome)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Criar().ExcluirServicoAsync(nome));
        Assert.Empty(_processos.Pedidos);
    }

    [Fact]
    public async Task Tarefa_e_excluida_e_criada_com_schtasks()
    {
        await Criar().ExcluirTarefaAsync(@"\Foo\Atualizar");
        await Criar().CriarTarefaDeXmlAsync(@"\Foo\Atualizar", "/tmp/x.xml");

        Assert.Equal("/Delete /TN \"\\Foo\\Atualizar\" /F", _processos.Pedidos[0].Argumentos);
        Assert.Equal("/Create /TN \"\\Foo\\Atualizar\" /XML \"/tmp/x.xml\" /F", _processos.Pedidos[1].Argumentos);
        Assert.EndsWith("schtasks.exe", _processos.Pedidos[0].Executavel);
    }

    [Fact]
    public async Task Tarefa_com_falha_do_schtasks_lanca()
    {
        _processos.Resposta = _ => 1;

        await Assert.ThrowsAsync<IOException>(() => Criar().ExcluirTarefaAsync(@"\Foo"));
    }

    [Fact]
    public async Task Caminho_de_tarefa_com_travessia_ou_aspas_nem_chega_ao_sistema()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Criar().ExcluirTarefaAsync(@"\..\Windows"));
        await Assert.ThrowsAsync<ArgumentException>(() => Criar().CriarTarefaDeXmlAsync(@"\Foo", "a\"b.xml"));
        Assert.Empty(_processos.Pedidos);
    }
}
