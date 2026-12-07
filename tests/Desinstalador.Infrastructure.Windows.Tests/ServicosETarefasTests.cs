using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

/// <summary>Gerenciador falso: registra o que seria feito no Windows, sem executar nada.</summary>
internal sealed class GerenciadorSistemaFalso : IGerenciadorSistema
{
    public List<string> ServicosExcluidos { get; } = new();

    public List<string> TarefasExcluidas { get; } = new();

    public List<(string Nome, string Xml)> TarefasCriadas { get; } = new();

    public HashSet<string> FalharServicos { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task ExcluirServicoAsync(string nome, CancellationToken cancelamento = default)
    {
        if (FalharServicos.Contains(nome))
        {
            throw new IOException("acesso negado");
        }

        ServicosExcluidos.Add(nome);
        return Task.CompletedTask;
    }

    public Task ExcluirTarefaAsync(string caminho, CancellationToken cancelamento = default)
    {
        TarefasExcluidas.Add(caminho);
        return Task.CompletedTask;
    }

    public Task CriarTarefaDeXmlAsync(string caminho, string arquivoXml, CancellationToken cancelamento = default)
    {
        // Lemos o conteúdo agora: o teste confere que o XML entregue ao agendador é o original.
        TarefasCriadas.Add((caminho, File.ReadAllText(arquivoXml)));
        return Task.CompletedTask;
    }
}

public class ValidadorSistemaTests
{
    [Theory]
    [InlineData("FooUpdate", true)]
    [InlineData("Foo Service 2", true)]
    [InlineData("Foo\\Bar", false)]
    [InlineData("Foo/Bar", false)]
    [InlineData("Foo\"", false)]
    [InlineData("-Foo", false)]
    [InlineData("", false)]
    [InlineData("  ", false)]
    public void Nome_de_servico(string nome, bool esperado)
        => Assert.Equal(esperado, ValidadorSistema.NomeServicoValido(nome));

    [Theory]
    [InlineData(@"\Foo", true)]
    [InlineData(@"\Foo\Atualizar", true)]
    [InlineData(@"\", false)]
    [InlineData(@"Foo\Atualizar", false)]
    [InlineData(@"\Foo\..\..\Windows", false)]
    [InlineData(@"\Foo\.", false)]
    [InlineData(@"\Foo\\Bar", false)]
    [InlineData("\\Foo\"", false)]
    [InlineData(@"\Foo\*", false)]
    [InlineData(@"\Foo/Bar", false)]
    public void Caminho_de_tarefa(string caminho, bool esperado)
        => Assert.Equal(esperado, ValidadorSistema.CaminhoTarefaValido(caminho));

    [Theory]
    [InlineData(@"\Microsoft", true)]
    [InlineData(@"\Microsoft\Windows", true)]
    [InlineData(@"\microsoft\windows\Defrag\ScheduledDefrag", true)]
    [InlineData(@"\Microsoft\Office\Atualizar", false)]
    [InlineData(@"\MicrosoftFoo", false)]
    [InlineData(@"\Foo", false)]
    public void Tarefa_do_sistema(string caminho, bool esperado)
        => Assert.Equal(esperado, ValidadorSistema.TarefaDoSistema(caminho));

    [Theory]
    [InlineData(1L)]
    [InlineData(2L)]
    [InlineData(8L)]
    public void Drivers_sao_recusados(long tipo)
        => Assert.NotNull(ValidadorSistema.MotivoRecusaServico(tipo, @"C:\Program Files\Foo\foo.sys", new ProtecaoCaminhos()));

    [Fact]
    public void Servico_em_svchost_e_recusado()
        => Assert.Contains("svchost", ValidadorSistema.MotivoRecusaServico(32, @"C:\Windows\System32\svchost.exe -k netsvcs", new ProtecaoCaminhos())!);

    [Fact]
    public void Executavel_em_area_protegida_e_recusado()
        => Assert.NotNull(ValidadorSistema.MotivoRecusaServico(16, @"C:\Windows\System32\foo.exe", new ProtecaoCaminhos()));

    [Fact]
    public void Servico_comum_de_programa_e_aceito()
        => Assert.Null(ValidadorSistema.MotivoRecusaServico(16, "\"C:\\Program Files\\Foo\\foo.exe\" --service", new ProtecaoCaminhos()));
}

public class ServicosETarefasTests : IDisposable
{
    private const string ChaveServicos = @"HKLM\TESTE\Services";

    private readonly PastaTemporaria _tarefas = new();
    private readonly PastaTemporaria _backups = new();
    private readonly RegistroEscritaFalso _registro = new();
    private readonly GerenciadorSistemaFalso _sistema = new();

    public void Dispose()
    {
        _tarefas.Dispose();
        _backups.Dispose();
    }

    private OpcoesSistema Opcoes => new() { ChaveServicos = ChaveServicos, PastaTarefas = _tarefas.Caminho };

    private RemovedorResiduos Removedor(bool comSistema = true)
        => new(_registro, new ProtecaoCaminhos(), NullLogger<RemovedorResiduos>.Instance, comSistema ? _sistema : null, Opcoes);

    private ServicoBackup Backup()
        => new(new OpcoesBackup { PastaRaiz = _backups.Caminho }, _registro, NullLogger<ServicoBackup>.Instance, _sistema, Opcoes);

    private static ItemResidual Item(TipoResiduo tipo, string caminho)
        => new(tipo, caminho, NivelSeguranca.Seguro, 90, new[] { "teste" }, true);

    private void AdicionarServico(string nome, long tipo = 16, string imagem = "\"C:\\Program Files\\Foo\\foo.exe\"")
        => _registro.Adicionar(
            $@"{ChaveServicos}\{nome}",
            new ValorRegistroSalvo("Type", TipoValorRegistro.DWord, Numero: tipo),
            new ValorRegistroSalvo("ImagePath", TipoValorRegistro.ExpandString, Texto: imagem),
            new ValorRegistroSalvo("DisplayName", TipoValorRegistro.String, Texto: "Foo Service"));

    private string CriarTarefa(params string[] partes)
    {
        var arquivo = _tarefas.CriarArquivo(partes);
        File.WriteAllText(arquivo, $"<Task>{string.Join('/', partes)}</Task>");
        return arquivo;
    }

    // ---------------------------------------------------------------- remoção de serviços

    [Fact]
    public async Task Servico_comum_e_excluido_pelo_gerenciador()
    {
        AdicionarServico("FooSvc");

        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.Servico, "FooSvc") });

        Assert.Equal(1, r.Removidos);
        Assert.Equal(new[] { "FooSvc" }, _sistema.ServicosExcluidos);
    }

    [Fact]
    public async Task Servico_inexistente_e_idempotente_e_nao_chama_o_sistema()
    {
        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.Servico, "NaoExiste") });

        // Sem chave no registro, nem driver nem svchost: o serviço já não existe. Conta como removido, sem executar sc.exe.
        Assert.Equal(1, r.Removidos);
        Assert.Empty(_sistema.ServicosExcluidos);
    }

    [Fact]
    public async Task Driver_e_servico_do_svchost_sao_recusados()
    {
        AdicionarServico("Drv", tipo: 1, imagem: @"C:\Program Files\Foo\foo.sys");
        AdicionarServico("Host", tipo: 32, imagem: @"C:\Windows\System32\svchost.exe -k x");

        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.Servico, "Drv"), Item(TipoResiduo.Servico, "Host") });

        Assert.Equal(0, r.Removidos);
        Assert.Equal(2, r.Falhas.Count);
        Assert.Empty(_sistema.ServicosExcluidos);
    }

    [Fact]
    public async Task Nome_de_servico_com_barra_e_recusado()
    {
        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.Servico, @"Foo\Bar") });

        Assert.Equal(0, r.Removidos);
        Assert.Contains("inválido", r.Falhas.Single().Erro);
    }

    [Fact]
    public async Task Falha_em_um_servico_nao_impede_os_outros()
    {
        AdicionarServico("Ruim");
        AdicionarServico("Bom");
        _sistema.FalharServicos.Add("Ruim");

        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.Servico, "Ruim"), Item(TipoResiduo.Servico, "Bom") });

        Assert.Equal(1, r.Removidos);
        Assert.Equal("Ruim", r.Falhas.Single().Item.Caminho);
        Assert.Equal(new[] { "Bom" }, _sistema.ServicosExcluidos);
    }

    [Fact]
    public void Sem_gerenciador_servicos_e_tarefas_nao_sao_suportados()
    {
        var removedor = Removedor(comSistema: false);

        Assert.False(removedor.Suporta(TipoResiduo.Servico));
        Assert.False(removedor.Suporta(TipoResiduo.TarefaAgendada));
        Assert.True(Removedor().Suporta(TipoResiduo.Servico));
        Assert.True(Removedor().Suporta(TipoResiduo.TarefaAgendada));
    }

    // ---------------------------------------------------------------- remoção de tarefas

    [Fact]
    public async Task Tarefa_isolada_e_excluida_pelo_caminho()
    {
        CriarTarefa("Foo", "Atualizar");

        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.TarefaAgendada, @"\Foo\Atualizar") });

        Assert.Equal(1, r.Removidos);
        Assert.Equal(new[] { @"\Foo\Atualizar" }, _sistema.TarefasExcluidas);
    }

    [Fact]
    public async Task Pasta_de_tarefas_exclui_cada_tarefa_inclusive_em_subpastas()
    {
        CriarTarefa("Foo", "A");
        CriarTarefa("Foo", "Sub", "B");

        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.TarefaAgendada, @"\Foo") });

        Assert.Equal(1, r.Removidos);
        Assert.Equal(new[] { @"\Foo\A", @"\Foo\Sub\B" }, _sistema.TarefasExcluidas.OrderBy(t => t).ToArray());
    }

    [Theory]
    [InlineData(@"\Microsoft\Windows\Defrag\ScheduledDefrag")]
    [InlineData(@"\Microsoft\Windows")]
    [InlineData(@"\Foo\..\..\Windows")]
    [InlineData(@"Foo")]
    public async Task Tarefas_do_sistema_ou_com_caminho_perigoso_sao_recusadas(string caminho)
    {
        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.TarefaAgendada, caminho) });

        Assert.Equal(0, r.Removidos);
        Assert.Single(r.Falhas);
        Assert.Empty(_sistema.TarefasExcluidas);
    }

    [Fact]
    public async Task Tarefa_que_ja_nao_existe_e_idempotente()
    {
        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.TarefaAgendada, @"\Foo\Fantasma") });

        Assert.Equal(1, r.Removidos);
        Assert.Empty(_sistema.TarefasExcluidas);
    }

    // ---------------------------------------------------------------- backup e restauração

    [Fact]
    public async Task Servico_volta_inteiro_do_backup_com_tipo_e_imagem()
    {
        AdicionarServico("FooSvc");
        var backup = Backup();

        var ponto = await backup.CriarAsync("t", new[] { Item(TipoResiduo.Servico, "FooSvc") });
        _registro.ExcluirChaveComSubchaves($@"{ChaveServicos}\FooSvc");
        Assert.False(_registro.Existe($@"{ChaveServicos}\FooSvc"));

        var r = await backup.RestaurarAsync(ponto);

        Assert.True(r.Completa);
        var valores = _registro.LerValores($@"{ChaveServicos}\FooSvc");
        Assert.Equal(16, valores.Single(v => v.Nome == "Type").Numero);
        Assert.Contains("foo.exe", valores.Single(v => v.Nome == "ImagePath").Texto);
    }

    [Fact]
    public async Task Tarefa_volta_do_backup_com_o_xml_original()
    {
        CriarTarefa("Foo", "Atualizar");
        var backup = Backup();

        var ponto = await backup.CriarAsync("t", new[] { Item(TipoResiduo.TarefaAgendada, @"\Foo\Atualizar") });
        var r = await backup.RestaurarAsync(ponto);

        Assert.True(r.Completa);
        var (nome, xml) = Assert.Single(_sistema.TarefasCriadas);
        Assert.Equal(@"\Foo\Atualizar", nome);
        Assert.Equal("<Task>Foo/Atualizar</Task>", xml);
    }

    [Fact]
    public async Task Pasta_de_tarefas_volta_tarefa_por_tarefa_com_o_nome_certo()
    {
        CriarTarefa("Foo", "A");
        CriarTarefa("Foo", "Sub", "B");
        var backup = Backup();

        var ponto = await backup.CriarAsync("t", new[] { Item(TipoResiduo.TarefaAgendada, @"\Foo") });
        var r = await backup.RestaurarAsync(ponto);

        Assert.True(r.Completa);
        Assert.Equal(new[] { @"\Foo\A", @"\Foo\Sub\B" }, _sistema.TarefasCriadas.Select(t => t.Nome).OrderBy(n => n).ToArray());
    }

    [Fact]
    public async Task Xml_de_tarefa_corrompido_no_backup_nao_e_recriado()
    {
        CriarTarefa("Foo", "Atualizar");
        var backup = Backup();
        var ponto = await backup.CriarAsync("t", new[] { Item(TipoResiduo.TarefaAgendada, @"\Foo\Atualizar") });

        var copia = Directory.GetFiles(ponto.CaminhoArquivoBackup, "Atualizar", SearchOption.AllDirectories).Single();
        File.WriteAllText(copia, "adulterado");

        var r = await backup.RestaurarAsync(ponto);

        Assert.False(r.Completa);
        Assert.Contains("corrompido", r.Falhas.Single());
        Assert.Empty(_sistema.TarefasCriadas);
    }

    [Fact]
    public async Task Caminho_de_tarefa_que_escapa_da_pasta_nao_salva_nada()
    {
        var fora = Path.Combine(Path.GetDirectoryName(_tarefas.Caminho)!, "fora-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(fora, "segredo");
        try
        {
            var ponto = await Backup().CriarAsync("t", new[] { Item(TipoResiduo.TarefaAgendada, @"\..\" + Path.GetFileName(fora)) });

            Assert.Empty(Directory.GetFiles(ponto.CaminhoArquivoBackup, "fora-*", SearchOption.AllDirectories));
        }
        finally
        {
            File.Delete(fora);
        }
    }

    [Fact]
    public async Task Limpeza_completa_de_servico_e_tarefa_faz_backup_remove_e_desfaz()
    {
        AdicionarServico("FooSvc");
        CriarTarefa("Foo", "Atualizar");
        var backup = Backup();
        var servico = new ServicoLimpezaResiduos(backup, Removedor());

        var resultado = await servico.LimparAsync("Foo", new[]
        {
            Item(TipoResiduo.Servico, "FooSvc"),
            Item(TipoResiduo.TarefaAgendada, @"\Foo\Atualizar"),
        });

        Assert.False(resultado.BackupFalhou);
        Assert.Equal(2, resultado.Remocao.Removidos);
        Assert.Equal(new[] { "FooSvc" }, _sistema.ServicosExcluidos);
        Assert.Equal(new[] { @"\Foo\Atualizar" }, _sistema.TarefasExcluidas);

        // O gerenciador falso não apaga de verdade; simulamos o efeito no registro para provar a restauração.
        _registro.ExcluirChaveComSubchaves($@"{ChaveServicos}\FooSvc");
        var desfazer = await backup.RestaurarAsync(resultado.PontoRestauracao!);

        Assert.True(desfazer.Completa);
        Assert.True(_registro.Existe($@"{ChaveServicos}\FooSvc"));
        Assert.Single(_sistema.TarefasCriadas);
    }

    [Fact]
    public async Task Progresso_real_do_backup_e_da_remocao_inclui_item_recusado_e_falha()
    {
        var pasta = _tarefas.Criar("Dados", "Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "x");
        AdicionarServico("Drv", tipo: 1, imagem: @"C:\Program Files\Foo\foo.sys");
        var protegido = new ItemResidual(TipoResiduo.Pasta, @"C:\Windows\System32", NivelSeguranca.Protegido, 0, new[] { "t" }, false);
        var servico = new ServicoLimpezaResiduos(Backup(), Removedor());
        var eventos = new List<ProgressoItem>();

        var r = await servico.LimparAsync(
            "Foo",
            new[] { Item(TipoResiduo.Pasta, pasta), Item(TipoResiduo.Servico, "Drv"), protegido },
            default,
            new ProgressoDireto<ProgressoItem>(eventos.Add));

        // Protegido: recusado já na entrada (Total 0, só atualiza a linha).
        var recusado = eventos.Single(e => e.Caminho == @"C:\Windows\System32");
        Assert.Equal((FaseLimpeza.Remocao, EstadoItem.Falhou, 0), (recusado.Fase, recusado.Estado, recusado.Total));

        // Backup dos dois itens aceitos.
        Assert.Equal(2, eventos.Count(e => e.Fase == FaseLimpeza.Backup && e.Estado == EstadoItem.Concluido));

        // Pasta removida; driver recusado pelo removedor com o motivo.
        Assert.Contains(eventos, e => e.Fase == FaseLimpeza.Remocao && e.Caminho == pasta && e.Estado == EstadoItem.Concluido);
        var driver = eventos.Single(e => e.Fase == FaseLimpeza.Remocao && e.Caminho == "Drv" && e.Estado == EstadoItem.Falhou);
        Assert.Contains("driver", driver.Erro, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, r.Remocao.Removidos);
    }

    [Fact]
    public async Task Falha_no_backup_reporta_o_item_que_falhou()
    {
        var pasta = _tarefas.Criar("Dados", "Grande");
        File.WriteAllBytes(Path.Combine(pasta, "g.bin"), new byte[100]);
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho, LimiteBytes = 10 }, _registro, NullLogger<ServicoBackup>.Instance, _sistema, Opcoes);
        var eventos = new List<ProgressoItem>();

        var r = await new ServicoLimpezaResiduos(backup, Removedor()).LimparAsync(
            "t", new[] { Item(TipoResiduo.Pasta, pasta) }, default, new ProgressoDireto<ProgressoItem>(eventos.Add));

        Assert.True(r.BackupFalhou);
        var falha = eventos.Single(e => e.Estado == EstadoItem.Falhou);
        Assert.Equal((FaseLimpeza.Backup, pasta), (falha.Fase, falha.Caminho));
        Assert.DoesNotContain(eventos, e => e.Fase == FaseLimpeza.Remocao);
    }
}
