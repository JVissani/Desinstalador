using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class ServicoBackupTests : IDisposable
{
    private readonly PastaTemporaria _area = new();      // onde ficam os dados "do usuário" que serão salvos e apagados
    private readonly PastaTemporaria _backups = new();   // raiz dos pontos de restauração
    private readonly RegistroEscritaFalso _registro = new();

    public void Dispose()
    {
        _area.Dispose();
        _backups.Dispose();
    }

    private ServicoBackup Criar(long limite = 1024 * 1024)
        => new(new OpcoesBackup { PastaRaiz = _backups.Caminho, LimiteBytes = limite }, _registro, NullLogger<ServicoBackup>.Instance);

    private static ItemResidual Item(TipoResiduo tipo, string caminho)
        => new(tipo, caminho, NivelSeguranca.Seguro, 90, new[] { "teste" }, true);

    private static string Ler(string caminho) => File.ReadAllText(caminho);

    [Fact]
    public async Task Listar_devolve_pontos_completos_do_mais_novo_ao_mais_antigo_e_ignora_incompletos()
    {
        var arquivo = Path.Combine(_area.Criar("Foo"), "a.txt");
        File.WriteAllText(arquivo, "x");
        var servico = Criar();

        var primeiro = await servico.CriarAsync("primeiro", new[] { Item(TipoResiduo.Arquivo, arquivo) });
        await Task.Delay(20);
        var segundo = await servico.CriarAsync("segundo", new[] { Item(TipoResiduo.Arquivo, arquivo) });
        Directory.CreateDirectory(Path.Combine(_backups.Caminho, "interrompido"));   // sem manifesto

        var pontos = await servico.ListarAsync();

        Assert.Equal(new[] { segundo.Id, primeiro.Id }, pontos.Select(p => p.Id));
        Assert.Equal("segundo", pontos[0].Descricao);
    }

    [Fact]
    public async Task Listar_sem_pasta_de_backups_devolve_lista_vazia()
    {
        var servico = new ServicoBackup(new OpcoesBackup { PastaRaiz = Path.Combine(_backups.Caminho, "nao-existe") }, _registro, NullLogger<ServicoBackup>.Instance);
        Assert.Empty(await servico.ListarAsync());
    }

    [Fact]
    public async Task Pasta_e_salva_e_restaurada_inclusive_subpastas_vazias()
    {
        var pasta = _area.Criar("Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "conteudo A");
        Directory.CreateDirectory(Path.Combine(pasta, "dados", "fundo"));
        File.WriteAllText(Path.Combine(pasta, "dados", "fundo", "b.bin"), "conteudo B");
        Directory.CreateDirectory(Path.Combine(pasta, "vazia"));

        var servico = Criar();
        var ponto = await servico.CriarAsync("teste", new[] { Item(TipoResiduo.Pasta, pasta) });

        Directory.Delete(pasta, recursive: true);   // simula a remoção
        var resultado = await servico.RestaurarAsync(ponto);

        Assert.True(resultado.Completa);
        Assert.Equal("conteudo A", Ler(Path.Combine(pasta, "a.txt")));
        Assert.Equal("conteudo B", Ler(Path.Combine(pasta, "dados", "fundo", "b.bin")));
        Assert.True(Directory.Exists(Path.Combine(pasta, "vazia")));
    }

    [Fact]
    public async Task Arquivo_e_atalho_sao_salvos_e_restaurados()
    {
        var arquivo = _area.CriarArquivo("Menu", "Foo.lnk");
        File.WriteAllText(arquivo, "atalho");

        var servico = Criar();
        var ponto = await servico.CriarAsync("teste", new[] { Item(TipoResiduo.Atalho, arquivo) });
        File.Delete(arquivo);

        var resultado = await servico.RestaurarAsync(ponto);

        Assert.True(resultado.Completa);
        Assert.Equal("atalho", Ler(arquivo));
    }

    [Fact]
    public async Task Chave_de_registro_e_restaurada_com_tipos_subchaves_e_variaveis_sem_expandir()
    {
        _registro
            .Adicionar(@"HKCU\SOFTWARE\Acme\Foo",
                new ValorRegistroSalvo("", TipoValorRegistro.String, Texto: "padrao"),
                new ValorRegistroSalvo("Caminho", TipoValorRegistro.ExpandString, Texto: @"%ProgramFiles%\Foo"),
                new ValorRegistroSalvo("Lista", TipoValorRegistro.MultiString, Linhas: new[] { "a", "b" }),
                new ValorRegistroSalvo("Flags", TipoValorRegistro.DWord, Numero: -1),
                new ValorRegistroSalvo("Grande", TipoValorRegistro.QWord, Numero: 1L << 40),
                new ValorRegistroSalvo("Dados", TipoValorRegistro.Binary, Binario: new byte[] { 1, 2, 3 }))
            .Adicionar(@"HKCU\SOFTWARE\Acme\Foo\Sub", new ValorRegistroSalvo("X", TipoValorRegistro.String, Texto: "y"));

        var servico = Criar();
        var ponto = await servico.CriarAsync("teste", new[] { Item(TipoResiduo.ChaveRegistro, @"HKCU\SOFTWARE\Acme\Foo") });

        _registro.ExcluirChaveComSubchaves(@"HKCU\SOFTWARE\Acme\Foo");
        Assert.False(_registro.Existe(@"HKCU\SOFTWARE\Acme\Foo"));

        var resultado = await servico.RestaurarAsync(ponto);

        Assert.True(resultado.Completa);
        var valores = _registro.LerValores(@"HKCU\SOFTWARE\Acme\Foo").ToDictionary(v => v.Nome);
        Assert.Equal("padrao", valores[""].Texto);
        Assert.Equal(TipoValorRegistro.ExpandString, valores["Caminho"].Tipo);
        Assert.Equal(@"%ProgramFiles%\Foo", valores["Caminho"].Texto);
        Assert.Equal(new[] { "a", "b" }, valores["Lista"].Linhas);
        Assert.Equal(-1, valores["Flags"].Numero);
        Assert.Equal(1L << 40, valores["Grande"].Numero);
        Assert.Equal(new byte[] { 1, 2, 3 }, valores["Dados"].Binario);
        Assert.Equal("y", _registro.LerValores(@"HKCU\SOFTWARE\Acme\Foo\Sub").Single().Texto);
    }

    [Fact]
    public async Task Valor_de_registro_e_restaurado_mesmo_com_a_chave_apagada()
    {
        var chave = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        _registro.Adicionar(chave, new ValorRegistroSalvo("FooTray", TipoValorRegistro.String, Texto: @"""C:\Foo\tray.exe"""));

        var servico = Criar();
        var ponto = await servico.CriarAsync("teste", new[] { Item(TipoResiduo.ValorRegistro, chave + @"\FooTray") });
        _registro.ExcluirChaveComSubchaves(chave);

        var resultado = await servico.RestaurarAsync(ponto);

        Assert.True(resultado.Completa);
        Assert.Equal(@"""C:\Foo\tray.exe""", _registro.LerValores(chave).Single(v => v.Nome == "FooTray").Texto);
    }

    [Fact]
    public async Task Item_que_ja_nao_existe_gera_entrada_sem_dados_e_restauracao_nao_falha()
    {
        var servico = Criar();

        var ponto = await servico.CriarAsync("teste", new[] { Item(TipoResiduo.Pasta, Path.Combine(_area.Caminho, "nao-existe")) });
        var resultado = await servico.RestaurarAsync(ponto);

        Assert.True(resultado.Completa);
        Assert.False(Directory.Exists(Path.Combine(_area.Caminho, "nao-existe")));
    }

    [Fact]
    public async Task Limite_de_tamanho_faz_o_backup_falhar_e_nao_deixa_nada_para_tras()
    {
        var pasta = _area.Criar("Grande");
        File.WriteAllBytes(Path.Combine(pasta, "grande.bin"), new byte[2048]);

        var servico = Criar(limite: 1000);

        var erro = await Assert.ThrowsAsync<FalhaBackupException>(
            () => servico.CriarAsync("teste", new[] { Item(TipoResiduo.Pasta, pasta) }));

        Assert.Contains("limite", erro.Message);
        Assert.Empty(Directory.GetDirectories(_backups.Caminho));   // backup parcial apagado
        Assert.True(File.Exists(Path.Combine(pasta, "grande.bin"))); // e o original intacto
    }

    [Fact]
    public async Task Falha_em_um_item_apaga_o_backup_parcial_e_cita_o_item()
    {
        var bom = _area.Criar("Bom");
        File.WriteAllText(Path.Combine(bom, "x.txt"), "x");

        var servico = Criar();

        var erro = await Assert.ThrowsAsync<FalhaBackupException>(
            () => servico.CriarAsync("teste", new[] { Item(TipoResiduo.Pasta, bom), Item(TipoResiduo.TarefaAgendada, "FooSvc") }));

        Assert.Contains("FooSvc", erro.Message);
        Assert.Empty(Directory.GetDirectories(_backups.Caminho));
    }

    [Fact]
    public async Task Copia_corrompida_nao_e_restaurada()
    {
        var pasta = _area.Criar("Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "original");

        var servico = Criar();
        var ponto = await servico.CriarAsync("teste", new[] { Item(TipoResiduo.Pasta, pasta) });

        // Adultera a cópia dentro do backup e apaga o original.
        File.WriteAllText(Path.Combine(ponto.CaminhoArquivoBackup, "dados", "0", "a.txt"), "ADULTERADO");
        Directory.Delete(pasta, recursive: true);

        var resultado = await servico.RestaurarAsync(ponto);

        Assert.False(resultado.Completa);
        Assert.Contains("corrompida", resultado.Falhas.Single());
        Assert.Contains("a.txt", resultado.Falhas.Single());
        Assert.False(File.Exists(Path.Combine(pasta, "a.txt")));   // o arquivo adulterado NÃO voltou ao sistema
    }

    [Fact]
    public async Task Backup_sem_manifesto_e_tratado_como_incompleto()
    {
        var pasta = Path.Combine(_backups.Caminho, "incompleto");
        Directory.CreateDirectory(pasta);

        var resultado = await Criar().RestaurarAsync(new PontoRestauracao(Guid.NewGuid(), DateTimeOffset.UtcNow, "x", pasta));

        Assert.False(resultado.Completa);
        Assert.Contains("incompleto", resultado.Falhas.Single());
    }

    [Fact]
    public async Task Uma_entrada_com_problema_nao_impede_restaurar_as_outras()
    {
        var a = _area.Criar("A");
        var b = _area.Criar("B");
        File.WriteAllText(Path.Combine(a, "a.txt"), "A");
        File.WriteAllText(Path.Combine(b, "b.txt"), "B");

        var servico = Criar();
        var ponto = await servico.CriarAsync("teste", new[] { Item(TipoResiduo.Pasta, a), Item(TipoResiduo.Pasta, b) });
        File.WriteAllText(Path.Combine(ponto.CaminhoArquivoBackup, "dados", "0", "a.txt"), "ruim");   // corrompe só a primeira
        Directory.Delete(a, true);
        Directory.Delete(b, true);

        var resultado = await servico.RestaurarAsync(ponto);

        Assert.Equal(1, resultado.Restaurados);
        Assert.Single(resultado.Falhas);
        Assert.Equal("B", Ler(Path.Combine(b, "b.txt")));
    }

    [Fact]
    public async Task Cancelamento_apaga_o_backup_parcial()
    {
        var pasta = _area.Criar("Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "a");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Criar().CriarAsync("teste", new[] { Item(TipoResiduo.Pasta, pasta) }, cts.Token));

        Assert.Empty(Directory.GetDirectories(_backups.Caminho));
    }
}

public class RemovedorResiduosTests : IDisposable
{
    private readonly PastaTemporaria _area = new();
    private readonly RegistroEscritaFalso _registro = new();

    public void Dispose() => _area.Dispose();

    private RemovedorResiduos Criar()
        => new(_registro, new ProtecaoCaminhos(), NullLogger<RemovedorResiduos>.Instance);

    private static ItemResidual Item(TipoResiduo tipo, string caminho, NivelSeguranca nivel = NivelSeguranca.Seguro)
        => new(tipo, caminho, nivel, 90, new[] { "teste" }, true);

    [Fact]
    public async Task Remove_pasta_inteira_com_conteudo()
    {
        var pasta = _area.Criar("Foo");
        _area.CriarArquivo("Foo", "sub", "a.txt");

        var resultado = await Criar().RemoverAsync(new[] { Item(TipoResiduo.Pasta, pasta) });

        Assert.Equal(1, resultado.Removidos);
        Assert.Empty(resultado.Falhas);
        Assert.False(Directory.Exists(pasta));
    }

    [Fact]
    public async Task Remove_pasta_com_arquivo_somente_leitura()
    {
        var pasta = _area.Criar("Foo");
        var arquivo = _area.CriarArquivo("Foo", "protegido.txt");
        File.SetAttributes(arquivo, FileAttributes.ReadOnly);

        var resultado = await Criar().RemoverAsync(new[] { Item(TipoResiduo.Pasta, pasta) });

        Assert.Equal(1, resultado.Removidos);
        Assert.False(Directory.Exists(pasta));
    }

    [Fact]
    public async Task Remove_arquivo_e_atalho()
    {
        var arquivo = _area.CriarArquivo("Foo.lnk");
        File.SetAttributes(arquivo, FileAttributes.ReadOnly);

        var resultado = await Criar().RemoverAsync(new[] { Item(TipoResiduo.Atalho, arquivo) });

        Assert.Equal(1, resultado.Removidos);
        Assert.False(File.Exists(arquivo));
    }

    [Fact]
    public async Task Link_simbolico_remove_so_o_link_e_nunca_o_conteudo_de_destino()
    {
        using var destino = new PastaTemporaria();
        var arquivoDestino = destino.CriarArquivo("importante.txt");
        var link = Path.Combine(_area.Caminho, "Foo");

        try
        {
            Directory.CreateSymbolicLink(link, destino.Caminho);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return; // ambiente sem permissão para criar links: o teste não se aplica
        }

        var resultado = await Criar().RemoverAsync(new[] { Item(TipoResiduo.Pasta, link) });

        Assert.Equal(1, resultado.Removidos);
        Assert.False(Directory.Exists(link));
        Assert.True(File.Exists(arquivoDestino));   // o conteúdo para onde o link apontava continua intacto
    }

    [Fact]
    public async Task Item_que_ja_nao_existe_conta_como_removido()
    {
        var resultado = await Criar().RemoverAsync(new[]
        {
            Item(TipoResiduo.Pasta, Path.Combine(_area.Caminho, "sumiu")),
            Item(TipoResiduo.Arquivo, Path.Combine(_area.Caminho, "sumiu.txt")),
        });

        Assert.Equal(2, resultado.Removidos);
        Assert.Empty(resultado.Falhas);
    }

    [Fact]
    public async Task Tipo_incorreto_e_recusado_sem_apagar_nada()
    {
        var pasta = _area.Criar("Foo");

        var resultado = await Criar().RemoverAsync(new[] { Item(TipoResiduo.Arquivo, pasta) });

        Assert.Equal(0, resultado.Removidos);
        Assert.Single(resultado.Falhas);
        Assert.True(Directory.Exists(pasta));
    }

    [Fact]
    public async Task Remove_chave_de_registro_com_subchaves_e_valor()
    {
        _registro
            .Adicionar(@"HKCU\SOFTWARE\Acme\Foo\Sub")
            .Adicionar(@"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", new ValorRegistroSalvo("FooTray", TipoValorRegistro.String, Texto: "x"), new ValorRegistroSalvo("Outro", TipoValorRegistro.String, Texto: "y"));

        var resultado = await Criar().RemoverAsync(new[]
        {
            Item(TipoResiduo.ChaveRegistro, @"HKCU\SOFTWARE\Acme\Foo"),
            Item(TipoResiduo.ValorRegistro, @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run\FooTray"),
        });

        Assert.Equal(2, resultado.Removidos);
        Assert.False(_registro.Existe(@"HKCU\SOFTWARE\Acme\Foo"));
        Assert.False(_registro.Existe(@"HKCU\SOFTWARE\Acme\Foo\Sub"));
        Assert.True(_registro.Existe(@"HKCU\SOFTWARE\Acme"));   // a chave-mãe (editora) NÃO é removida
        var restantes = _registro.LerValores(@"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run").Select(v => v.Nome).ToList();
        Assert.Equal(new[] { "Outro" }, restantes);              // só o valor pedido foi removido
    }

    // ---------- Proteções ----------

    [Fact]
    public async Task Item_protegido_e_recusado()
    {
        var resultado = await Criar().RemoverAsync(new[] { Item(TipoResiduo.Pasta, @"C:\Windows\Foo", NivelSeguranca.Protegido) });

        Assert.Equal(0, resultado.Removidos);
        Assert.Contains("protegido", resultado.Falhas.Single().Erro);
    }

    [Theory]
    [InlineData(TipoResiduo.Pasta, @"C:\Windows\System32")]
    [InlineData(TipoResiduo.Pasta, @"C:\Program Files\Foo\..\..\Windows")]
    [InlineData(TipoResiduo.Pasta, @"C:\")]
    [InlineData(TipoResiduo.Arquivo, @"\\servidor\pasta\x.txt")]
    [InlineData(TipoResiduo.ChaveRegistro, "HKLM")]
    [InlineData(TipoResiduo.ChaveRegistro, @"HKLM\SYSTEM\CurrentControlSet")]
    [InlineData(TipoResiduo.ValorRegistro, @"HKLM\SYSTEM\CurrentControlSet\Control\Foo")]
    public async Task Item_forjado_como_Seguro_em_area_protegida_e_recusado_pela_segunda_checagem(TipoResiduo tipo, string caminho)
    {
        // O objeto diz "Seguro", mas o removedor NÃO confia: repete a checagem de caminhos protegidos.
        var resultado = await Criar().RemoverAsync(new[] { Item(tipo, caminho, NivelSeguranca.Seguro) });

        Assert.Equal(0, resultado.Removidos);
        Assert.Contains("protegida", resultado.Falhas.Single().Erro);
        Assert.Empty(_registro.Exclusoes);
    }

    [Fact]
    public async Task Servico_e_tarefa_ainda_nao_sao_suportados()
    {
        var removedor = Criar();

        Assert.False(removedor.Suporta(TipoResiduo.Servico));
        Assert.False(removedor.Suporta(TipoResiduo.TarefaAgendada));

        var resultado = await removedor.RemoverAsync(new[] { Item(TipoResiduo.Servico, "FooSvc") });

        Assert.Equal(0, resultado.Removidos);
        Assert.Contains("não é suportada", resultado.Falhas.Single().Erro);
    }

    // ---------- Isolamento de falhas ----------

    [Fact]
    public async Task Falha_em_um_item_nao_impede_a_remocao_dos_outros_e_cita_o_item()
    {
        var pasta = _area.Criar("Foo");
        _registro.Adicionar(@"HKCU\SOFTWARE\Acme\Foo");
        _registro.FalharAoExcluir.Add(@"HKCU\SOFTWARE\Acme\Foo");

        var resultado = await Criar().RemoverAsync(new[]
        {
            Item(TipoResiduo.ChaveRegistro, @"HKCU\SOFTWARE\Acme\Foo"),   // vai falhar (sem permissão simulada)
            Item(TipoResiduo.Pasta, pasta),                                // deve ser removida mesmo assim
        });

        Assert.Equal(1, resultado.Removidos);
        var falha = Assert.Single(resultado.Falhas);
        Assert.Equal(@"HKCU\SOFTWARE\Acme\Foo", falha.Item.Caminho);
        Assert.Contains("permissão", falha.Erro);
        Assert.False(Directory.Exists(pasta));
    }

    [Fact]
    public async Task Cancelamento_interrompe_a_remocao()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Criar().RemoverAsync(new[] { Item(TipoResiduo.Pasta, _area.Caminho) }, cts.Token));

        Assert.True(Directory.Exists(_area.Caminho));
    }
}

public class LimpezaIntegradaTests : IDisposable
{
    private readonly PastaTemporaria _area = new();
    private readonly PastaTemporaria _backups = new();

    public void Dispose()
    {
        _area.Dispose();
        _backups.Dispose();
    }

    [Fact]
    public async Task Limpar_cria_backup_remove_e_restaurar_devolve_tudo()
    {
        var registro = new RegistroEscritaFalso().Adicionar(@"HKCU\SOFTWARE\Acme\Foo", new ValorRegistroSalvo("V", TipoValorRegistro.String, Texto: "1"));
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho }, registro, NullLogger<ServicoBackup>.Instance);
        var removedor = new RemovedorResiduos(registro, new ProtecaoCaminhos(), NullLogger<RemovedorResiduos>.Instance);
        var limpeza = new ServicoLimpezaResiduos(backup, removedor);

        var pasta = _area.Criar("Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "dados importantes");

        var itens = new[]
        {
            new ItemResidual(TipoResiduo.Pasta, pasta, NivelSeguranca.Seguro, 90, new[] { "t" }, true),
            new ItemResidual(TipoResiduo.ChaveRegistro, @"HKCU\SOFTWARE\Acme\Foo", NivelSeguranca.Moderado, 60, new[] { "t" }, false),
        };

        var resultado = await limpeza.LimparAsync("Foo", itens);

        Assert.False(resultado.BackupFalhou);
        Assert.Equal(2, resultado.Remocao.Removidos);
        Assert.False(Directory.Exists(pasta));
        Assert.False(registro.Existe(@"HKCU\SOFTWARE\Acme\Foo"));

        // Desfazer: tudo volta.
        var restauracao = await backup.RestaurarAsync(resultado.PontoRestauracao!);

        Assert.True(restauracao.Completa);
        Assert.Equal("dados importantes", File.ReadAllText(Path.Combine(pasta, "a.txt")));
        Assert.Equal("1", registro.LerValores(@"HKCU\SOFTWARE\Acme\Foo").Single().Texto);
    }

    [Fact]
    public async Task Backup_que_falha_por_limite_deixa_tudo_intacto()
    {
        var registro = new RegistroEscritaFalso();
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho, LimiteBytes = 10 }, registro, NullLogger<ServicoBackup>.Instance);
        var removedor = new RemovedorResiduos(registro, new ProtecaoCaminhos(), NullLogger<RemovedorResiduos>.Instance);

        var pasta = _area.Criar("Foo");
        File.WriteAllBytes(Path.Combine(pasta, "grande.bin"), new byte[100]);

        var resultado = await new ServicoLimpezaResiduos(backup, removedor).LimparAsync(
            "Foo", new[] { new ItemResidual(TipoResiduo.Pasta, pasta, NivelSeguranca.Seguro, 90, new[] { "t" }, true) });

        Assert.True(resultado.BackupFalhou);
        Assert.True(File.Exists(Path.Combine(pasta, "grande.bin")));   // NADA foi apagado
    }
}
