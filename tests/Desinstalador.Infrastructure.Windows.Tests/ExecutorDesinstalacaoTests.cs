using System.ComponentModel;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Desinstalacao;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Desinstalacao;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class ExecutorDesinstalacaoTests
{
    private const string Guid = "{11111111-2222-3333-4444-555555555555}";

    /// <summary>Processo falso: registra o que foi pedido e devolve (ou lança) o que o teste definir.</summary>
    private sealed class ProcessosFalsos : IExecutorProcessos
    {
        public List<SolicitacaoProcesso> Pedidos { get; } = new();

        public Func<SolicitacaoProcesso, int> Comportamento { get; set; } = _ => 0;

        public Task<int> ExecutarAsync(SolicitacaoProcesso s, TimeSpan limite, CancellationToken ct = default)
        {
            Pedidos.Add(s);
            return Task.FromResult(Comportamento(s));
        }
    }

    /// <summary>Lista de programas falsa: devolve, a cada consulta, a próxima lista da fila (a última se repete).</summary>
    private sealed class ProgramasFalsos : IProvedorProgramas
    {
        private readonly Queue<IReadOnlyList<ProgramaInstalado>> _respostas;
        private IReadOnlyList<ProgramaInstalado> _ultima = Array.Empty<ProgramaInstalado>();

        public ProgramasFalsos(params IReadOnlyList<ProgramaInstalado>[] respostas)
        {
            _respostas = new Queue<IReadOnlyList<ProgramaInstalado>>(respostas);
        }

        public int Consultas { get; private set; }

        public Task<IReadOnlyList<ProgramaInstalado>> ListarAsync(CancellationToken cancelamento = default)
        {
            Consultas++;
            if (_respostas.Count > 0)
            {
                _ultima = _respostas.Dequeue();
            }

            return Task.FromResult(_ultima);
        }
    }

    private static readonly ProgramaInstalado Foo = new()
    {
        Id = "foo",
        Nome = "Foo",
        ComandoDesinstalacao = @"""C:\Program Files\Foo\un.exe""",
        Escopo = EscopoInstalacao.Maquina,
    };

    private static readonly OpcoesDesinstalacao OpcoesRapidas = new()
    {
        TempoVerificacao = TimeSpan.FromMilliseconds(1000),
        IntervaloVerificacao = TimeSpan.FromMilliseconds(10),
    };

    private static ExecutorDesinstalacao Criar(ProcessosFalsos processos, ProgramasFalsos programas, OpcoesDesinstalacao? opcoes = null)
        => new(processos, programas, opcoes ?? OpcoesRapidas, NullLogger<ExecutorDesinstalacao>.Instance);

    private static readonly IReadOnlyList<ProgramaInstalado> ComFoo = new[] { Foo };
    private static readonly IReadOnlyList<ProgramaInstalado> SemFoo = Array.Empty<ProgramaInstalado>();

    [Fact]
    public async Task Sucesso_quando_o_codigo_e_zero_e_o_programa_sai_da_lista()
    {
        var processos = new ProcessosFalsos();
        var resultado = await Criar(processos, new ProgramasFalsos(SemFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.True(resultado.Sucesso);
        var pedido = Assert.Single(processos.Pedidos);
        Assert.Equal(@"C:\Program Files\Foo\un.exe", pedido.Executavel);
        Assert.True(pedido.ComoAdministrador);   // programa instalado para a máquina
    }

    [Fact]
    public async Task Espera_a_remocao_aparecer_quando_o_desinstalador_termina_antes_do_trabalho_real()
    {
        // Cenário clássico: o processo original sai na hora, mas o programa só some da lista segundos depois.
        var programas = new ProgramasFalsos(ComFoo, ComFoo, SemFoo);

        var resultado = await Criar(new ProcessosFalsos(), programas).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.True(resultado.Sucesso);
        Assert.Equal(3, programas.Consultas);
    }

    [Fact]
    public async Task Falha_quando_o_programa_continua_na_lista_apos_o_tempo_de_verificacao()
    {
        // Exemplo: o usuário clicou em "Cancelar" na tela do desinstalador, que ainda assim saiu com código 0.
        var resultado = await Criar(new ProcessosFalsos(), new ProgramasFalsos(ComFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.False(resultado.Sucesso);
        Assert.Equal(0, resultado.CodigoSaida);
        Assert.Contains("ainda aparece", resultado.Mensagem);
    }

    [Fact]
    public async Task Verificacao_pode_ser_desligada()
    {
        var programas = new ProgramasFalsos(ComFoo);
        var opcoes = OpcoesRapidas with { VerificarRemocao = false };

        var resultado = await Criar(new ProcessosFalsos(), programas, opcoes).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.True(resultado.Sucesso);
        Assert.Equal(0, programas.Consultas);
    }

    [Fact]
    public async Task Msi_pedindo_reinicio_e_sucesso_e_informa_que_precisa_reiniciar()
    {
        var msi = Foo with { ComandoDesinstalacao = "MsiExec.exe /I" + Guid };
        var processos = new ProcessosFalsos { Comportamento = _ => 3010 };

        var resultado = await Criar(processos, new ProgramasFalsos(SemFoo)).ExecutarAsync(msi, ModoDesinstalacao.Padrao);

        Assert.True(resultado.Sucesso);
        Assert.True(resultado.PrecisaReiniciar);
        Assert.Equal("/x " + Guid, processos.Pedidos[0].Argumentos);
    }

    [Fact]
    public async Task Msi_1605_ja_removido_nao_precisa_verificar()
    {
        var msi = Foo with { ComandoDesinstalacao = "MsiExec.exe /X" + Guid };
        var programas = new ProgramasFalsos(ComFoo);

        var resultado = await Criar(new ProcessosFalsos { Comportamento = _ => 1605 }, programas).ExecutarAsync(msi, ModoDesinstalacao.Padrao);

        Assert.True(resultado.Sucesso);
        Assert.Equal(0, programas.Consultas);
    }

    [Fact]
    public async Task Codigo_de_saida_de_erro_vira_falha_sem_consultar_a_lista()
    {
        var programas = new ProgramasFalsos(SemFoo);

        var resultado = await Criar(new ProcessosFalsos { Comportamento = _ => 5 }, programas).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.False(resultado.Sucesso);
        Assert.Equal(5, resultado.CodigoSaida);
        Assert.Equal(0, programas.Consultas);
    }

    [Fact]
    public async Task Uac_negado_e_tratado_como_falha_amigavel_e_cita_o_programa()
    {
        var processos = new ProcessosFalsos { Comportamento = _ => throw new Win32Exception(1223, "cancelado") };

        var resultado = await Criar(processos, new ProgramasFalsos(SemFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.False(resultado.Sucesso);
        Assert.Equal(1223, resultado.CodigoSaida);
        Assert.Contains("Foo", resultado.Mensagem);
        Assert.Contains("administrador", resultado.Mensagem);
    }

    [Fact]
    public async Task Tempo_esgotado_vira_falha()
    {
        var processos = new ProcessosFalsos { Comportamento = _ => throw new TimeoutException("não terminou") };

        var resultado = await Criar(processos, new ProgramasFalsos(SemFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.False(resultado.Sucesso);
        Assert.Contains("Foo", resultado.Mensagem);
    }

    [Fact]
    public async Task Falha_ao_iniciar_o_processo_vira_falha_e_nao_excecao()
    {
        var processos = new ProcessosFalsos { Comportamento = _ => throw new Win32Exception(2, "arquivo não encontrado") };

        var resultado = await Criar(processos, new ProgramasFalsos(SemFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Padrao);

        Assert.False(resultado.Sucesso);
        Assert.Contains("Foo", resultado.Mensagem);
    }

    [Fact]
    public async Task Modo_forcado_nao_executa_processo_algum()
    {
        var processos = new ProcessosFalsos();

        var resultado = await Criar(processos, new ProgramasFalsos(ComFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Forcado);

        Assert.True(resultado.Sucesso);
        Assert.Empty(processos.Pedidos);
    }

    [Fact]
    public async Task Programa_sem_comando_retorna_falha_sem_executar()
    {
        var processos = new ProcessosFalsos();
        var semComando = Foo with { ComandoDesinstalacao = null };

        var resultado = await Criar(processos, new ProgramasFalsos(ComFoo)).ExecutarAsync(semComando, ModoDesinstalacao.Padrao);

        Assert.False(resultado.Sucesso);
        Assert.Empty(processos.Pedidos);
    }

    [Fact]
    public async Task Executavel_nao_permitido_nunca_chega_ao_executor_de_processos()
    {
        var processos = new ProcessosFalsos();
        var perigoso = Foo with { ComandoDesinstalacao = "cmd.exe /c del C:\\x" };

        var resultado = await Criar(processos, new ProgramasFalsos(ComFoo)).ExecutarAsync(perigoso, ModoDesinstalacao.Padrao);

        Assert.False(resultado.Sucesso);
        Assert.Empty(processos.Pedidos);
    }

    [Fact]
    public async Task Programa_do_usuario_nao_pede_elevacao()
    {
        var processos = new ProcessosFalsos();
        var doUsuario = Foo with { Escopo = EscopoInstalacao.Usuario };

        await Criar(processos, new ProgramasFalsos(SemFoo)).ExecutarAsync(doUsuario, ModoDesinstalacao.Padrao);

        Assert.False(processos.Pedidos[0].ComoAdministrador);
    }

    [Fact]
    public async Task Aviso_do_plano_aparece_na_mensagem_de_sucesso()
    {
        var resultado = await Criar(new ProcessosFalsos(), new ProgramasFalsos(SemFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Silencioso);

        Assert.True(resultado.Sucesso);
        Assert.Contains("silenciosa", resultado.Mensagem);
    }

    [Fact]
    public async Task Cancelamento_pelo_usuario_propaga_a_excecao()
    {
        var processos = new ProcessosFalsos { Comportamento = _ => throw new OperationCanceledException() };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Criar(processos, new ProgramasFalsos(SemFoo)).ExecutarAsync(Foo, ModoDesinstalacao.Padrao));
    }
}
