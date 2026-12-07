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
public class RemovedorResiduos : IRemovedorResiduos
{
    private readonly IRegistroEscrita _registro;
    private readonly ProtecaoCaminhos _protecao;
    private readonly ILogger<RemovedorResiduos> _log;
    private readonly IGerenciadorSistema? _sistema;
    private readonly OpcoesSistema _opcoesSistema;
    private readonly IAgendadorRemocaoNoReinicio? _agendador;

    /// <param name="agendador">Para arquivos em uso: agenda a remoção para o próximo reinício. Sem ele, arquivo em uso é só uma falha.</param>
    /// <param name="sistema">Sem ele, serviços e tarefas NÃO são suportados (e o orquestrador os recusa antes do backup).</param>
    public RemovedorResiduos(
        IRegistroEscrita registro,
        ProtecaoCaminhos protecao,
        ILogger<RemovedorResiduos> log,
        IGerenciadorSistema? sistema = null,
        OpcoesSistema? opcoesSistema = null,
        IAgendadorRemocaoNoReinicio? agendador = null)
    {
        _agendador = agendador;
        _sistema = sistema;
        _opcoesSistema = opcoesSistema ?? new OpcoesSistema();
        _registro = registro;
        _protecao = protecao;
        _log = log;
    }

    public bool Suporta(TipoResiduo tipo)
        => tipo is TipoResiduo.Arquivo or TipoResiduo.Pasta or TipoResiduo.Atalho or TipoResiduo.ChaveRegistro or TipoResiduo.ValorRegistro
           || (_sistema is not null && tipo is TipoResiduo.Servico or TipoResiduo.TarefaAgendada);

    public Task<ResultadoRemocao> RemoverAsync(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        ArgumentNullException.ThrowIfNull(itens);
        return Task.Run(() => Remover(itens, cancelamento, progresso), cancelamento);
    }

    private ResultadoRemocao Remover(IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento, IProgress<ProgressoItem>? progresso)
    {
        var removidos = 0;
        var agendados = 0;
        var indice = 0;
        var falhas = new List<FalhaRemocao>();

        void Informar(ItemResidual item, EstadoItem estado, string? erro = null)
            => progresso?.Report(new ProgressoItem(FaseLimpeza.Remocao, indice, itens.Count, item.Tipo, item.Caminho, estado, erro));

        foreach (var item in itens)
        {
            cancelamento.ThrowIfCancellationRequested();
            indice++;
            Informar(item, EstadoItem.Iniciado);

            var recusa = Validar(item);
            if (recusa is not null)
            {
                _log.LogWarning("Remoção recusada para '{Caminho}' ({Tipo}): {Motivo}", item.Caminho, item.Tipo, recusa);
                falhas.Add(new FalhaRemocao(item, recusa));
                Informar(item, EstadoItem.Falhou, recusa);
                continue;
            }

            try
            {
                if (RemoverItem(item) == SituacaoRemocao.AgendadoNoReinicio)
                {
                    agendados++;
                    _log.LogWarning("Em uso: {Caminho} ({Tipo}) será removido no próximo reinício.", item.Caminho, item.Tipo);
                    Informar(item, EstadoItem.AgendadoNoReinicio);
                }
                else
                {
                    removidos++;
                    _log.LogInformation("Removido: {Caminho} ({Tipo})", item.Caminho, item.Tipo);
                    Informar(item, EstadoItem.Concluido);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Falha ao remover '{Caminho}' ({Tipo}).", item.Caminho, item.Tipo);
                var erro = Explicar(ex);
                falhas.Add(new FalhaRemocao(item, erro));
                Informar(item, EstadoItem.Falhou, erro);
            }
        }

        return new ResultadoRemocao(removidos, falhas, agendados);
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

        // Serviço e tarefa não têm caminho de arquivo (são um nome de serviço / "\Pasta\Tarefa"): têm regras próprias.
        if (item.Tipo == TipoResiduo.Servico)
        {
            return ValidarServico(item.Caminho);
        }

        if (item.Tipo == TipoResiduo.TarefaAgendada)
        {
            return ValidarTarefa(item.Caminho);
        }

        if (_protecao.EhProtegido(item.Caminho))
        {
            // Mesmo com nível "Seguro", o caminho é conferido de novo: o objeto pode ter sido forjado ou adulterado.
            return "O caminho está em uma área protegida (ou é ambíguo) e não pode ser removido.";
        }

        return null;
    }

    private string? ValidarServico(string nome)
    {
        if (!ValidadorSistema.NomeServicoValido(nome))
        {
            return "Nome de serviço inválido.";
        }

        // Decidimos pelo que está NO REGISTRO (tipo e executável), não pelo nome informado.
        var valores = _registro.LerValores($@"{_opcoesSistema.ChaveServicos}\{nome}");
        long? tipo = valores.FirstOrDefault(v => v.Nome.Equals("Type", StringComparison.OrdinalIgnoreCase))?.Numero;
        var imagePath = valores.FirstOrDefault(v => v.Nome.Equals("ImagePath", StringComparison.OrdinalIgnoreCase))?.Texto;

        return ValidadorSistema.MotivoRecusaServico(tipo, imagePath, _protecao);
    }

    private string? ValidarTarefa(string caminho)
    {
        if (!ValidadorSistema.CaminhoTarefaValido(caminho))
        {
            return "Caminho de tarefa inválido.";
        }

        if (ValidadorSistema.TarefaDoSistema(caminho))
        {
            return "Tarefa interna do Windows (\\Microsoft\\Windows); não é removida.";
        }

        return ServicoBackup.ResolverTarefaLocal(caminho, _opcoesSistema) is null
            ? "O caminho da tarefa sai da pasta de tarefas do sistema."
            : null;
    }

    private SituacaoRemocao RemoverItem(ItemResidual item)
    {
        switch (item.Tipo)
        {
            case TipoResiduo.Servico:
                RemoverServico(item.Caminho);
                break;

            case TipoResiduo.TarefaAgendada:
                RemoverTarefa(item.Caminho);
                break;

            case TipoResiduo.Pasta:
                return RemoverPasta(item.Caminho);

            case TipoResiduo.Arquivo:
            case TipoResiduo.Atalho:
                return RemoverArquivo(item.Caminho);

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

        return SituacaoRemocao.Removido;
    }

    private void RemoverServico(string nome)
    {
        // Idempotente e sem chamar o sistema à toa: se a chave já não existe, não há o que excluir.
        if (!_registro.Existe($@"{_opcoesSistema.ChaveServicos}\{nome}"))
        {
            return;
        }

        // Já estamos numa thread de trabalho (Task.Run em RemoverAsync); bloquear aqui não trava a interface.
        _sistema!.ExcluirServicoAsync(nome).GetAwaiter().GetResult();
    }

    private void RemoverTarefa(string caminho)
    {
        var local = ServicoBackup.ResolverTarefaLocal(caminho, _opcoesSistema)!;

        if (File.Exists(local))
        {
            _sistema!.ExcluirTarefaAsync(caminho).GetAwaiter().GetResult();
            return;
        }

        if (!Directory.Exists(local))
        {
            return; // já não existe
        }

        // Pasta de tarefas: o agendador exclui tarefa por tarefa. Tentamos todas e reportamos as que falharam.
        var erros = new List<string>();
        foreach (var arquivo in new DirectoryInfo(local).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (arquivo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            var nome = caminho + "\\" + Path.GetRelativePath(local, arquivo.FullName).Replace(Path.DirectorySeparatorChar, '\\');
            try
            {
                _sistema!.ExcluirTarefaAsync(nome).GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                erros.Add($"{nome}: {ex.Message}");
            }
        }

        if (erros.Count > 0)
        {
            throw new IOException("Algumas tarefas não puderam ser excluídas: " + string.Join("; ", erros));
        }
    }

    private enum SituacaoRemocao
    {
        Removido,
        AgendadoNoReinicio,
    }

    /// <summary>Apaga UM arquivo. Separado e sobrescrevível para os testes simularem arquivo em uso.</summary>
    internal virtual void ApagarArquivo(string caminho)
    {
        // Arquivos somente leitura não podem ser apagados no Windows até o atributo ser removido.
        File.SetAttributes(caminho, FileAttributes.Normal);
        File.Delete(caminho);
    }

    /// <summary>
    /// Falhas típicas de "em uso": violação de compartilhamento (códigos 32/33) e acesso negado (programa em execução
    /// não pode ser apagado — o Windows responde "acesso negado", não "em uso").
    /// </summary>
    private static bool PareceEmUso(Exception ex)
        => ex is UnauthorizedAccessException || (ex is IOException io && ((io.HResult & 0xFFFF) is 32 or 33));

    /// <summary>Agenda a remoção para o reinício; se não der (sem agendador, sem administrador), a falha original continua valendo.</summary>
    private void AgendarOuFalhar(string caminho, Exception falhaOriginal)
    {
        if (_agendador is null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(falhaOriginal).Throw();
        }

        try
        {
            _agendador!.Agendar(caminho);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new IOException($"O item está em uso e não foi possível agendar a remoção para o reinício ({ex.Message}).", falhaOriginal);
        }
    }

    private SituacaoRemocao RemoverArquivo(string caminho)
    {
        if (Directory.Exists(caminho))
        {
            throw new IOException("O item é uma pasta, mas foi informado como arquivo.");
        }

        if (!File.Exists(caminho))
        {
            return SituacaoRemocao.Removido; // já não existe
        }

        try
        {
            ApagarArquivo(caminho);
            return SituacaoRemocao.Removido;
        }
        catch (Exception ex) when (PareceEmUso(ex))
        {
            AgendarOuFalhar(caminho, ex);
            return SituacaoRemocao.AgendadoNoReinicio;
        }
    }

    private SituacaoRemocao RemoverPasta(string caminho)
    {
        if (File.Exists(caminho))
        {
            throw new IOException("O item é um arquivo, mas foi informado como pasta.");
        }

        if (!Directory.Exists(caminho))
        {
            return SituacaoRemocao.Removido; // já não existe
        }

        var info = new DirectoryInfo(caminho);

        // Se a própria pasta é um link/junção, removemos SÓ o link; nunca o conteúdo para onde ele aponta.
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            info.Delete(recursive: false);
            return SituacaoRemocao.Removido;
        }

        // Caminho rápido: apaga tudo de uma vez. Se algo estiver em uso, cai na remoção arquivo a arquivo (abaixo).
        try
        {
            ApagarPastaDeUmaVez(info);
            return SituacaoRemocao.Removido;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            LimparAtributosSomenteLeitura(info);
        }

        // Remoção arquivo a arquivo: o que der, apaga agora; o que estiver em uso, agenda. Pastas que não esvaziaram
        // são agendadas DEPOIS dos arquivos (o Windows executa na ordem; pasta só some se já estiver vazia).
        var agendouAlgo = false;
        ApagarArvore(info, ref agendouAlgo);
        return agendouAlgo ? SituacaoRemocao.AgendadoNoReinicio : SituacaoRemocao.Removido;
    }

    /// <summary>Apaga a pasta inteira de uma vez. Separado para os testes poderem simular "algo dentro está em uso".</summary>
    internal virtual void ApagarPastaDeUmaVez(DirectoryInfo pasta) => pasta.Delete(recursive: true);

    private void ApagarArvore(DirectoryInfo pasta, ref bool agendouAlgo)
    {
        foreach (var arquivo in pasta.EnumerateFiles())
        {
            try
            {
                if (arquivo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    arquivo.Delete();   // link de arquivo: remove só o link
                }
                else
                {
                    ApagarArquivo(arquivo.FullName);
                }
            }
            catch (Exception ex) when (PareceEmUso(ex))
            {
                AgendarOuFalhar(arquivo.FullName, ex);
                agendouAlgo = true;
            }
        }

        foreach (var sub in pasta.EnumerateDirectories())
        {
            if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                sub.Delete(recursive: false);   // junção/link: nunca entra nele
            }
            else
            {
                ApagarArvore(sub, ref agendouAlgo);
            }
        }

        try
        {
            pasta.Delete(recursive: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Só faz sentido agendar a pasta se ela está cheia por causa de itens JÁ agendados; senão é falha de verdade.
            if (!agendouAlgo)
            {
                throw;
            }

            AgendarOuFalhar(pasta.FullName, ex);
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
