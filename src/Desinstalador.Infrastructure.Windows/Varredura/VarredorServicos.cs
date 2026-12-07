using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Varredura;
using Desinstalador.Infrastructure.Windows.Registro;

namespace Desinstalador.Infrastructure.Windows.Varredura;

/// <summary>
/// Procura serviços do Windows que pertencem ao programa: o nome (ou nome de exibição) corresponde,
/// OU o executável do serviço (ImagePath) fica na pasta de instalação.
/// </summary>
/// <remarks>
/// Os serviços ficam em HKLM\SYSTEM\CurrentControlSet\Services\&lt;nome&gt;. O candidato devolvido é o NOME do serviço
/// (e não o caminho do registro, que é área protegida), com o ImagePath em <c>Detalhe</c> para o classificador avaliar.
/// </remarks>
public sealed class VarredorServicos : IFonteResiduos
{
    private readonly IRepositorioRegistro _registro;
    private readonly OpcoesVarredura _opcoes;

    public VarredorServicos(IRepositorioRegistro registro, OpcoesVarredura opcoes)
    {
        _registro = registro;
        _opcoes = opcoes;
    }

    public string Nome => "Serviços";

    public IEnumerable<CandidatoResiduo> Buscar(ProgramaInstalado alvo, TermosBusca termos, CancellationToken cancelamento)
    {
        foreach (var servico in _registro.ListarSubchaves(_opcoes.ChaveServicos))
        {
            cancelamento.ThrowIfCancellationRequested();

            var valores = _registro.LerValores($@"{_opcoes.ChaveServicos}\{servico}");
            var imagePath = valores.TryGetValue("ImagePath", out var caminho) ? caminho as string : null;
            var exibicao = valores.TryGetValue("DisplayName", out var nomeExibicao) ? nomeExibicao as string : null;

            var casaPeloNome = termos.Avaliar(servico) == TipoCorrespondencia.Nome
                               || termos.Avaliar(exibicao) == TipoCorrespondencia.Nome;

            if (casaPeloNome || termos.ComandoApontaParaLocal(imagePath))
            {
                yield return new CandidatoResiduo(TipoResiduo.Servico, servico, imagePath);
            }
        }
    }
}
