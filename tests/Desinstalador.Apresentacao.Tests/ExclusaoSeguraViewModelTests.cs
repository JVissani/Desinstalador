using Desinstalador.Apresentacao.ViewModels;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging.Abstractions;

namespace Desinstalador.Apresentacao.Tests;

public class ExclusaoSeguraViewModelTests
{
    private sealed class TrituradorFalso : ITrituradorArquivos
    {
        public List<string> Recebidos { get; } = new();

        public HashSet<string> Falhar { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Exception? Lancar { get; set; }

        public Task<ResultadoTrituracao> TriturarAsync(IReadOnlyCollection<string> caminhos, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
        {
            if (Lancar is not null)
            {
                throw Lancar;
            }

            Recebidos.AddRange(caminhos);
            var i = 0;
            foreach (var c in caminhos)
            {
                i++;
                progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, i, caminhos.Count, TipoResiduo.Arquivo, c, EstadoItem.Concluido));
            }

            var falhas = caminhos.Where(Falhar.Contains).Select(c => new FalhaTrituracao(c, "em uso")).ToList();
            return Task.FromResult(new ResultadoTrituracao(caminhos.Count - falhas.Count, 100, falhas));
        }
    }

    private readonly TrituradorFalso _triturador = new();

    private ExclusaoSeguraViewModel Criar() => new(_triturador, NullLogger<ExclusaoSeguraViewModel>.Instance, acao => acao());

    [Fact]
    public void Lista_vazia_nao_permite_triturar()
        => Assert.False(Criar().TriturarCommand.CanExecute(null));

    [Fact]
    public void Adicionar_ignora_vazio_e_repetido_sem_diferenciar_maiusculas()
    {
        var vm = Criar();

        Assert.True(vm.Adicionar(@"C:\a\x.txt"));
        Assert.False(vm.Adicionar(@"c:\A\X.TXT"));
        Assert.False(vm.Adicionar("  "));
        Assert.False(vm.Adicionar(null));

        Assert.Single(vm.Caminhos);
        Assert.True(vm.TriturarCommand.CanExecute(null));
    }

    [Fact]
    public async Task Triturar_envia_a_lista_e_limpa_o_que_deu_certo()
    {
        var vm = Criar();
        vm.Adicionar(@"C:\a.txt");
        vm.Adicionar(@"C:\b.txt");

        await vm.TriturarCommand.ExecuteAsync(null);

        Assert.Equal(new[] { @"C:\a.txt", @"C:\b.txt" }, _triturador.Recebidos);
        Assert.Empty(vm.Caminhos);
        Assert.Contains("com segurança", vm.Mensagem);
        Assert.Equal(100, vm.Percentual);
    }

    [Fact]
    public async Task Falha_mantem_so_o_item_que_falhou_na_lista()
    {
        _triturador.Falhar.Add(@"C:\b.txt");
        var vm = Criar();
        vm.Adicionar(@"C:\a.txt");
        vm.Adicionar(@"C:\b.txt");

        await vm.TriturarCommand.ExecuteAsync(null);

        Assert.Equal(@"C:\b.txt", Assert.Single(vm.Caminhos));
        Assert.Contains("1 falha", vm.Mensagem);
        Assert.Contains("em uso", Assert.Single(vm.Falhas));
    }

    [Fact]
    public async Task Excecao_vira_mensagem_e_mantem_a_lista()
    {
        _triturador.Lancar = new IOException("disco");
        var vm = Criar();
        vm.Adicionar(@"C:\a.txt");

        await vm.TriturarCommand.ExecuteAsync(null);

        Assert.Contains("disco", vm.Mensagem);
        Assert.Single(vm.Caminhos);
        Assert.False(vm.EstaOcupado);
    }

    [Fact]
    public void Remover_e_limpar_atualizam_a_lista()
    {
        var vm = Criar();
        vm.Adicionar(@"C:\a.txt");
        vm.Adicionar(@"C:\b.txt");

        vm.RemoverCommand.Execute(@"C:\a.txt");
        Assert.Single(vm.Caminhos);

        vm.LimparCommand.Execute(null);
        Assert.Empty(vm.Caminhos);
        Assert.False(vm.TriturarCommand.CanExecute(null));
    }
}
