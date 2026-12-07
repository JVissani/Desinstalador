namespace Desinstalador.Infrastructure.Windows.Registro;

/// <summary>
/// Leitura SOMENTE LEITURA do registro. Existe como interface para que os varredores possam ser testados
/// com um registro falso, sem precisar do Windows.
/// </summary>
/// <remarks>
/// Os caminhos usam a sigla do hive: "HKLM\SOFTWARE\Acme", "HKCU\SOFTWARE\Acme".
/// Todos os métodos devolvem vazio (nunca lançam) quando a chave não existe ou não há permissão.
/// </remarks>
public interface IRepositorioRegistro
{
    /// <summary>Nomes das subchaves diretas da chave.</summary>
    IReadOnlyList<string> ListarSubchaves(string caminho);

    /// <summary>Valores da chave (nome → dado). O nome padrão (default) é omitido.</summary>
    IReadOnlyDictionary<string, object?> LerValores(string caminho);

    /// <summary>Se a chave existe.</summary>
    bool Existe(string caminho);
}
