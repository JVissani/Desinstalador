namespace Desinstalador.Infrastructure.Windows.Elevado;

/// <summary>Configuração da comunicação entre a interface (usuário comum) e o serviço elevado.</summary>
public sealed record OpcoesElevado
{
    /// <summary>Nome do named pipe. Local à máquina; clientes remotos são recusados.</summary>
    public string NomePipe { get; init; } = "Desinstalador.Elevado";

    /// <summary>
    /// SIDs de usuários (ex.: "S-1-5-21-...") autorizados a pedir operações ao serviço, além de administradores elevados e do SYSTEM.
    /// Vem da instalação (o instalador grava o usuário que instalou). Vazio = só administradores elevados falam com o serviço.
    /// </summary>
    public IReadOnlyList<string> UsuariosPermitidos { get; init; } = Array.Empty<string>();

    /// <summary>Tamanho máximo de uma mensagem. Impede que um cliente faça o serviço alocar memória sem limite.</summary>
    public int TamanhoMaximoMensagem { get; init; } = 4 * 1024 * 1024;

    /// <summary>Máximo de itens por pedido (backup/remoção).</summary>
    public int MaximoItensPorPedido { get; init; } = 20_000;

    /// <summary>Quantas conexões o serviço atende ao mesmo tempo.</summary>
    public int MaximoConexoes { get; init; } = 4;

    /// <summary>Quanto o cliente espera para conectar (o serviço pode não estar instalado).</summary>
    public TimeSpan TempoLimiteConexao { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>Quanto o serviço espera o cliente enviar o pedido depois de conectar.</summary>
    public TimeSpan TempoLimiteLeituraPedido { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Quanto o cliente espera pela resposta (backup de vários GiB pode demorar).</summary>
    public TimeSpan TempoLimiteOperacao { get; init; } = TimeSpan.FromMinutes(30);
}
