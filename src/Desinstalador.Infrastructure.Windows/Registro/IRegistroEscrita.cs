namespace Desinstalador.Infrastructure.Windows.Registro;

/// <summary>Tipos de valor do registro que sabemos salvar e restaurar fielmente.</summary>
public enum TipoValorRegistro
{
    String = 0,

    /// <summary>Texto com variáveis (%ProgramFiles%) que NÃO devem ser expandidas ao salvar.</summary>
    ExpandString = 1,

    MultiString = 2,
    DWord = 3,
    QWord = 4,
    Binary = 5,
}

/// <summary>
/// Um valor de registro em formato neutro, serializável em JSON. Só UM dos campos de dados é usado, conforme o tipo.
/// </summary>
/// <param name="Nome">Nome do valor; vazio ("") é o valor padrão da chave.</param>
public sealed record ValorRegistroSalvo(
    string Nome,
    TipoValorRegistro Tipo,
    string? Texto = null,
    string[]? Linhas = null,
    long? Numero = null,
    byte[]? Binario = null);

/// <summary>
/// Leitura COMPLETA (com tipos) e ESCRITA do registro. É a única porta de entrada para alterar o registro e existe como
/// interface para o backup e o removedor serem testados com um registro falso, sem tocar o registro real.
/// </summary>
/// <remarks>
/// Diferente de <see cref="IRepositorioRegistro"/> (que engole erros para a varredura seguir), aqui os erros SÃO lançados:
/// quem salva ou apaga precisa saber que algo falhou. Caminhos usam a sigla do hive: "HKLM\SOFTWARE\Acme".
/// </remarks>
public interface IRegistroEscrita
{
    bool Existe(string caminho);

    IReadOnlyList<string> ListarSubchaves(string caminho);

    /// <summary>Todos os valores da chave, com tipo, sem expandir variáveis de ambiente.</summary>
    IReadOnlyList<ValorRegistroSalvo> LerValores(string caminho);

    void CriarChave(string caminho);

    void DefinirValor(string caminho, ValorRegistroSalvo valor);

    /// <summary>Remove a chave e todas as subchaves. Não falha se a chave não existir.</summary>
    void ExcluirChaveComSubchaves(string caminho);

    /// <summary>Remove um valor. Não falha se ele não existir.</summary>
    void ExcluirValor(string caminho, string nome);
}
