using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Inicializacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Inicializacao;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Infrastructure.Windows.Tests;

public class InicializacaoTests : IDisposable
{
    private const string RunUsuario = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string RunMaquina = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AprovadoUsuario = @"HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved";

    private readonly PastaTemporaria _area = new();
    private readonly PastaTemporaria _backups = new();
    private readonly RegistroEscritaFalso _registro = new();
    private readonly DateTimeOffset _agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        _area.Dispose();
        _backups.Dispose();
    }

    private static ValorRegistroSalvo Texto(string nome, string comando) => new(nome, TipoValorRegistro.String, Texto: comando);

    private GerenciadorInicializacaoWindows Criar(string? pastaUsuario = null)
        => new(_registro, new OpcoesInicializacao { PastaUsuario = pastaUsuario, PastaComum = null },
            new ProtecaoCaminhos(), NullLogger<GerenciadorInicializacaoWindows>.Instance, () => _agora);

    [Fact]
    public void Lista_as_tres_chaves_Run_com_a_origem_certa()
    {
        _registro.Adicionar(RunUsuario, Texto("Zeta", @"""C:\Zeta\z.exe"" --tray"));
        _registro.Adicionar(RunMaquina, Texto("Beta", @"C:\Beta\b.exe"));
        _registro.Adicionar(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Texto("Alfa", @"C:\Alfa\a.exe"));

        var lista = Criar().Listar();

        Assert.Equal(new[] { "Alfa", "Beta", "Zeta" }, lista.Select(e => e.Nome));
        Assert.Equal(OrigemInicializacao.RegistroMaquina32, lista[0].Origem);
        Assert.Equal(OrigemInicializacao.RegistroMaquina, lista[1].Origem);
        Assert.Equal(OrigemInicializacao.RegistroUsuario, lista[2].Origem);
        Assert.All(lista, e => Assert.True(e.Habilitada));
        Assert.True(lista[1].RequerAdministrador);
        Assert.False(lista[2].RequerAdministrador);
    }

    [Fact]
    public void Lista_os_arquivos_da_pasta_Inicializar_ignorando_desktop_ini()
    {
        _area.CriarArquivo("Startup", "app.lnk");
        _area.CriarArquivo("Startup", "desktop.ini");

        var lista = Criar(Path.Combine(_area.Caminho, "Startup")).Listar();

        var e = Assert.Single(lista);
        Assert.Equal("app.lnk", e.Nome);
        Assert.Equal(TipoResiduo.Atalho, e.TipoItem);
        Assert.Equal(OrigemInicializacao.PastaUsuario, e.Origem);
    }

    [Fact]
    public void Entrada_apontando_para_o_Windows_e_marcada_como_protegida()
    {
        _registro.Adicionar(RunMaquina, Texto("SecurityHealth", @"C:\Windows\System32\SecurityHealthSystray.exe"), Texto("Zeta", @"C:\Zeta\z.exe"));

        var lista = Criar().Listar();

        Assert.True(lista.Single(e => e.Nome == "SecurityHealth").Protegida);
        Assert.False(lista.Single(e => e.Nome == "Zeta").Protegida);
    }

    [Fact]
    public void Desativar_grava_03_com_a_data_e_a_lista_passa_a_mostrar_desativada()
    {
        _registro.Adicionar(RunUsuario, Texto("Zeta", @"C:\Zeta\z.exe"));
        var g = Criar();

        g.DefinirHabilitada(g.Listar().Single(), false);

        var aprovado = _registro.LerValores($@"{AprovadoUsuario}\Run").Single(v => v.Nome == "Zeta");
        Assert.Equal(12, aprovado.Binario!.Length);
        Assert.Equal(0x03, aprovado.Binario[0]);
        Assert.Equal(_agora.ToFileTime(), BitConverter.ToInt64(aprovado.Binario, 4));
        Assert.False(g.Listar().Single().Habilitada);
    }

    [Fact]
    public void Reativar_grava_02_e_a_lista_volta_a_ativada()
    {
        _registro.Adicionar(RunUsuario, Texto("Zeta", @"C:\Zeta\z.exe"));
        var g = Criar();
        g.DefinirHabilitada(g.Listar().Single(), false);

        g.DefinirHabilitada(g.Listar().Single(), true);

        Assert.Equal(0x02, _registro.LerValores($@"{AprovadoUsuario}\Run").Single().Binario![0]);
        Assert.True(g.Listar().Single().Habilitada);
    }

    [Fact]
    public void Desativar_nao_apaga_o_valor_Run()
    {
        _registro.Adicionar(RunUsuario, Texto("Zeta", @"C:\Zeta\z.exe"));
        var g = Criar();

        g.DefinirHabilitada(g.Listar().Single(), false);

        Assert.Single(_registro.LerValores(RunUsuario));
        Assert.Empty(_registro.Exclusoes);
    }

    [Fact]
    public void Valor_06_do_Windows_conta_como_ativado()
    {
        _registro.Adicionar(RunUsuario, Texto("Zeta", @"C:\Zeta\z.exe"));
        _registro.Adicionar($@"{AprovadoUsuario}\Run", new ValorRegistroSalvo("Zeta", TipoValorRegistro.Binary, Binario: new byte[] { 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));

        Assert.True(Criar().Listar().Single().Habilitada);
    }

    [Fact]
    public void Entrada_de_32_bits_usa_a_subchave_Run32()
    {
        _registro.Adicionar(@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Texto("Alfa", @"C:\Alfa\a.exe"));
        var g = Criar();

        g.DefinirHabilitada(g.Listar().Single(), false);

        Assert.Single(_registro.LerValores(@"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32"));
    }

    [Fact]
    public void Entrada_da_pasta_usa_StartupFolder()
    {
        _area.CriarArquivo("Startup", "app.lnk");
        var g = Criar(Path.Combine(_area.Caminho, "Startup"));

        g.DefinirHabilitada(g.Listar().Single(), false);

        Assert.Single(_registro.LerValores($@"{AprovadoUsuario}\StartupFolder"));
    }

    [Fact]
    public void Entrada_protegida_nao_pode_ser_desativada_mesmo_que_o_chamador_diga_o_contrario()
    {
        _registro.Adicionar(RunMaquina, Texto("SecurityHealth", @"C:\Windows\System32\SecurityHealthSystray.exe"));
        var g = Criar();
        var forjada = g.Listar().Single() with { Protegida = false };   // o chamador tenta enganar o gerenciador

        Assert.Throws<InvalidOperationException>(() => g.DefinirHabilitada(forjada, false));
    }

    [Fact]
    public void Entrada_que_nao_existe_mais_e_recusada()
    {
        _registro.Adicionar(RunUsuario, Texto("Zeta", @"C:\Zeta\z.exe"));
        var g = Criar();
        var entrada = g.Listar().Single();
        _registro.ExcluirValor(RunUsuario, "Zeta");

        Assert.Throws<InvalidOperationException>(() => g.DefinirHabilitada(entrada, false));
    }

    [Fact]
    public void Item_de_limpeza_protegido_vira_nivel_Protegido()
    {
        _registro.Adicionar(RunMaquina, Texto("SecurityHealth", @"C:\Windows\System32\SecurityHealthSystray.exe"));
        var g = Criar();
        var forjada = g.Listar().Single() with { Protegida = false };

        var item = g.ParaItemResidual(forjada);

        Assert.Equal(NivelSeguranca.Protegido, item.Nivel);
        Assert.False(item.PodeSerRemovido);
    }

    // ---------------------------------------------------------------- remoção definitiva (com backup)

    [Fact]
    public async Task Remover_entrada_de_registro_faz_backup_apaga_e_o_desfazer_devolve()
    {
        _registro.Adicionar(RunUsuario, Texto("Zeta", @"C:\Zeta\z.exe"));
        var g = Criar();
        var item = g.ParaItemResidual(g.Listar().Single());
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho }, _registro, NullLogger<ServicoBackup>.Instance);
        var limpeza = new ServicoLimpezaResiduos(backup, new RemovedorResiduos(_registro, new ProtecaoCaminhos(), NullLogger<RemovedorResiduos>.Instance));

        var r = await limpeza.LimparAsync("inicialização", new[] { item });

        Assert.Equal(1, r.Remocao.Removidos);
        Assert.Empty(r.Remocao.Falhas);
        Assert.Empty(_registro.LerValores(RunUsuario));

        var restauro = await backup.RestaurarAsync(r.PontoRestauracao!);

        Assert.True(restauro.Completa);
        Assert.Equal(@"C:\Zeta\z.exe", _registro.LerValores(RunUsuario).Single().Texto);
    }

    [Fact]
    public void Run_da_maquina_nao_e_tratado_como_area_protegida_mas_o_Windows_sim()
    {
        var protecao = new ProtecaoCaminhos();

        Assert.False(protecao.EhProtegido($@"{RunMaquina}\Zeta"));
        Assert.True(protecao.EhProtegido(@"C:\Windows\System32\x.exe"));
    }

    [Fact]
    public async Task Remover_atalho_da_pasta_faz_backup_e_apaga_o_arquivo()
    {
        var atalho = _area.CriarArquivo("Startup", "app.lnk");
        var g = Criar(Path.Combine(_area.Caminho, "Startup"));
        var item = g.ParaItemResidual(g.Listar().Single());
        var backup = new ServicoBackup(new OpcoesBackup { PastaRaiz = _backups.Caminho }, _registro, NullLogger<ServicoBackup>.Instance);
        var limpeza = new ServicoLimpezaResiduos(backup, new RemovedorResiduos(_registro, new ProtecaoCaminhos(), NullLogger<RemovedorResiduos>.Instance));

        var r = await limpeza.LimparAsync("inicialização", new[] { item });

        Assert.Equal(1, r.Remocao.Removidos);
        Assert.False(File.Exists(atalho));
        Assert.NotNull(r.PontoRestauracao);
    }
}
