using Desinstalador.Core.Desinstalacao;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Tests;

public class AnalisadorComandoTests
{
    [Theory]
    [InlineData(@"""C:\Program Files\Foo\unins000.exe"" /x", @"C:\Program Files\Foo\unins000.exe", "/x")]
    [InlineData(@"""C:\Foo\un.exe""", @"C:\Foo\un.exe", "")]
    [InlineData(@"C:\Program Files\Foo\un.exe -u", @"C:\Program Files\Foo\un.exe", "-u")]  // sem aspas e com espaço no caminho
    [InlineData("MsiExec.exe /X{11111111-2222-3333-4444-555555555555}", "MsiExec.exe", "/X{11111111-2222-3333-4444-555555555555}")]
    [InlineData(@"C:\Foo\foo.exe.config.exe /s", @"C:\Foo\foo.exe.config.exe", "/s")]       // ".exe" no meio de outro nome
    [InlineData("rundll32 shell32.dll,Foo", "rundll32", "shell32.dll,Foo")]                  // sem ".exe": primeira palavra
    public void Separa_executavel_e_argumentos(string comando, string executavel, string argumentos)
    {
        var analisado = AnalisadorComando.Analisar(comando);

        Assert.NotNull(analisado);
        Assert.Equal(executavel, analisado.Executavel);
        Assert.Equal(argumentos, analisado.Argumentos);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData(@"""C:\sem\fechar.exe")]   // aspas sem fechar: ambíguo demais
    [InlineData(@"""""")]
    public void Entradas_invalidas_retornam_nulo(string? comando)
        => Assert.Null(AnalisadorComando.Analisar(comando));
}

public class PlanejadorDesinstalacaoTests
{
    private const string Guid = "{11111111-2222-3333-4444-555555555555}";

    private static ProgramaInstalado Programa(
        string? comando = null,
        string? silencioso = null,
        OrigemPrograma origem = OrigemPrograma.RegistroWin32,
        EscopoInstalacao escopo = EscopoInstalacao.Maquina,
        string? chave = null)
        => new()
        {
            Id = "x",
            Nome = "Foo",
            ComandoDesinstalacao = comando,
            ComandoDesinstalacaoSilenciosa = silencioso,
            Origem = origem,
            Escopo = escopo,
            ChaveRegistro = chave,
        };

    private static readonly PlanejadorDesinstalacao Planejador = new();

    // ---------- Forçado ----------

    [Fact]
    public void Modo_forcado_nao_executa_nada_mesmo_sem_comando()
    {
        var plano = Planejador.Planejar(Programa(), ModoDesinstalacao.Forcado);

        Assert.True(plano.Valido);
        Assert.False(plano.Executar);
        Assert.Equal(ModoDesinstalacao.Forcado, plano.ModoEfetivo);
    }

    // ---------- Windows Installer ----------

    [Theory]
    [InlineData("MsiExec.exe /I" + Guid)]   // o Windows costuma gravar /I (modificar); precisamos de /x (remover)
    [InlineData("MsiExec.exe /X" + Guid)]
    [InlineData("msiexec /x " + Guid + " /qn")]
    public void Msi_padrao_sempre_vira_remover_com_o_guid(string comando)
    {
        var plano = Planejador.Planejar(Programa(comando), ModoDesinstalacao.Padrao);

        Assert.True(plano.Executar);
        Assert.Equal(TipoDesinstalador.WindowsInstaller, plano.Tipo);
        Assert.Equal("msiexec.exe", plano.Executavel);
        Assert.Equal("/x " + Guid, plano.Argumentos);
    }

    [Fact]
    public void Msi_silencioso_acrescenta_opcoes_sem_interface()
    {
        var plano = Planejador.Planejar(Programa("MsiExec.exe /I" + Guid), ModoDesinstalacao.Silencioso);

        Assert.Equal($"/x {Guid} /qn /norestart", plano.Argumentos);
        Assert.Equal(ModoDesinstalacao.Silencioso, plano.ModoEfetivo);
    }

    [Fact]
    public void Msi_sem_comando_usa_o_guid_da_chave_do_registro()
    {
        var chave = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + Guid;

        var plano = Planejador.Planejar(Programa(origem: OrigemPrograma.WindowsInstaller, chave: chave), ModoDesinstalacao.Padrao);

        Assert.True(plano.Valido);
        Assert.Equal("/x " + Guid, plano.Argumentos);
    }

    [Fact]
    public void Msiexec_sem_guid_e_recusado()
    {
        var plano = Planejador.Planejar(Programa("msiexec.exe /i produto.msi"), ModoDesinstalacao.Padrao);

        Assert.False(plano.Valido);
    }

    // ---------- Inno Setup ----------

    [Fact]
    public void Inno_silencioso_acrescenta_as_opcoes_do_inno()
    {
        var plano = Planejador.Planejar(Programa(@"""C:\Program Files\Foo\unins000.exe"""), ModoDesinstalacao.Silencioso);

        Assert.Equal(TipoDesinstalador.InnoSetup, plano.Tipo);
        Assert.Equal(@"C:\Program Files\Foo\unins000.exe", plano.Executavel);
        Assert.Equal("/VERYSILENT /SUPPRESSMSGBOXES /NORESTART", plano.Argumentos);
    }

    [Fact]
    public void Inno_padrao_nao_altera_os_argumentos()
    {
        var plano = Planejador.Planejar(Programa(@"""C:\Foo\unins001.exe"" /extra"), ModoDesinstalacao.Padrao);

        Assert.Equal("/extra", plano.Argumentos);
    }

    // ---------- Comando silencioso do próprio programa ----------

    [Fact]
    public void Silencioso_usa_o_comando_silencioso_do_programa_quando_existe()
    {
        var plano = Planejador.Planejar(
            Programa(@"""C:\Foo\un.exe""", silencioso: @"""C:\Foo\un.exe"" /S"),
            ModoDesinstalacao.Silencioso);

        Assert.Equal("/S", plano.Argumentos);
        Assert.Equal(ModoDesinstalacao.Silencioso, plano.ModoEfetivo);
        Assert.Null(plano.Aviso);
    }

    [Fact]
    public void Silencioso_sem_suporte_cai_para_padrao_e_avisa()
    {
        // Não adivinhamos opções de instaladores desconhecidos.
        var plano = Planejador.Planejar(Programa(@"""C:\Foo\desinstalar.exe"""), ModoDesinstalacao.Silencioso);

        Assert.True(plano.Executar);
        Assert.Equal(ModoDesinstalacao.Padrao, plano.ModoEfetivo);
        Assert.NotNull(plano.Aviso);
        Assert.Equal(string.Empty, plano.Argumentos);
    }

    // ---------- Segurança ----------

    [Theory]
    [InlineData("setup.exe /u")]                                // nome solto: seria resolvido a partir da pasta atual
    [InlineData(@"\\servidor\pasta\un.exe")]                    // caminho de rede
    [InlineData(@"C:\Foo\script.bat")]                          // não é .exe
    [InlineData(@"""C:\Foo\leiame.txt""")]
    [InlineData("cmd.exe /c del C:\\x")]                        // cmd não está na lista permitida
    public void Executaveis_nao_permitidos_sao_recusados(string comando)
    {
        var plano = Planejador.Planejar(Programa(comando), ModoDesinstalacao.Padrao);

        Assert.False(plano.Valido);
        Assert.False(plano.Executar);
        Assert.NotNull(plano.Erro);
    }

    [Fact]
    public void Sem_nenhum_comando_o_erro_orienta_a_usar_o_modo_forcado()
    {
        var plano = Planejador.Planejar(Programa(), ModoDesinstalacao.Padrao);

        Assert.False(plano.Valido);
        Assert.Contains("forçado", plano.Erro);
    }

    // ---------- Administrador ----------

    [Theory]
    [InlineData(EscopoInstalacao.Maquina, true)]
    [InlineData(EscopoInstalacao.Usuario, false)]
    public void Exige_administrador_so_para_programas_da_maquina(EscopoInstalacao escopo, bool esperado)
    {
        var plano = Planejador.Planejar(Programa(@"""C:\Foo\un.exe""", escopo: escopo), ModoDesinstalacao.Padrao);

        Assert.Equal(esperado, plano.ExigeAdministrador);
    }

    [Fact]
    public void Opcoes_personalizadas_mudam_os_argumentos_silenciosos()
    {
        var planejador = new PlanejadorDesinstalacao(new OpcoesDesinstalacao { ArgumentosSilenciososMsi = "/quiet" });

        var plano = planejador.Planejar(Programa("msiexec /x " + Guid), ModoDesinstalacao.Silencioso);

        Assert.Equal($"/x {Guid} /quiet", plano.Argumentos);
    }
}

public class InterpretadorCodigoSaidaTests
{
    [Theory]
    [InlineData(TipoDesinstalador.Generico)]
    [InlineData(TipoDesinstalador.InnoSetup)]
    [InlineData(TipoDesinstalador.WindowsInstaller)]
    public void Zero_e_sucesso_em_qualquer_tipo(TipoDesinstalador tipo)
        => Assert.True(InterpretadorCodigoSaida.Interpretar(tipo, 0).Sucesso);

    [Theory]
    [InlineData(3010)]
    [InlineData(1641)]
    public void Msi_pedindo_reinicio_e_sucesso_com_reinicio(int codigo)
    {
        var saida = InterpretadorCodigoSaida.Interpretar(TipoDesinstalador.WindowsInstaller, codigo);

        Assert.True(saida.Sucesso);
        Assert.True(saida.PrecisaReiniciar);
    }

    [Fact]
    public void Msi_1605_significa_que_ja_estava_removido()
    {
        var saida = InterpretadorCodigoSaida.Interpretar(TipoDesinstalador.WindowsInstaller, 1605);

        Assert.True(saida.Sucesso);
        Assert.True(saida.JaRemovido);
    }

    [Theory]
    [InlineData(1602)]
    [InlineData(1618)]
    [InlineData(1603)]
    [InlineData(99)]
    public void Msi_outros_codigos_sao_falha(int codigo)
        => Assert.False(InterpretadorCodigoSaida.Interpretar(TipoDesinstalador.WindowsInstaller, codigo).Sucesso);

    [Fact]
    public void Os_codigos_do_msi_nao_valem_para_instaladores_genericos()
        // 3010 num instalador genérico NÃO significa "reiniciar": é só um código desconhecido → falha.
        => Assert.False(InterpretadorCodigoSaida.Interpretar(TipoDesinstalador.Generico, 3010).Sucesso);

    [Theory]
    [InlineData(1223)]
    [InlineData(740)]
    public void Codigos_de_permissao_sao_falha_com_mensagem_sobre_administrador(int codigo)
    {
        var saida = InterpretadorCodigoSaida.Interpretar(TipoDesinstalador.Generico, codigo);

        Assert.False(saida.Sucesso);
        Assert.Contains("administrador", saida.Mensagem);
    }
}
