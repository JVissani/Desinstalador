using System.IO.Pipes;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Elevado;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

internal sealed class BackupLocalFalso : IServicoBackup
{
    public List<PontoRestauracao> Pontos { get; } = new();

    public IReadOnlyCollection<ItemResidual>? Recebidos { get; private set; }

    public PontoRestauracao? Restaurado { get; private set; }

    public Exception? Falhar { get; set; }

    public List<Guid> Excluidos { get; } = new();

    public Task ExcluirAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        Excluidos.Add(ponto.Id);
        Pontos.RemoveAll(p => p.Id == ponto.Id);
        return Task.CompletedTask;
    }

    public Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        if (Falhar is not null)
        {
            throw Falhar;
        }

        Recebidos = itens;
        var n = 0;
        foreach (var item in itens)
        {
            n++;
            progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, n, itens.Count, item.Tipo, item.Caminho, EstadoItem.Iniciado));
            progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, n, itens.Count, item.Tipo, item.Caminho, EstadoItem.Concluido));
        }

        var p = new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, descricao, "/pasta/do/servico");
        Pontos.Add(p);
        return Task.FromResult(p);
    }

    public Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        Restaurado = ponto;
        return Task.FromResult(new ResultadoRestauracao(3, Array.Empty<string>()));
    }

    public Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default)
        => Task.FromResult<IReadOnlyList<PontoRestauracao>>(Pontos);
}

internal sealed class RemovedorLocalFalso : IRemovedorResiduos
{
    public IReadOnlyCollection<ItemResidual>? Recebidos { get; private set; }

    public bool Suporta(TipoResiduo tipo) => tipo != TipoResiduo.Servico;

    public Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        Recebidos = itens;
        var n = 0;
        foreach (var item in itens)
        {
            n++;
            progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, n, itens.Count, item.Tipo, item.Caminho, EstadoItem.Iniciado));
            progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, n, itens.Count, item.Tipo, item.Caminho, EstadoItem.Concluido));
        }

        return Task.FromResult(new ResultadoRemocao(itens.Count, Array.Empty<FalhaRemocao>()));
    }
}

internal sealed class AutorizadorFalso : IAutorizadorPipe
{
    public bool Permitir { get; set; } = true;

    public bool Autorizar(NamedPipeServerStream pipe) => Permitir;
}

public class ProtocoloTests
{
    [Fact]
    public async Task Mensagem_vai_e_volta_com_enums_e_listas()
    {
        var pedido = new RequisicaoElevada
        {
            Operacao = OperacaoElevada.Remover,
            Itens = new List<ItemResidual> { new(TipoResiduo.Pasta, @"C:\x", NivelSeguranca.Seguro, 90, new[] { "a", "b" }, true) },
        };
        using var fluxo = new MemoryStream();

        await Protocolo.EscreverAsync(fluxo, pedido, CancellationToken.None);
        fluxo.Position = 0;
        var lido = await Protocolo.LerAsync<RequisicaoElevada>(fluxo, 1024 * 1024, CancellationToken.None);

        Assert.Equal(OperacaoElevada.Remover, lido!.Operacao);
        var item = Assert.Single(lido.Itens!);
        Assert.Equal(TipoResiduo.Pasta, item.Tipo);
        Assert.Equal(new[] { "a", "b" }, item.Motivos);
        Assert.True(item.SelecionadoPorPadrao);
    }

    [Fact]
    public async Task Resultado_de_remocao_com_agendados_atravessa_o_protocolo()
    {
        var resposta = new RespostaElevada { Sucesso = true, Remocao = new ResultadoRemocao(2, Array.Empty<FalhaRemocao>(), AgendadosNoReinicio: 3) };
        using var fluxo = new MemoryStream();

        await Protocolo.EscreverAsync(fluxo, resposta, CancellationToken.None);
        fluxo.Position = 0;
        var lida = await Protocolo.LerAsync<RespostaElevada>(fluxo, 1024 * 1024, CancellationToken.None);

        Assert.Equal(3, lida!.Remocao!.AgendadosNoReinicio);
        Assert.True(lida.Remocao.PrecisaReiniciar);
        Assert.Equal(2, lida.Remocao.Removidos);
    }

    [Fact]
    public async Task Fluxo_vazio_devolve_null()
        => Assert.Null(await Protocolo.LerAsync<RequisicaoElevada>(new MemoryStream(), 1024, CancellationToken.None));

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F })]   // 2 GiB declarados
    [InlineData(new byte[] { 0, 0, 0, 0 })]               // zero
    [InlineData(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF })]   // negativo
    [InlineData(new byte[] { 1, 0 })]                      // cabeçalho cortado
    public async Task Tamanho_invalido_ou_cabecalho_cortado_e_recusado_sem_alocar(byte[] bytes)
        => await Assert.ThrowsAsync<InvalidDataException>(
            () => Protocolo.LerAsync<RequisicaoElevada>(new MemoryStream(bytes), 1024, CancellationToken.None));

    [Fact]
    public async Task Corpo_truncado_ou_json_invalido_e_recusado()
    {
        var truncado = new byte[] { 10, 0, 0, 0, 1, 2 };
        await Assert.ThrowsAsync<InvalidDataException>(() => Protocolo.LerAsync<RequisicaoElevada>(new MemoryStream(truncado), 1024, CancellationToken.None));

        var lixo = new byte[] { 3, 0, 0, 0, (byte)'x', (byte)'y', (byte)'z' };
        await Assert.ThrowsAsync<InvalidDataException>(() => Protocolo.LerAsync<RequisicaoElevada>(new MemoryStream(lixo), 1024, CancellationToken.None));
    }
}

public class ProcessadorElevadoTests
{
    private readonly BackupLocalFalso _backup = new();
    private readonly RemovedorLocalFalso _removedor = new();

    private ProcessadorElevado Criar(OpcoesElevado? opcoes = null)
        => new(_backup, _removedor, new ProtecaoCaminhos(), opcoes ?? new OpcoesElevado(), NullLogger<ProcessadorElevado>.Instance);

    private static ItemResidual Item(TipoResiduo tipo, string caminho)
        => new(tipo, caminho, NivelSeguranca.Seguro, 90, new[] { "t" }, true);

    [Fact]
    public async Task Ping_informa_os_tipos_suportados()
    {
        var r = await Criar().ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Ping }, default);

        Assert.True(r.Sucesso);
        Assert.Contains(TipoResiduo.Pasta, r.TiposSuportados!);
        Assert.DoesNotContain(TipoResiduo.Servico, r.TiposSuportados!);
    }

    [Fact]
    public async Task Excluir_backup_so_aceita_Id_conhecido()
    {
        var ponto = new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, "x", "/b");
        _backup.Pontos.Add(ponto);

        var ok = await Criar().ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.ExcluirBackup, PontoId = ponto.Id }, default);
        var desconhecido = await Criar().ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.ExcluirBackup, PontoId = Guid.NewGuid() }, default);
        var semId = await Criar().ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.ExcluirBackup }, default);

        Assert.True(ok.Sucesso);
        Assert.Equal(new[] { ponto.Id }, _backup.Excluidos);
        Assert.False(desconhecido.Sucesso);
        Assert.False(semId.Sucesso);
    }

    [Fact]
    public async Task Versao_diferente_e_recusada()
    {
        var r = await Criar().ProcessarAsync(new RequisicaoElevada { Versao = 99, Operacao = OperacaoElevada.Ping }, default);
        Assert.False(r.Sucesso);
    }

    [Fact]
    public async Task Backup_ignora_caminhos_protegidos_e_nao_os_copia()
    {
        var pedido = new RequisicaoElevada
        {
            Operacao = OperacaoElevada.CriarBackup,
            Descricao = "x",
            Itens = new List<ItemResidual>
            {
                Item(TipoResiduo.Pasta, @"C:\Windows\System32\config"),
                Item(TipoResiduo.Pasta, @"C:\Users\x\AppData\Local\Foo"),
                Item(TipoResiduo.Servico, "FooSvc"),   // nome de serviço não é caminho: segue
            },
        };

        var r = await Criar().ProcessarAsync(pedido, default);

        Assert.True(r.Sucesso);
        Assert.Equal(new[] { @"C:\Users\x\AppData\Local\Foo", "FooSvc" }, _backup.Recebidos!.Select(i => i.Caminho).ToArray());
    }

    [Fact]
    public async Task Restaurar_usa_o_caminho_do_cadastro_do_servico_e_nunca_o_do_cliente()
    {
        var ponto = await _backup.CriarAsync("legítimo", new[] { Item(TipoResiduo.Pasta, "x") });

        var r = await Criar().ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Restaurar, PontoId = ponto.Id }, default);

        Assert.True(r.Sucesso);
        Assert.Equal("/pasta/do/servico", _backup.Restaurado!.CaminhoArquivoBackup);
        Assert.Equal(3, r.Restauracao!.Restaurados);
    }

    [Fact]
    public async Task Restaurar_id_desconhecido_ou_ausente_falha()
    {
        var p = Criar();
        Assert.False((await p.ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Restaurar, PontoId = Guid.NewGuid() }, default)).Sucesso);
        Assert.False((await p.ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Restaurar }, default)).Sucesso);
        Assert.Null(_backup.Restaurado);
    }

    [Fact]
    public async Task Pedidos_sem_itens_ou_com_itens_demais_sao_recusados()
    {
        var p = Criar(new OpcoesElevado { MaximoItensPorPedido = 2 });

        Assert.False((await p.ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Remover }, default)).Sucesso);
        Assert.False((await p.ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Remover, Itens = new() }, default)).Sucesso);

        var tres = Enumerable.Range(0, 3).Select(i => Item(TipoResiduo.Pasta, $@"C:\Users\x\{i}")).ToList();
        Assert.False((await p.ProcessarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Remover, Itens = tres }, default)).Sucesso);
        Assert.Null(_removedor.Recebidos);
    }

    [Fact]
    public async Task Excecao_do_backup_vira_resposta_de_falha_e_nao_derruba()
    {
        _backup.Falhar = new IOException("disco cheio");

        var r = await Criar().ProcessarAsync(
            new RequisicaoElevada { Operacao = OperacaoElevada.CriarBackup, Itens = new() { Item(TipoResiduo.Pasta, @"C:\Users\x\Foo") } }, default);

        Assert.False(r.Sucesso);
        Assert.Contains("disco cheio", r.Erro);
    }
}

/// <summary>Cliente e servidor de verdade, conversando por um named pipe (sem ACL: ela é só do Windows).</summary>
public class PipeElevadoIntegracaoTests : IAsyncDisposable
{
    private readonly OpcoesElevado _opcoes = new()
    {
        NomePipe = "desinstalador-teste-" + Guid.NewGuid().ToString("N"),
        TempoLimiteConexao = TimeSpan.FromSeconds(5),
        TempoLimiteLeituraPedido = TimeSpan.FromSeconds(1),
    };

    private readonly BackupLocalFalso _backup = new();
    private readonly RemovedorLocalFalso _removedor = new();
    private readonly AutorizadorFalso _autorizador = new();
    private readonly CancellationTokenSource _parar = new();
    private readonly Task _servidor;

    public PipeElevadoIntegracaoTests()
    {
        var processador = new ProcessadorElevado(_backup, _removedor, new ProtecaoCaminhos(), _opcoes, NullLogger<ProcessadorElevado>.Instance);
        var servidor = new ServidorPipeElevado(
            processador,
            _autorizador,
            _ => new NamedPipeServerStream(_opcoes.NomePipe, PipeDirection.InOut, _opcoes.MaximoConexoes + 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous),
            _opcoes,
            NullLogger<ServidorPipeElevado>.Instance);

        _servidor = Task.Run(() => servidor.ExecutarAsync(_parar.Token));
    }

    public async ValueTask DisposeAsync()
    {
        _parar.Cancel();
        try
        {
            await _servidor.WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            // encerramento: tanto faz
        }

        _parar.Dispose();
    }

    private static ItemResidual Item(string caminho)
        => new(TipoResiduo.Pasta, caminho, NivelSeguranca.Seguro, 90, new[] { "t" }, true);

    [Fact]
    public async Task Ping_pelo_pipe_devolve_tipos_suportados()
    {
        var tipos = await new ClientePipeElevado(_opcoes).TentarConectarAsync(TimeSpan.FromSeconds(5));

        Assert.NotNull(tipos);
        Assert.Contains(TipoResiduo.Pasta, tipos!);
    }

    [Fact]
    public async Task Fluxo_completo_com_adaptadores_remotos_backup_remocao_listar_e_restaurar()
    {
        var cliente = new ClientePipeElevado(_opcoes);
        var backup = new ServicoBackupRemoto(cliente);
        var removedor = new RemovedorResiduosRemoto(cliente, new[] { TipoResiduo.Pasta });
        var orquestrador = new ServicoLimpezaResiduos(backup, removedor);

        var r = await orquestrador.LimparAsync("Foo", new[] { Item(@"C:\Users\x\Foo") });

        Assert.False(r.BackupFalhou);
        Assert.Equal(1, r.Remocao.Removidos);
        Assert.Equal(@"C:\Users\x\Foo", _removedor.Recebidos!.Single().Caminho);

        var pontos = await backup.ListarAsync();
        Assert.Equal(r.PontoRestauracao!.Id, pontos.Single().Id);

        var restauracao = await backup.RestaurarAsync(pontos[0]);
        Assert.Equal(3, restauracao.Restaurados);
    }

    [Fact]
    public async Task Progresso_item_a_item_chega_em_ordem_pelo_pipe_antes_do_resultado()
    {
        var cliente = new ClientePipeElevado(_opcoes);
        var orquestrador = new ServicoLimpezaResiduos(new ServicoBackupRemoto(cliente), new RemovedorResiduosRemoto(cliente, new[] { TipoResiduo.Pasta }));
        var eventos = new List<ProgressoItem>();
        var progresso = new ProgressoDireto<ProgressoItem>(p => { lock (eventos) { eventos.Add(p); } });

        var r = await orquestrador.LimparAsync("Foo", new[] { Item(@"C:\Users\x\A"), Item(@"C:\Users\x\B") }, default, progresso);

        Assert.Equal(2, r.Remocao.Removidos);
        // Backup (iniciado, concluído) de A e B; depois remoção (iniciado, concluído) de A e B — na ordem em que aconteceram.
        Assert.Equal(
            new[]
            {
                (FaseLimpeza.Backup, 1, EstadoItem.Iniciado), (FaseLimpeza.Backup, 1, EstadoItem.Concluido),
                (FaseLimpeza.Backup, 2, EstadoItem.Iniciado), (FaseLimpeza.Backup, 2, EstadoItem.Concluido),
                (FaseLimpeza.Remocao, 1, EstadoItem.Iniciado), (FaseLimpeza.Remocao, 1, EstadoItem.Concluido),
                (FaseLimpeza.Remocao, 2, EstadoItem.Iniciado), (FaseLimpeza.Remocao, 2, EstadoItem.Concluido),
            },
            eventos.Select(e => (e.Fase, e.Indice, e.Estado)).ToArray());
        Assert.Equal(@"C:\Users\x\B", eventos[^1].Caminho);
    }

    [Fact]
    public async Task Backup_que_falha_no_servico_vira_excecao_e_nada_e_removido()
    {
        _backup.Falhar = new IOException("sem espaço");
        var cliente = new ClientePipeElevado(_opcoes);
        var orquestrador = new ServicoLimpezaResiduos(new ServicoBackupRemoto(cliente), new RemovedorResiduosRemoto(cliente, new[] { TipoResiduo.Pasta }));

        var r = await orquestrador.LimparAsync("Foo", new[] { Item(@"C:\Users\x\Foo") });

        Assert.True(r.BackupFalhou);
        Assert.Contains("sem espaço", r.ErroBackup);
        Assert.Null(_removedor.Recebidos);
    }

    [Fact]
    public async Task Cliente_nao_autorizado_e_recusado_e_nada_executa()
    {
        _autorizador.Permitir = false;
        var cliente = new ClientePipeElevado(_opcoes);

        var resposta = await cliente.EnviarAsync(new RequisicaoElevada { Operacao = OperacaoElevada.Remover, Itens = new() { Item(@"C:\Users\x\Foo") } });

        Assert.False(resposta.Sucesso);
        Assert.Contains("Acesso negado", resposta.Erro);
        Assert.Null(_removedor.Recebidos);

        // O adaptador remoto transforma a recusa em falha de cada item (nenhum é dado como removido).
        var remocao = await new RemovedorResiduosRemoto(cliente, new[] { TipoResiduo.Pasta }).RemoverAsync(new[] { Item(@"C:\Users\x\Foo") });
        Assert.Equal(0, remocao.Removidos);
        Assert.Contains("Acesso negado", remocao.Falhas.Single().Erro);
    }

    [Fact]
    public async Task Lixo_no_pipe_nao_derruba_o_servidor()
    {
        await using (var ruim = new NamedPipeClientStream(".", _opcoes.NomePipe, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await ruim.ConnectAsync(5000);
            await ruim.WriteAsync(new byte[] { 0xFF, 0xFF, 0xFF, 0x7F, 1, 2, 3 });
            await ruim.FlushAsync();
        }

        // Um cliente calado também não pode travar o serviço (o tempo limite de leitura libera a vaga).
        await using var mudo = new NamedPipeClientStream(".", _opcoes.NomePipe, PipeDirection.InOut, PipeOptions.Asynchronous);
        await mudo.ConnectAsync(5000);

        var tipos = await new ClientePipeElevado(_opcoes).TentarConectarAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(tipos);
    }

    [Fact]
    public async Task Sem_servidor_o_cliente_devolve_falha_em_vez_de_travar()
    {
        var cliente = new ClientePipeElevado(_opcoes with { NomePipe = "nao-existe-" + Guid.NewGuid().ToString("N") });

        var tipos = await cliente.TentarConectarAsync(TimeSpan.FromMilliseconds(300));

        Assert.Null(tipos);
    }
}
