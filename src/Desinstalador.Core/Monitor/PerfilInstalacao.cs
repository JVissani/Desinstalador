using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Monitor;

/// <summary>Um item que o instalador criou, guardado no perfil.</summary>
public sealed record ItemPerfil(TipoResiduo Tipo, string Caminho);

/// <summary>
/// O que um instalador criou no sistema, observado pelo monitor. Fica salvo para, na hora de desinstalar,
/// o varredor saber EXATAMENTE o que pertence ao programa (confiança maior que adivinhar por nome).
/// </summary>
public sealed class PerfilInstalacao
{
    public int Versao { get; set; } = 1;

    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Nome dado pelo usuário (ex.: "Acme Editor 3.1").</summary>
    public string Nome { get; set; } = string.Empty;

    /// <summary>
    /// Id do programa na lista de instalados (nome da chave em ...\Uninstall\&lt;Id&gt;), quando o monitor o detectou.
    /// É o elo para encontrar o perfil na hora de desinstalar.
    /// </summary>
    public string? ProgramaId { get; set; }

    public DateTimeOffset CriadoEm { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Foi gerado a partir de fotos truncadas: pode estar faltando coisa.</summary>
    public bool Incompleto { get; set; }

    public List<ItemPerfil> Itens { get; set; } = new();
}
