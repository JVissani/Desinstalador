using Desinstalador.Infrastructure.Windows.Desinstalacao;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>Implementação real: usa sc.exe e schtasks.exe (ferramentas oficiais do Windows, sem P/Invoke).</summary>
public sealed class GerenciadorSistemaWindows : IGerenciadorSistema
{
    // Códigos de erro do Windows que significam "já está como queríamos".
    private const int ServicoNaoExiste = 1060;
    private const int ServicoNaoIniciado = 1062;
    private const int ServicoMarcadoParaExclusao = 1072;   // some de vez quando o último handle fechar / no reinício

    private readonly IExecutorProcessos _processos;
    private readonly OpcoesSistema _opcoes;
    private readonly ILogger<GerenciadorSistemaWindows> _log;

    public GerenciadorSistemaWindows(IExecutorProcessos processos, OpcoesSistema opcoes, ILogger<GerenciadorSistemaWindows> log)
    {
        _processos = processos;
        _opcoes = opcoes;
        _log = log;
    }

    public async Task ExcluirServicoAsync(string nome, CancellationToken cancelamento = default)
    {
        if (!ValidadorSistema.NomeServicoValido(nome))
        {
            throw new ArgumentException($"Nome de serviço inválido: '{nome}'.", nameof(nome));
        }

        // Parar primeiro: o resultado é só informativo (serviço parado, dependentes etc. não impedem a exclusão).
        var parar = await Sc($"stop \"{nome}\"", cancelamento);
        if (parar is not (0 or ServicoNaoExiste or ServicoNaoIniciado))
        {
            _log.LogWarning("sc stop '{Servico}' retornou {Codigo}; seguimos para a exclusão.", nome, parar);
        }

        var excluir = await Sc($"delete \"{nome}\"", cancelamento);
        if (excluir is not (0 or ServicoNaoExiste or ServicoMarcadoParaExclusao))
        {
            throw new IOException($"sc delete '{nome}' falhou (código {excluir}).");
        }

        if (excluir == ServicoMarcadoParaExclusao)
        {
            _log.LogWarning("O serviço '{Servico}' foi marcado para exclusão; some por completo após fechar os usos ou reiniciar.", nome);
        }
    }

    public async Task ExcluirTarefaAsync(string caminho, CancellationToken cancelamento = default)
    {
        if (!ValidadorSistema.CaminhoTarefaValido(caminho))
        {
            throw new ArgumentException($"Caminho de tarefa inválido: '{caminho}'.", nameof(caminho));
        }

        var codigo = await Schtasks($"/Delete /TN \"{caminho}\" /F", cancelamento);
        if (codigo != 0)
        {
            throw new IOException($"schtasks /Delete '{caminho}' falhou (código {codigo}).");
        }
    }

    public async Task CriarTarefaDeXmlAsync(string caminho, string arquivoXml, CancellationToken cancelamento = default)
    {
        if (!ValidadorSistema.CaminhoTarefaValido(caminho) || arquivoXml.Contains('"'))
        {
            throw new ArgumentException($"Tarefa ou arquivo inválido: '{caminho}'.", nameof(caminho));
        }

        var codigo = await Schtasks($"/Create /TN \"{caminho}\" /XML \"{arquivoXml}\" /F", cancelamento);
        if (codigo != 0)
        {
            throw new IOException($"schtasks /Create '{caminho}' falhou (código {codigo}).");
        }
    }

    // Caminho completo em System32: não dependemos do PATH (que poderia apontar para um programa falso).
    private Task<int> Sc(string argumentos, CancellationToken cancelamento)
        => _processos.ExecutarAsync(new SolicitacaoProcesso(Path.Combine(Environment.SystemDirectory, "sc.exe"), argumentos, ComoAdministrador: true), _opcoes.TempoLimiteComando, cancelamento);

    private Task<int> Schtasks(string argumentos, CancellationToken cancelamento)
        => _processos.ExecutarAsync(new SolicitacaoProcesso(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), argumentos, ComoAdministrador: true), _opcoes.TempoLimiteComando, cancelamento);
}
