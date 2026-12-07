using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Procura tarefas agendadas (ex.: atualizadores automáticos) cujo nome ou pasta corresponde ao programa.
/// </summary>
/// <remarks>
/// O Agendador guarda cada tarefa como um arquivo dentro de "%SystemRoot%\System32\Tasks". Ler essa pasta evita
/// depender de COM/PowerShell e funciona sem processos externos. Em contas sem privilégio de administrador a pasta
/// pode ser ilegível: nesse caso a fonte simplesmente não devolve nada (e registra o motivo).
/// O caminho devolvido é RELATIVO à pasta de tarefas, ex.: "\Foo\Atualizador".
/// </remarks>
public sealed class VarredorTarefas : IFonteResiduos
{
    private readonly OpcoesVarredura _opcoes;
    private readonly ILogger<VarredorTarefas> _log;

    public VarredorTarefas(OpcoesVarredura opcoes, ILogger<VarredorTarefas> log)
    {
        _opcoes = opcoes;
        _log = log;
    }

    public string Nome => "Tarefas agendadas";

    public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento)
    {
        var raiz = _opcoes.PastaTarefas;
        if (string.IsNullOrWhiteSpace(raiz) || !Directory.Exists(raiz))
        {
            yield break;
        }

        List<string> entradas;
        try
        {
            // Até 2 níveis: "Tasks\Tarefa" e "Tasks\Pasta\Tarefa".
            entradas = Directory.EnumerateFileSystemEntries(raiz, "*", SearchOption.AllDirectories)
                .Where(e => Profundidade(raiz, e) <= 2)
                .ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _log.LogWarning(ex, "Sem acesso à pasta de tarefas agendadas ({Pasta}); a fonte {Fonte} foi ignorada. Execute como administrador.", raiz, Nome);
            yield break;
        }

        foreach (var entrada in entradas)
        {
            cancelamento.ThrowIfCancellationRequested();

            var nome = Path.GetFileName(entrada);
            if (termos.Avaliar(nome) != TipoCorrespondencia.Nome)
            {
                continue;
            }

            var relativo = "\\" + Path.GetRelativePath(raiz, entrada).Replace('/', '\\');
            yield return new CandidatoResiduo(TipoResiduo.TarefaAgendada, relativo);
        }
    }

    private static int Profundidade(string raiz, string caminho)
        => Path.GetRelativePath(raiz, caminho).Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries).Length;
}
