using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Apresentacao.Tests;

public class DetalhesProgramaTests
{
    private static ProgramaInstalado Completo() => new()
    {
        Id = "foo",
        Nome = "Foo Editor",
        Editora = "Acme",
        Versao = "2.1.0",
        LocalInstalacao = @"C:\Program Files\Foo",
        ComandoDesinstalacao = @"""C:\Program Files\Foo\un.exe""",
        ChaveRegistro = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Foo",
        Origem = OrigemPrograma.WindowsInstaller,
        Escopo = EscopoInstalacao.Usuario,
        Arquitetura = ArquiteturaPrograma.X64,
        TamanhoEstimadoKb = 1536,
        DataInstalacao = new DateOnly(2024, 3, 7),
    };

    private static string Valor(DetalhesProgramaViewModel vm, string rotulo) => vm.Campos.Single(c => c.Rotulo == rotulo).Valor;

    [Fact]
    public void Mostra_todos_os_dados_traduzidos()
    {
        var vm = new DetalhesProgramaViewModel();
        vm.Iniciar(Completo());

        Assert.Equal("Foo Editor", Valor(vm, "Nome"));
        Assert.Equal("1,5 MB", Valor(vm, "Tamanho estimado"));
        Assert.Equal("07/03/2024", Valor(vm, "Instalado em"));
        Assert.Equal("Windows Installer (MSI)", Valor(vm, "Origem"));
        Assert.Equal("Somente o usuário atual", Valor(vm, "Instalado para"));
        Assert.Equal("64 bits (x64)", Valor(vm, "Arquitetura"));
        Assert.True(vm.TemLocalInstalacao);
        Assert.False(vm.TemAvisos);
    }

    [Fact]
    public void Dados_ausentes_aparecem_como_travessao_em_vez_de_sumir()
    {
        var vm = new DetalhesProgramaViewModel();
        vm.Iniciar(new ProgramaInstalado { Id = "x", Nome = "X" });

        Assert.Equal("—", Valor(vm, "Editora"));
        Assert.Equal("—", Valor(vm, "Tamanho estimado"));
        Assert.Equal("—", Valor(vm, "Instalado em"));
        Assert.Equal("—", Valor(vm, "Arquitetura"));
        Assert.False(vm.TemLocalInstalacao);
        Assert.Equal(12, vm.Campos.Count);
    }

    [Fact]
    public void Componente_de_sistema_e_falta_de_desinstalador_geram_avisos()
    {
        var vm = new DetalhesProgramaViewModel();
        vm.Iniciar(new ProgramaInstalado { Id = "x", Nome = "X", EhComponenteDeSistema = true });

        Assert.True(vm.TemAvisos);
        Assert.Contains(vm.Avisos, a => a.Contains("componente do sistema"));
        Assert.Contains(vm.Avisos, a => a.Contains("Não há desinstalador"));
    }

    [Fact]
    public void App_da_loja_avisa_que_a_desinstalacao_e_pelo_windows()
    {
        var vm = new DetalhesProgramaViewModel();
        vm.Iniciar(new ProgramaInstalado { Id = "x", Nome = "X", Origem = OrigemPrograma.LojaMicrosoft });

        Assert.Contains(vm.Avisos, a => a.Contains("Microsoft Store"));
    }

    [Theory]
    [InlineData(null, "—")]
    [InlineData(0L, "—")]
    [InlineData(512L, "512 KB")]
    [InlineData(1024L, "1 MB")]
    [InlineData(1536L, "1,5 MB")]
    [InlineData(1048576L, "1 GB")]
    [InlineData(5L * 1024 * 1024 * 1024, "5 TB")]
    public void Formata_tamanho_sem_depender_da_cultura(long? kb, string esperado)
        => Assert.Equal(esperado, DetalhesProgramaViewModel.FormatarTamanho(kb));

    [Fact]
    public void Parametro_do_assistente_leva_o_programa_e_os_outros()
    {
        var vm = new DetalhesProgramaViewModel();
        var outro = new ProgramaInstalado { Id = "o", Nome = "O" };
        vm.Iniciar(Completo(), new[] { outro });

        Assert.Equal("foo", vm.ParaAssistente!.Programa.Id);
        Assert.Same(outro, vm.ParaAssistente.Outros.Single());
    }

    [Fact]
    public void Iniciar_de_novo_troca_tudo()
    {
        var vm = new DetalhesProgramaViewModel();
        vm.Iniciar(new ProgramaInstalado { Id = "a", Nome = "A", EhComponenteDeSistema = true });
        vm.Iniciar(Completo());

        Assert.Equal("Foo Editor", Valor(vm, "Nome"));
        Assert.False(vm.TemAvisos);
    }
}
