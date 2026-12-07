namespace Desinstalador.Core.Modelos;

/// <summary>Como o desinstalador oficial do programa deve ser executado.</summary>
public enum ModoDesinstalacao
{
    /// <summary>Usa o comando padrão (com a tela do próprio desinstalador).</summary>
    Padrao = 0,

    /// <summary>Usa o comando silencioso quando existir (sem telas), ideal para remoção em lote.</summary>
    Silencioso = 1,

    /// <summary>
    /// Não executa o desinstalador oficial (quebrado ou ausente): remove apenas por varredura.
    /// </summary>
    Forcado = 2,
}
