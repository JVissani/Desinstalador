using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Abstracoes;

/// <summary>Situação de um programa no Windows, relida na hora (nunca a da lista em memória).</summary>
public enum SituacaoInstalacao
{
    /// <summary>A chave de desinstalação não existe mais: o programa saiu do Windows. A limpeza de restos é liberada.</summary>
    NaoInstalado,

    /// <summary>A chave de desinstalação ainda existe e há um desinstalador oficial. A limpeza de restos fica BLOQUEADA.</summary>
    Instalado,

    /// <summary>
    /// A chave existe, mas não há desinstalador oficial utilizável (comando vazio ou arquivo ausente): entrada órfã.
    /// A limpeza só é permitida com aviso explícito ao usuário.
    /// </summary>
    InstaladoSemDesinstalador,
}

/// <summary>
/// Confere se um programa ainda está instalado relendo o registro (a chave "Uninstall" dele).
/// É a trava que impede limpar restos — pasta de instalação, chave Uninstall, desinstalador — ANTES de o
/// desinstalador oficial rodar.
/// </summary>
public interface IVerificadorInstalacao
{
    Task<SituacaoInstalacao> VerificarAsync(ProgramaInstalado programa, CancellationToken cancelamento = default);
}
