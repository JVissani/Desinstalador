using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Core.Monitor;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Monitor;

/// <summary>
/// Tira a "foto" do sistema (arquivos + registro) nas áreas de <see cref="OpcoesMonitor"/>. SOMENTE LEITURA.
/// </summary>
/// <remarks>
/// Falhas isoladas: pasta sem permissão ou chave inacessível são puladas e registradas no log; nunca derrubam a captura.
/// Links simbólicos/junções não são seguidos (evita laços e sair da área monitorada).
/// </remarks>
public sealed class CapturadorInstantaneo : ICapturadorInstantaneo
{
    private readonly IRepositorioRegistro _registro;
    private readonly OpcoesMonitor _opcoes;
    private readonly ILogger<CapturadorInstantaneo> _log;

    public CapturadorInstantaneo(IRepositorioRegistro registro, OpcoesMonitor opcoes, ILogger<CapturadorInstantaneo> log)
    {
        _registro = registro;
        _opcoes = opcoes;
        _log = log;
    }

    /// <summary>Captura em segundo plano, para não travar a interface; cancelável.</summary>
    public Task<Instantaneo> CapturarAsync(CancellationToken cancelamento = default)
        => Task.Run(() => Capturar(cancelamento), cancelamento);

    public Instantaneo Capturar(CancellationToken cancelamento = default)
    {
        var foto = new Instantaneo();

        foreach (var pasta in _opcoes.PastasArquivos)
        {
            if (!CapturarPasta(foto, pasta, 0, cancelamento))
            {
                break;
            }
        }

        foreach (var chave in _opcoes.ChavesRegistro)
        {
            if (!CapturarChave(foto, chave, 0, cancelamento))
            {
                break;
            }
        }

        return foto;
    }

    /// <summary>Devolve false se o limite de entradas foi atingido (para o chamador parar).</summary>
    private bool CapturarPasta(Instantaneo foto, string caminho, int nivel, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!Directory.Exists(caminho))
        {
            return true;
        }

        if (!Adicionar(foto, new EntradaInstantaneo(TipoResiduo.Pasta, caminho)))
        {
            return false;
        }

        if (nivel >= _opcoes.ProfundidadeArquivos)
        {
            return true;
        }

        try
        {
            var info = new DirectoryInfo(caminho);
            foreach (var arquivo in info.EnumerateFiles())
            {
                ct.ThrowIfCancellationRequested();
                if (arquivo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                var assinatura = $"{arquivo.Length}|{arquivo.LastWriteTimeUtc.Ticks}";
                if (!Adicionar(foto, new EntradaInstantaneo(TipoResiduo.Arquivo, arquivo.FullName, assinatura)))
                {
                    return false;
                }
            }

            foreach (var sub in info.EnumerateDirectories())
            {
                if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                if (!CapturarPasta(foto, sub.FullName, nivel + 1, ct))
                {
                    return false;
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _log.LogDebug(ex, "Pasta ignorada no monitor: {Pasta}", caminho);
        }

        return true;
    }

    private bool CapturarChave(Instantaneo foto, string chave, int nivel, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!_registro.Existe(chave))
        {
            return true;
        }

        if (!Adicionar(foto, new EntradaInstantaneo(TipoResiduo.ChaveRegistro, chave)))
        {
            return false;
        }

        foreach (var (nome, dado) in _registro.LerValores(chave))
        {
            if (!Adicionar(foto, new EntradaInstantaneo(TipoResiduo.ValorRegistro, $@"{chave}\{nome}", AssinaturaDe(dado))))
            {
                return false;
            }
        }

        if (nivel >= _opcoes.ProfundidadeRegistro)
        {
            return true;
        }

        foreach (var sub in _registro.ListarSubchaves(chave))
        {
            if (!CapturarChave(foto, $@"{chave}\{sub}", nivel + 1, ct))
            {
                return false;
            }
        }

        return true;
    }

    private bool Adicionar(Instantaneo foto, EntradaInstantaneo entrada)
    {
        if (foto.Quantidade >= _opcoes.MaximoEntradas)
        {
            foto.Truncado = true;
            _log.LogWarning("Monitor: limite de {Max} entradas atingido; a foto ficou incompleta.", _opcoes.MaximoEntradas);
            return false;
        }

        foto.Adicionar(entrada);
        return true;
    }

    /// <summary>Resumo do dado só para detectar mudança. Listas (REG_MULTI_SZ) e binários viram texto estável.</summary>
    internal static string AssinaturaDe(object? dado) => dado switch
    {
        null => "<nulo>",
        byte[] bytes => "b:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)),
        string[] linhas => "m:" + string.Join("\u0001", linhas),
        _ => "v:" + dado,
    };
}
