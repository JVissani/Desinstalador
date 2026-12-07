using System.Security.Cryptography;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.ExclusaoSegura;

/// <summary>Parâmetros da exclusão segura.</summary>
public sealed record OpcoesTrituracao
{
    /// <summary>
    /// Quantas vezes sobrescrever. As passagens intermediárias usam dados aleatórios e a ÚLTIMA grava zeros
    /// (assim, o arquivo triturado não deixa um "padrão" aleatório suspeito). 3 é um bom equilíbrio: acima disso
    /// o ganho em discos modernos é praticamente nulo e o tempo cresce linearmente.
    /// </summary>
    public int Passagens { get; init; } = 3;

    /// <summary>Tamanho do bloco gravado por vez (equilibra memória e velocidade).</summary>
    public int TamanhoBloco { get; init; } = 1024 * 1024;
}

/// <summary>
/// Sobrescreve e apaga arquivos e pastas. Valida cada caminho antes de tocar em qualquer coisa.
/// </summary>
/// <remarks>
/// SEGURANÇA (o que NUNCA acontece):
///  - caminho relativo, raiz de disco ou área protegida do Windows: recusado;
///  - links simbólicos/junções: o link é removido, nunca o conteúdo apontado;
///  - falha em um arquivo não interrompe os demais (o resultado lista cada falha).
/// PASSOS por arquivo: limpa atributo somente leitura → sobrescreve N vezes com gravação direta no disco (WriteThrough +
/// Flush) → trunca para zero (apaga o tamanho original dos metadados) → renomeia para um nome aleatório (apaga o nome
/// original do diretório) → exclui.
/// </remarks>
public sealed class TrituradorArquivos : ITrituradorArquivos
{
    private readonly OpcoesTrituracao _opcoes;
    private readonly ProtecaoCaminhos _protecao;
    private readonly ILogger<TrituradorArquivos> _log;

    public TrituradorArquivos(OpcoesTrituracao opcoes, ProtecaoCaminhos protecao, ILogger<TrituradorArquivos> log)
    {
        _opcoes = opcoes;
        _protecao = protecao;
        _log = log;
    }

    public Task<ResultadoTrituracao> TriturarAsync(IReadOnlyCollection<string> caminhos, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        ArgumentNullException.ThrowIfNull(caminhos);
        // Bloqueante e cheio de E/S: roda fora da thread da tela.
        return Task.Run(() => Triturar(caminhos, cancelamento, progresso), cancelamento);
    }

    private ResultadoTrituracao Triturar(IReadOnlyCollection<string> caminhos, CancellationToken ct, IProgress<ProgressoItem>? progresso)
    {
        var falhas = new List<FalhaTrituracao>();
        var arquivos = 0;
        long bytes = 0;

        // Passo 1: valida e expande tudo ANTES de apagar qualquer coisa (o total para o progresso também sai daqui).
        var plano = new List<string>();
        var pastasParaRemover = new List<string>();
        foreach (var caminho in caminhos.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var motivo = Recusar(caminho);
            if (motivo is not null)
            {
                falhas.Add(new FalhaTrituracao(caminho, motivo));
                continue;
            }

            Expandir(caminho, plano, pastasParaRemover, falhas);
        }

        // Passo 2: tritura arquivo por arquivo.
        var indice = 0;
        foreach (var arquivo in plano)
        {
            ct.ThrowIfCancellationRequested();   // só ENTRE arquivos: um arquivo nunca fica pela metade
            indice++;
            progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, indice, plano.Count, TipoResiduo.Arquivo, arquivo, EstadoItem.Iniciado));

            try
            {
                bytes += TriturarArquivo(arquivo);
                arquivos++;
                progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, indice, plano.Count, TipoResiduo.Arquivo, arquivo, EstadoItem.Concluido));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.LogWarning(ex, "Exclusão segura falhou: {Arquivo}", arquivo);
                falhas.Add(new FalhaTrituracao(arquivo, ex.Message));
                progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, indice, plano.Count, TipoResiduo.Arquivo, arquivo, EstadoItem.Falhou, ex.Message));
            }
        }

        // Passo 3: pastas vazias, das mais profundas para as mais rasas. Pasta que ainda tem algo (falha acima) fica.
        foreach (var pasta in pastasParaRemover.OrderByDescending(p => p.Length))
        {
            try
            {
                if (Directory.Exists(pasta) && !Directory.EnumerateFileSystemEntries(pasta).Any())
                {
                    Directory.Delete(pasta);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                falhas.Add(new FalhaTrituracao(pasta, ex.Message));
            }
        }

        return new ResultadoTrituracao(arquivos, bytes, falhas);
    }

    /// <summary>Devolve o motivo da recusa, ou null se o caminho pode ser triturado.</summary>
    private string? Recusar(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho))
        {
            return "Informe um caminho completo.";
        }

        var raiz = Path.GetPathRoot(caminho);
        if (raiz is not null && string.Equals(raiz.TrimEnd('\\', '/'), caminho.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            return "Não é permitido triturar a raiz de um disco.";
        }

        // A proteção é puramente textual e vem ANTES do resto: um caminho do Windows é recusado pelo motivo certo.
        if (_protecao.EhProtegido(caminho))
        {
            return "Área protegida do Windows: não pode ser triturada.";
        }

        if (!Path.IsPathFullyQualified(caminho))
        {
            return "Informe um caminho completo.";
        }

        if (!File.Exists(caminho) && !Directory.Exists(caminho))
        {
            return "O item não existe.";
        }

        return null;
    }

    private static void Expandir(string caminho, List<string> arquivos, List<string> pastas, List<FalhaTrituracao> falhas)
    {
        if (File.Exists(caminho))
        {
            arquivos.Add(caminho);
            return;
        }

        var raiz = new DirectoryInfo(caminho);
        if (raiz.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            // Link para uma pasta: removemos só o link, o destino não é tocado.
            try
            {
                raiz.Delete(recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                falhas.Add(new FalhaTrituracao(caminho, ex.Message));
            }

            return;
        }

        pastas.Add(caminho);
        try
        {
            foreach (var entrada in raiz.EnumerateFileSystemInfos())
            {
                if (entrada.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    // Link de arquivo ou de pasta dentro da pasta: só o link vai embora.
                    try
                    {
                        if (entrada is DirectoryInfo d)
                        {
                            d.Delete(recursive: false);
                        }
                        else
                        {
                            entrada.Delete();
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        falhas.Add(new FalhaTrituracao(entrada.FullName, ex.Message));
                    }
                }
                else if (entrada is DirectoryInfo sub)
                {
                    Expandir(sub.FullName, arquivos, pastas, falhas);
                }
                else
                {
                    arquivos.Add(entrada.FullName);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            falhas.Add(new FalhaTrituracao(caminho, ex.Message));
        }
    }

    /// <summary>Tritura UM arquivo e devolve quantos bytes foram sobrescritos (por passagem).</summary>
    private long TriturarArquivo(string caminho)
    {
        var info = new FileInfo(caminho);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            info.Delete();   // link: só o link
            return 0;
        }

        // Somente leitura impediria abrir para escrita.
        if (info.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            info.Attributes = FileAttributes.Normal;
        }

        long tamanho;
        // FileShare.None: se outro programa estiver usando o arquivo, falha em vez de sobrescrever por baixo dele.
        using (var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            tamanho = fluxo.Length;
            Sobrescrever(fluxo, _opcoes.Passagens, _opcoes.TamanhoBloco);
            fluxo.SetLength(0);   // some com o tamanho original dos metadados
            fluxo.Flush(true);
        }

        // Apaga também o nome original (que poderia revelar o que o arquivo era).
        var pasta = Path.GetDirectoryName(caminho)!;
        var anonimo = Path.Combine(pasta, Guid.NewGuid().ToString("N"));
        File.Move(caminho, anonimo);
        File.Delete(anonimo);

        return tamanho;
    }

    /// <summary>
    /// Sobrescreve o conteúdo atual do fluxo: passagens intermediárias com dados aleatórios, a última com zeros.
    /// Público interno para ser testado diretamente (ler o arquivo depois prova que os dados mudaram).
    /// </summary>
    internal static void Sobrescrever(FileStream fluxo, int passagens, int tamanhoBloco)
    {
        var tamanho = fluxo.Length;
        var bloco = new byte[tamanhoBloco];

        for (var passagem = 1; passagem <= Math.Max(1, passagens); passagem++)
        {
            var ultima = passagem == Math.Max(1, passagens);
            fluxo.Position = 0;
            long restante = tamanho;

            while (restante > 0)
            {
                var n = (int)Math.Min(bloco.Length, restante);
                if (ultima)
                {
                    Array.Clear(bloco, 0, n);
                }
                else
                {
                    RandomNumberGenerator.Fill(bloco.AsSpan(0, n));
                }

                fluxo.Write(bloco, 0, n);
                restante -= n;
            }

            // Flush(true) pede ao sistema para gravar de fato no disco entre as passagens (e não só no cache).
            fluxo.Flush(true);
        }
    }
}
