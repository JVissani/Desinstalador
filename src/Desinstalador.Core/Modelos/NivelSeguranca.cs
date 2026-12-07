namespace Desinstalador.Core.Modelos;

/// <summary>
/// Confiança de que o item pertence ao programa removido.
/// </summary>
/// <remarks>
/// A ORDEM dos valores importa: quanto maior o número, maior o risco. Isso permite ordenar a lista
/// mostrando primeiro o que é mais seguro e comparar níveis com os operadores &lt; e &gt;.
/// </remarks>
public enum NivelSeguranca
{
    /// <summary>Quase certeza de que é do programa (ex.: dentro da pasta de instalação). Marcado por padrão.</summary>
    Seguro = 0,

    /// <summary>Provavelmente é do programa, mas o usuário deve revisar.</summary>
    Moderado = 1,

    /// <summary>Possível relação (ex.: chave da editora, compartilhada com outros produtos). Revisão obrigatória.</summary>
    Avancado = 2,

    /// <summary>Área crítica do Windows. NUNCA pode ser removido, mesmo que o usuário peça.</summary>
    Protegido = 3,
}
