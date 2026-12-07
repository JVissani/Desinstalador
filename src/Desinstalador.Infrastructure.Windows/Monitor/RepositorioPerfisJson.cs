using System.Text.Json;
using System.Text.Json.Serialization;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Monitor;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Monitor;

/// <summary>Guarda cada perfil em um arquivo JSON próprio ("{id}.json") dentro de uma pasta.</summary>
/// <remarks>
/// Um arquivo por perfil: um perfil corrompido não impede de ler os outros. A gravação é atômica
/// (escreve em .tmp e renomeia), então uma queda de energia nunca deixa um JSON pela metade.
/// </remarks>
public sealed class RepositorioPerfisJson : IRepositorioPerfis
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _pasta;
    private readonly ILogger<RepositorioPerfisJson> _log;

    public RepositorioPerfisJson(string pasta, ILogger<RepositorioPerfisJson> log)
    {
        _pasta = pasta;
        _log = log;
    }

    public static string PastaPadrao() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Desinstalador", "Perfis");

    public async Task SalvarAsync(PerfilInstalacao perfil, CancellationToken cancelamento = default)
    {
        Directory.CreateDirectory(_pasta);
        var destino = CaminhoDe(perfil.Id);
        var temporario = destino + ".tmp";

        await using (var fluxo = File.Create(temporario))
        {
            await JsonSerializer.SerializeAsync(fluxo, perfil, Json, cancelamento);
        }

        File.Move(temporario, destino, overwrite: true);
    }

    public async Task<IReadOnlyList<PerfilInstalacao>> ListarAsync(CancellationToken cancelamento = default)
    {
        var perfis = new List<PerfilInstalacao>();
        if (!Directory.Exists(_pasta))
        {
            return perfis;
        }

        foreach (var arquivo in Directory.EnumerateFiles(_pasta, "*.json"))
        {
            cancelamento.ThrowIfCancellationRequested();
            try
            {
                await using var fluxo = File.OpenRead(arquivo);
                var perfil = await JsonSerializer.DeserializeAsync<PerfilInstalacao>(fluxo, Json, cancelamento);
                if (perfil is not null)
                {
                    perfis.Add(perfil);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // Um perfil ilegível não pode esconder os demais; só registramos qual arquivo falhou.
                _log.LogWarning(ex, "Perfil de instalação ignorado (ilegível): {Arquivo}", arquivo);
            }
        }

        return perfis.OrderByDescending(p => p.CriadoEm).ToList();
    }

    public async Task<PerfilInstalacao?> BuscarPorProgramaAsync(string programaId, CancellationToken cancelamento = default)
        => (await ListarAsync(cancelamento))
            .FirstOrDefault(p => string.Equals(p.ProgramaId, programaId, StringComparison.OrdinalIgnoreCase));

    public Task ExcluirAsync(Guid id, CancellationToken cancelamento = default)
    {
        var arquivo = CaminhoDe(id);
        if (File.Exists(arquivo))
        {
            File.Delete(arquivo);
        }

        return Task.CompletedTask;
    }

    // O nome do arquivo vem de um Guid, nunca de texto do usuário: não há como escapar da pasta (path traversal).
    private string CaminhoDe(Guid id) => Path.Combine(_pasta, id.ToString("N") + ".json");
}
