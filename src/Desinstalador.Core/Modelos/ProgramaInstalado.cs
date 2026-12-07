namespace Desinstalador.Core.Modelos;

/// <summary>
/// Um programa instalado no computador, já "traduzido" do registro/Store para um modelo neutro.
/// </summary>
/// <remarks>
/// Por que um modelo neutro: a interface e as regras de negócio não precisam saber se a informação
/// veio de HKLM, HKCU, MSI ou da Store — isso fica isolado na camada Infrastructure.
/// </remarks>
public sealed record ProgramaInstalado
{
    /// <summary>Identificador estável (caminho da chave do registro ou PackageFullName da Store).</summary>
    public required string Id { get; init; }

    public required string Nome { get; init; }

    public string? Editora { get; init; }

    public string? Versao { get; init; }

    /// <summary>Pasta de instalação informada pelo programa (muitos instaladores deixam em branco ou erram).</summary>
    public string? LocalInstalacao { get; init; }

    /// <summary>Comando oficial de desinstalação (UninstallString).</summary>
    public string? ComandoDesinstalacao { get; init; }

    /// <summary>Comando silencioso, quando o instalador fornece (QuietUninstallString).</summary>
    public string? ComandoDesinstalacaoSilenciosa { get; init; }

    /// <summary>
    /// Caminho completo da chave de desinstalação, no formato "HKLM\SOFTWARE\...\Uninstall\NomeDaChave".
    /// É a mesma convenção usada pelo varredor, para podermos comparar caminhos diretamente.
    /// </summary>
    public string? ChaveRegistro { get; init; }

    public OrigemPrograma Origem { get; init; } = OrigemPrograma.RegistroWin32;

    public EscopoInstalacao Escopo { get; init; } = EscopoInstalacao.Maquina;

    public ArquiteturaPrograma Arquitetura { get; init; } = ArquiteturaPrograma.Desconhecida;

    public long? TamanhoEstimadoKb { get; init; }

    public DateOnly? DataInstalacao { get; init; }

    /// <summary>
    /// Valor bruto de <c>DisplayIcon</c> (ex.: <c>"C:\x\app.exe",0</c>). Opcional; a tela o interpreta com
    /// <see cref="Programas.ReferenciaIcone.Interpretar"/> e mostra um ícone genérico quando falta ou falha.
    /// </summary>
    public string? CaminhoIcone { get; init; }

    /// <summary>Marcado pelo próprio programa como componente de sistema (normalmente oculto das listas).</summary>
    public bool EhComponenteDeSistema { get; init; }
}
