using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Desinstalador.Infrastructure.Windows.Registro;

namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Fonte de candidatos baseada no perfil gravado pelo monitor de instalações: devolve exatamente o que o
/// instalador deste programa criou, e que ainda existe.
/// </summary>
/// <remarks>
/// Só devolve itens que AINDA existem (o desinstalador oficial já pode ter apagado parte deles), para a tela não
/// mostrar fantasmas. O candidato sai marcado como <see cref="CandidatoResiduo.ConfirmadoPeloMonitor"/>; a decisão de
/// segurança (área protegida) continua sendo do classificador e da proteção dupla na remoção.
/// </remarks>
public sealed class VarredorPerfilMonitor : IFonteResiduos
{
    private readonly IRepositorioPerfis _perfis;
    private readonly IRepositorioRegistro _registro;

    public VarredorPerfilMonitor(IRepositorioPerfis perfis, IRepositorioRegistro registro)
    {
        _perfis = perfis;
        _registro = registro;
    }

    public string Nome => "Perfil do monitor";

    public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento)
    {
        // Já estamos numa thread de trabalho (o varredor roda fora da interface); bloquear aqui é aceitável.
        var perfil = _perfis.BuscarPorProgramaAsync(alvo.Id, cancelamento).GetAwaiter().GetResult();
        if (perfil is null)
        {
            yield break;
        }

        foreach (var item in perfil.Itens)
        {
            cancelamento.ThrowIfCancellationRequested();

            if (Existe(item))
            {
                yield return new CandidatoResiduo(item.Tipo, item.Caminho, ConfirmadoPeloMonitor: true);
            }
        }
    }

    private bool Existe(Core.Monitor.ItemPerfil item) => item.Tipo switch
    {
        TipoResiduo.Arquivo or TipoResiduo.Atalho => File.Exists(item.Caminho),
        TipoResiduo.Pasta => Directory.Exists(item.Caminho),
        TipoResiduo.ChaveRegistro => _registro.Existe(item.Caminho),
        TipoResiduo.ValorRegistro => ValorExiste(item.Caminho),
        _ => false,
    };

    // Valor de registro: o caminho é "chave\nome"; separamos no último '\'.
    private bool ValorExiste(string caminho)
    {
        var corte = caminho.LastIndexOf('\\');
        return corte > 0 && _registro.LerValores(caminho[..corte]).ContainsKey(caminho[(corte + 1)..]);
    }
}
