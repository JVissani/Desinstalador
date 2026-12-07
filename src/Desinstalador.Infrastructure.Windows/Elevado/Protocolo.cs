using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Infrastructure.Windows.Elevado;

/// <summary>
/// Operações que o serviço elevado aceita. De propósito NÃO existe "executar comando": o serviço só sabe fazer
/// o que o Desinstalador faz (backup, restauração, remoção), sempre com as próprias validações.
/// Um canal que executasse comandos arbitrários seria uma porta aberta para escalar privilégios.
/// </summary>
public enum OperacaoElevada
{
    Ping = 0,
    CriarBackup = 1,
    Restaurar = 2,
    Listar = 3,
    Remover = 4,

    /// <summary>Exclui um ponto de restauração (só pelo Id). Só mexe na pasta de backups.</summary>
    ExcluirBackup = 5,
}

public sealed record RequisicaoElevada
{
    public int Versao { get; init; } = Protocolo.VersaoAtual;

    public OperacaoElevada Operacao { get; init; }

    public string? Descricao { get; init; }

    public List<ItemResidual>? Itens { get; init; }

    /// <summary>Restaurar: só o Id. O serviço acha a pasta do backup sozinho; nunca confia em caminho vindo do cliente.</summary>
    public Guid? PontoId { get; init; }
}

public sealed record RespostaElevada
{
    public int Versao { get; init; } = Protocolo.VersaoAtual;

    public bool Sucesso { get; init; }

    /// <summary>
    /// false = mensagem intermediária de progresso (só <see cref="Progresso"/> vem preenchido); o pedido continua.
    /// true = resposta final (padrão). O cliente lê mensagens até receber a final.
    /// </summary>
    public bool Final { get; init; } = true;

    public ProgressoItem? Progresso { get; init; }

    public string? Erro { get; init; }

    public PontoRestauracao? Ponto { get; init; }

    public List<PontoRestauracao>? Pontos { get; init; }

    public ResultadoRemocao? Remocao { get; init; }

    public ResultadoRestauracao? Restauracao { get; init; }

    public List<TipoResiduo>? TiposSuportados { get; init; }

    public static RespostaElevada Falha(string erro) => new() { Sucesso = false, Erro = erro };
}

/// <summary>Formato das mensagens: 4 bytes (little-endian) com o tamanho + JSON UTF-8.</summary>
public static class Protocolo
{
    public const int VersaoAtual = 1;

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task EscreverAsync<T>(Stream fluxo, T mensagem, CancellationToken cancelamento)
    {
        var dados = JsonSerializer.SerializeToUtf8Bytes(mensagem, Json);
        var cabecalho = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(cabecalho, dados.Length);

        await fluxo.WriteAsync(cabecalho, cancelamento);
        await fluxo.WriteAsync(dados, cancelamento);
        await fluxo.FlushAsync(cancelamento);
    }

    /// <summary>Lê uma mensagem. Devolve null se o outro lado fechou sem enviar nada; lança InvalidDataException se a mensagem é inválida.</summary>
    public static async Task<T?> LerAsync<T>(Stream fluxo, int tamanhoMaximo, CancellationToken cancelamento)
        where T : class
    {
        var cabecalho = new byte[4];
        var lidos = await LerBlocoAsync(fluxo, cabecalho, cancelamento);
        if (lidos == 0)
        {
            return null;
        }

        if (lidos < 4)
        {
            throw new InvalidDataException("Mensagem truncada (cabeçalho incompleto).");
        }

        var tamanho = BinaryPrimitives.ReadInt32LittleEndian(cabecalho);

        // Validamos o tamanho ANTES de alocar: um cliente mal-intencionado poderia declarar 2 GiB.
        if (tamanho <= 0 || tamanho > tamanhoMaximo)
        {
            throw new InvalidDataException($"Tamanho de mensagem inválido ({tamanho}).");
        }

        var dados = new byte[tamanho];
        if (await LerBlocoAsync(fluxo, dados, cancelamento) < tamanho)
        {
            throw new InvalidDataException("Mensagem truncada (corpo incompleto).");
        }

        try
        {
            return JsonSerializer.Deserialize<T>(dados, Json) ?? throw new InvalidDataException("Mensagem vazia.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("JSON inválido: " + ex.Message, ex);
        }
    }

    private static async Task<int> LerBlocoAsync(Stream fluxo, byte[] destino, CancellationToken cancelamento)
    {
        var total = 0;
        while (total < destino.Length)
        {
            var n = await fluxo.ReadAsync(destino.AsMemory(total), cancelamento);
            if (n == 0)
            {
                break;
            }

            total += n;
        }

        return total;
    }
}
