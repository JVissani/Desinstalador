using System.Security;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>
/// Remove pastas, arquivos, atalhos e chaves/valores do registro. NUNCA deve ser chamado sem backup: use o
/// <c>ServicoLimpezaResiduos</c>, que garante essa ordem.
/// </summary>
/// <remarks>
/// Camadas de proteção (todas independentes do nível recebido, pois o item pode ter sido forjado):
///  1) nível "Protegido" é recusado;  2) o caminho é conferido de novo contra as áreas protegidas (inclui "..", 8.3, rede);
///  3) a raiz de um hive do registro e a raiz de um disco nunca são apagadas.
/// Cada item é isolado: uma falha é registrada com o caminho exato e os demais seguem.
/// Itens que já não existem contam como removidos (a operação é idempotente).
/// Serviços e tarefas agendadas ainda NÃO são suportados (exigem o gerenciador de serviços e o agendador de tarefas).
/// </remarks>
public sealed class RemovedorResiduos : IRemovedorResiduos
{
    private readonly IRegistroEscrita _registro;
    private readonly ProtecaoCaminhos _protecao;
    private readonly ILogger<RemovedorResiduos> _log;

    public RemovedorResiduos(IRegistroEscrita registro, ProtecaoCaminhos protecao, ILogger<RemovedorResiduos> log)
    {
        _registro = registro;
        _protecao = protecao;
        _log = log;
    }

    public bool Suporta(TipoResiduo tipo)
        => tipo is TipoResiduo.Arquivo or TipoResiduo.Pasta or TipoResiduo.Atalho or TipoResiduo.ChaveRegistro or TipoResiduo.ValorRegistro;

    public Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(itens);
        return Task.Run(() => Remover(itens, cancelamento), cancelamento);
    }

    private ResultadoRemocao Remover(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento)
    {
        var removidos = 0;
        var falhas = new List<FalhaRemocao>();

        foreach (var item in itens)
        {
            cancelamento.ThrowIfCancellationRequested();

            var recusa = Validar(item);
            if (recusa is not null)
            {
                _log.LogWarning("Remoção recusada para '{Caminho}' ({Tipo}): {Motivo}", item.Caminho, item.Tipo, recusa);
                falhas.Add(new FalhaRemocao(item, recusa));
                continue;
            }

            try
            {
                RemoverItem(item);
                removidos++;
                _log.LogInformation("Removido: {Caminho} ({Tipo})", item.Caminho, item.Tipo);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Falha ao remover '{Caminho}' ({Tipo}).", item.Caminho, item.Tipo);
                falhas.Add(new FalhaRemocao(item, Explicar(ex)));
            }
        }

        return new ResultadoRemocao(removidos, falhas);
    }

    private string? Validar(ItemResidual item)
    {
        if (!item.PodeSerRemovido)
        {
            return "Item protegido do sistema: não pode ser removido.";
        }

        if (!Suporta(item.Tipo))
        {
            return $"Remoção de '{item.Tipo}' ainda não é suportada.";
        }

        if (_protecao.EhProtegido(item.Caminho))
        {
            // Mesmo com nível "Seguro", o caminho é conferido de novo: o objeto pode ter sido forjado ou adulterado.
            return "O caminho está em uma área protegida (ou é ambíguo) e não pode ser removido.";
        }

        return null;
    }

    private void RemoverItem(ItemResidual item)
    {
        switch (item.Tipo)
        {
            case TipoResiduo.Pasta:
                RemoverPasta(item.Caminho);
                break;

            case TipoResiduo.Arquivo:
            case TipoResiduo.Atalho:
                RemoverArquivo(item.Caminho);
                break;

            case TipoResiduo.ChaveRegistro:
                // ExcluirChaveComSubchaves não falha se a chave não existir (idempotente).
                _registro.ExcluirChaveComSubchaves(item.Caminho);
                break;

            case TipoResiduo.ValorRegistro:
                var (chave, nome) = ServicoBackup.SepararValor(item.Caminho);
                if (nome.Length == 0)
                {
                    throw new InvalidOperationException("O caminho do valor não informa o nome do valor.");
                }

                _registro.ExcluirValor(chave, nome);
                break;
        }
    }

    private static void RemoverArquivo(string caminho)
    {
        if (Directory.Exists(caminho))
        {
            throw new IOException("O item é uma pasta, mas foi informado como arquivo.");
        }

        if (!File.Exists(caminho))
        {
            return; // já não existe
        }

        // Arquivos somente leitura não podem ser apagados no Windows até o atributo ser removido.
        File.SetAttributes(caminho, FileAttributes.Normal);
        File.Delete(caminho);
    }

    private static void RemoverPasta(string caminho)
    {
        if (File.Exists(caminho))
        {
            throw new IOException("O item é um arquivo, mas foi informado como pasta.");
        }

        if (!Directory.Exists(caminho))
        {
            return; // já não existe
        }

        var info = new DirectoryInfo(caminho);

        // Se a própria pasta é um link/junção, removemos SÓ o link; nunca o conteúdo para onde ele aponta.
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            info.Delete(recursive: false);
            return;
        }

        try
        {
            info.Delete(recursive: true);
        }
        catch (UnauthorizedAccessException)
        {
            // Causa mais comum: arquivos somente leitura dentro da pasta. Limpamos os atributos e tentamos UMA vez mais.
            LimparAtributosSomenteLeitura(info);
            info.Delete(recursive: true);
        }
    }

    private static void LimparAtributosSomenteLeitura(DirectoryInfo pasta)
    {
        foreach (var arquivo in pasta.EnumerateFiles())
        {
            if (!arquivo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                arquivo.Attributes = FileAttributes.Normal;
            }
        }

        foreach (var sub in pasta.EnumerateDirectories())
        {
            if (!sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                LimparAtributosSomenteLeitura(sub);
            }
        }
    }

    private static string Explicar(Exception ex)
        => ex switch
        {
            UnauthorizedAccessException => "Sem permissão. Execute como administrador ou verifique se o item está protegido.",
            SecurityException => "Sem permissão de segurança para alterar este item.",
            IOException => $"O item está em uso ou não pôde ser removido: {ex.Message}",
            _ => ex.Message,
        };
}
