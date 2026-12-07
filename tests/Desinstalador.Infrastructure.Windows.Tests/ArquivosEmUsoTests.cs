using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

internal sealed class AgendadorFalso : IAgendadorRemocaoNoReinicio
{
    public List<string> Agendados { get; } = new();

    public List<string> Cancelados { get; } = new();

    public Exception? FalharAoAgendar { get; set; }

    public Exception? FalharAoCancelar { get; set; }

    public void Agendar(string caminho)
    {
        if (FalharAoAgendar is not null)
        {
            throw FalharAoAgendar;
        }

        Agendados.Add(caminho);
    }

    public int CancelarSob(string caminho)
    {
        if (FalharAoCancelar is not null)
        {
            throw FalharAoCancelar;
        }

        Cancelados.Add(caminho);
        return 1;
    }
}

/// <summary>Removedor que finge que certos arquivos estão em uso (no Windows de verdade, o sistema é quem trava o arquivo).</summary>
internal sealed class RemovedorComArquivosTravados : RemovedorResiduos
{
    public RemovedorComArquivosTravados(IRegistroEscrita registro, IAgendadorRemocaoNoReinicio? agendador)
        : base(registro, new Desinstalador.Core.Classificacao.ProtecaoCaminhos(), NullLogger<RemovedorResiduos>.Instance, agendador: agendador)
    {
    }

    /// <summary>Arquivos em uso, e o erro que o Windows devolveria para cada um.</summary>
    public Dictionary<string, Exception> Travados { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal override void ApagarArquivo(string caminho)
    {
        if (Travados.TryGetValue(caminho, out var erro))
        {
            throw erro;
        }

        base.ApagarArquivo(caminho);
    }

    internal override void ApagarPastaDeUmaVez(DirectoryInfo pasta)
    {
        // No Windows, a exclusão recursiva falha se qualquer arquivo dentro estiver em uso.
        if (Travados.Keys.Any(k => k.StartsWith(pasta.FullName, StringComparison.OrdinalIgnoreCase)))
        {
            throw ViolacaoDeCompartilhamento();
        }

        base.ApagarPastaDeUmaVez(pasta);
    }

    public static IOException ViolacaoDeCompartilhamento() => new("O arquivo está sendo usado por outro processo.", unchecked((int)0x80070020));
}

public class ArquivosEmUsoTests : IDisposable
{
    private readonly PastaTemporaria _area = new();
    private readonly PastaTemporaria _backups = new();
    private readonly RegistroEscritaFalso _registro = new();
    private readonly AgendadorFalso _agendador = new();

    public void Dispose()
    {
        _area.Dispose();
        _backups.Dispose();
    }

    private static ItemResidual Item(TipoResiduo tipo, string caminho)
        => new(tipo, caminho, NivelSeguranca.Seguro, 90, new[] { "t" }, true);

    private RemovedorComArquivosTravados Removedor(bool comAgendador = true)
        => new(_registro, comAgendador ? _agendador : null);

    // ---------------------------------------------------------------- remoção

    [Fact]
    public async Task Arquivo_em_uso_e_agendado_para_o_reinicio_e_nao_conta_como_removido()
    {
        var pasta = _area.Criar("Foo");
        var arquivo = Path.Combine(pasta, "motor.dll");
        File.WriteAllText(arquivo, "x");
        var removedor = Removedor();
        removedor.Travados[arquivo] = RemovedorComArquivosTravados.ViolacaoDeCompartilhamento();
        var eventos = new List<ProgressoItem>();

        var r = await removedor.RemoverAsync(new[] { Item(TipoResiduo.Arquivo, arquivo) }, default, new ProgressoDireto<ProgressoItem>(eventos.Add));

        Assert.Equal(0, r.Removidos);
        Assert.Equal(1, r.AgendadosNoReinicio);
        Assert.True(r.PrecisaReiniciar);
        Assert.Empty(r.Falhas);
        Assert.Equal(new[] { arquivo }, _agendador.Agendados);
        Assert.True(File.Exists(arquivo));   // ainda existe até o reinício
        Assert.Equal(EstadoItem.AgendadoNoReinicio, eventos[^1].Estado);
    }

    [Fact]
    public async Task Acesso_negado_de_programa_em_execucao_tambem_e_agendado()
    {
        var arquivo = Path.Combine(_area.Criar("Foo"), "app.exe");
        File.WriteAllText(arquivo, "x");
        var removedor = Removedor();
        removedor.Travados[arquivo] = new UnauthorizedAccessException("Acesso negado.");

        var r = await removedor.RemoverAsync(new[] { Item(TipoResiduo.Arquivo, arquivo) });

        Assert.Equal(1, r.AgendadosNoReinicio);
    }

    [Fact]
    public async Task Outro_tipo_de_erro_nao_e_agendado_e_continua_sendo_falha()
    {
        var arquivo = Path.Combine(_area.Criar("Foo"), "x.dll");
        File.WriteAllText(arquivo, "x");
        var removedor = Removedor();
        removedor.Travados[arquivo] = new IOException("disco com defeito", unchecked((int)0x80070017));

        var r = await removedor.RemoverAsync(new[] { Item(TipoResiduo.Arquivo, arquivo) });

        Assert.Equal(0, r.AgendadosNoReinicio);
        Assert.Single(r.Falhas);
        Assert.Empty(_agendador.Agendados);
    }

    [Fact]
    public async Task Sem_agendador_arquivo_em_uso_continua_sendo_falha_com_o_motivo_original()
    {
        var arquivo = Path.Combine(_area.Criar("Foo"), "motor.dll");
        File.WriteAllText(arquivo, "x");
        var removedor = Removedor(comAgendador: false);
        removedor.Travados[arquivo] = RemovedorComArquivosTravados.ViolacaoDeCompartilhamento();

        var r = await removedor.RemoverAsync(new[] { Item(TipoResiduo.Arquivo, arquivo) });

        Assert.Equal(0, r.AgendadosNoReinicio);
        Assert.Contains("em uso", r.Falhas.Single().Erro);
    }

    [Fact]
    public async Task Agendamento_que_falha_vira_falha_explicando_os_dois_problemas()
    {
        var arquivo = Path.Combine(_area.Criar("Foo"), "motor.dll");
        File.WriteAllText(arquivo, "x");
        _agendador.FalharAoAgendar = new UnauthorizedAccessException("sem administrador");
        var removedor = Removedor();
        removedor.Travados[arquivo] = RemovedorComArquivosTravados.ViolacaoDeCompartilhamento();

        var r = await removedor.RemoverAsync(new[] { Item(TipoResiduo.Arquivo, arquivo) });

        Assert.Equal(0, r.AgendadosNoReinicio);
        var erro = r.Falhas.Single().Erro;
        Assert.Contains("em uso", erro);
        Assert.Contains("sem administrador", erro);
    }

    [Fact]
    public async Task Pasta_com_arquivo_em_uso_apaga_o_resto_e_agenda_o_arquivo_e_depois_a_pasta()
    {
        var pasta = _area.Criar("Foo");
        var livre = Path.Combine(pasta, "dados.txt");
        var travado = Path.Combine(pasta, "motor.dll");
        var sub = _area.Criar("Foo", "sub");
        var travadoSub = Path.Combine(sub, "lib.dll");
        File.WriteAllText(livre, "x");
        File.WriteAllText(travado, "x");
        File.WriteAllText(travadoSub, "x");
        var removedor = Removedor();
        removedor.Travados[travado] = RemovedorComArquivosTravados.ViolacaoDeCompartilhamento();
        removedor.Travados[travadoSub] = RemovedorComArquivosTravados.ViolacaoDeCompartilhamento();

        var r = await removedor.RemoverAsync(new[] { Item(TipoResiduo.Pasta, pasta) });

        Assert.Equal(1, r.AgendadosNoReinicio);   // 1 item (a pasta), vários arquivos dentro
        Assert.False(File.Exists(livre));          // o que não estava em uso foi apagado agora

        // Ordem importa: arquivos primeiro, pastas depois (de dentro para fora), senão a pasta não estaria vazia no boot.
        Assert.Equal(new[] { travado, travadoSub, sub, pasta }.Length, _agendador.Agendados.Count);
        Assert.True(_agendador.Agendados.IndexOf(travadoSub) < _agendador.Agendados.IndexOf(sub));
        Assert.True(_agendador.Agendados.IndexOf(sub) < _agendador.Agendados.IndexOf(pasta));
        Assert.True(_agendador.Agendados.IndexOf(travado) < _agendador.Agendados.IndexOf(pasta));
    }

    [Fact]
    public async Task Pasta_sem_arquivos_em_uso_continua_removida_normalmente()
    {
        var pasta = _area.Criar("Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "x");

        var r = await Removedor().RemoverAsync(new[] { Item(TipoResiduo.Pasta, pasta) });

        Assert.Equal(1, r.Removidos);
        Assert.Equal(0, r.AgendadosNoReinicio);
        Assert.False(Directory.Exists(pasta));
        Assert.Empty(_agendador.Agendados);
    }

    // ---------------------------------------------------------------- cancelar agendamento (registro)

    private const string Chave = AgendadorRemocaoWindows.ChaveSessionManager;

    private void Pendentes(params string[] linhas)
        => _registro.Adicionar(Chave, new ValorRegistroSalvo(AgendadorRemocaoWindows.ValorPendentes, TipoValorRegistro.MultiString, Linhas: linhas));

    private string[] LerPendentes()
        => _registro.LerValores(Chave).SingleOrDefault(v => v.Nome == AgendadorRemocaoWindows.ValorPendentes)?.Linhas ?? Array.Empty<string>();

    [Fact]
    public void Cancelar_remove_so_as_exclusoes_do_caminho_e_de_dentro_dele()
    {
        Pendentes(
            @"\??\C:\Foo\motor.dll", "",
            @"\??\C:\Foo\sub", "",
            @"\??\C:\Outro\x.dll", "",                  // outro programa: fica
            @"\??\C:\FooBar\y.dll", "",                  // prefixo parecido, outra pasta: fica
            @"\??\C:\Foo\renomear.tmp", @"\??\C:\Foo\final.dll");   // renomeação (não é exclusão): fica

        var n = new AgendadorRemocaoWindows(_registro).CancelarSob(@"C:\Foo");

        Assert.Equal(2, n);
        Assert.Equal(
            new[] { @"\??\C:\Outro\x.dll", "", @"\??\C:\FooBar\y.dll", "", @"\??\C:\Foo\renomear.tmp", @"\??\C:\Foo\final.dll" },
            LerPendentes());
    }

    [Fact]
    public void Cancelar_a_ultima_entrada_apaga_o_valor_inteiro()
    {
        Pendentes(@"\??\C:\Foo\a.dll", "");

        new AgendadorRemocaoWindows(_registro).CancelarSob(@"C:\foo");   // maiúsculas/minúsculas não importam

        Assert.Empty(LerPendentes());
    }

    [Fact]
    public void Cancelar_sem_nada_agendado_nao_faz_nada()
        => Assert.Equal(0, new AgendadorRemocaoWindows(_registro).CancelarSob(@"C:\Foo"));

    // ---------------------------------------------------------------- restaurar cancela o agendamento

    [Fact]
    public async Task Restaurar_cancela_a_remocao_agendada_dos_arquivos_restaurados()
    {
        var pasta = _area.Criar("Foo");
        File.WriteAllText(Path.Combine(pasta, "a.txt"), "x");
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho }, _registro, NullLogger<ServicoBackup>.Instance, agendador: _agendador);
        var ponto = await backup.CriarAsync("t", new[] { Item(TipoResiduo.Pasta, pasta) });
        Directory.Delete(pasta, true);

        var r = await backup.RestaurarAsync(ponto);

        Assert.True(r.Completa);
        Assert.Equal(new[] { pasta }, _agendador.Cancelados);
    }

    [Fact]
    public async Task Falha_ao_cancelar_o_agendamento_aparece_como_falha_de_restauracao()
    {
        var arquivo = Path.Combine(_area.Criar("Foo"), "a.txt");
        File.WriteAllText(arquivo, "x");
        _agendador.FalharAoCancelar = new UnauthorizedAccessException("sem administrador");
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho }, _registro, NullLogger<ServicoBackup>.Instance, agendador: _agendador);
        var ponto = await backup.CriarAsync("t", new[] { Item(TipoResiduo.Arquivo, arquivo) });
        File.Delete(arquivo);

        var r = await backup.RestaurarAsync(ponto);

        Assert.False(r.Completa);
        Assert.Contains("próximo boot", r.Falhas.Single());
        Assert.True(File.Exists(arquivo));   // o arquivo voltou; o usuário foi avisado do risco
    }

    // ---------------------------------------------------------------- orquestrador

    [Fact]
    public async Task Orquestrador_repassa_os_agendados_no_resultado()
    {
        var arquivo = Path.Combine(_area.Criar("Foo"), "motor.dll");
        File.WriteAllText(arquivo, "x");
        var removedor = Removedor();
        removedor.Travados[arquivo] = RemovedorComArquivosTravados.ViolacaoDeCompartilhamento();
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho }, _registro, NullLogger<ServicoBackup>.Instance);

        var r = await new ServicoLimpezaResiduos(backup, removedor).LimparAsync("t", new[] { Item(TipoResiduo.Arquivo, arquivo) });

        Assert.Equal(1, r.Remocao.AgendadosNoReinicio);
        Assert.NotNull(r.PontoRestauracao);
    }
}
