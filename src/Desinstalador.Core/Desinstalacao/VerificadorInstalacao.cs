using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Desinstalacao;

/// <summary>
/// Implementação de <see cref="IVerificadorInstalacao"/>: relê a lista de programas (o registro) e procura o alvo pelo Id
/// (o caminho da chave Uninstall). Não confia no código de saída do desinstalador nem na lista que a tela tem em memória.
/// </summary>
/// <remarks>
/// "Sem desinstalador" (entrada órfã) = o comando oficial está vazio ou o executável que ele aponta não existe mais.
/// Comandos que existem mas são recusados por segurança (ex.: .bat, caminho sem unidade) NÃO contam como órfãos:
/// a limpeza continua bloqueada, porque o programa pode estar inteiro.
/// </remarks>
public sealed class VerificadorInstalacao : IVerificadorInstalacao
{
    private readonly IProvedorProgramas _programas;
    private readonly Func<string, bool> _arquivoExiste;
    private readonly PlanejadorDesinstalacao _planejador;

    public VerificadorInstalacao(IProvedorProgramas programas, Func<string, bool>? arquivoExiste = null, OpcoesDesinstalacao? opcoes = null)
    {
        _programas = programas;
        _arquivoExiste = arquivoExiste ?? File.Exists;
        _planejador = new PlanejadorDesinstalacao(opcoes);
    }

    public async Task<SituacaoInstalacao> VerificarAsync(ProgramaInstalado programa, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(programa);

        var instalados = await _programas.ListarAsync(cancelamento);
        var atual = instalados.FirstOrDefault(p => string.Equals(p.Id, programa.Id, StringComparison.OrdinalIgnoreCase));
        if (atual is null)
        {
            return SituacaoInstalacao.NaoInstalado;
        }

        return TemDesinstaladorUtilizavel(atual) ? SituacaoInstalacao.Instalado : SituacaoInstalacao.InstaladoSemDesinstalador;
    }

    private bool TemDesinstaladorUtilizavel(ProgramaInstalado atual)
    {
        var plano = _planejador.Planejar(atual, ModoDesinstalacao.Padrao);

        if (!plano.Valido)
        {
            // Inválido por falta de comando = órfão. Inválido por outro motivo (comando recusado) = continua "instalado".
            var semComando = string.IsNullOrWhiteSpace(atual.ComandoDesinstalacao)
                             && string.IsNullOrWhiteSpace(atual.ComandoDesinstalacaoSilenciosa);
            return !semComando;
        }

        // Só caminhos completos (C:\...) são conferidos no disco; msiexec/rundll32 são do próprio Windows.
        var executavel = plano.Executavel;
        if (!string.IsNullOrWhiteSpace(executavel) && Path.IsPathFullyQualified(executavel))
        {
            return _arquivoExiste(executavel);
        }

        return true;
    }
}
