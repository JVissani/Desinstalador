using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>
/// Backup e restauração de arquivos, pastas e registro. Cada ponto de restauração é uma pasta autossuficiente:
/// <c>manifesto.json</c> (índice) + <c>dados\</c> (cópias dos arquivos).
/// </summary>
/// <remarks>
/// Regras de segurança:
///  - TUDO ou NADA: se qualquer item não puder ser salvo, a exceção sobe, o backup parcial é apagado e a limpeza não começa.
///  - O manifesto é gravado por último e de forma atômica; uma pasta sem manifesto é um backup incompleto e nunca é usada.
///  - Cada arquivo tem SHA-256; na restauração, cópia corrompida é recusada em vez de devolvida ao sistema.
///  - Links simbólicos/junções não são seguidos (poderiam levar o backup para fora da pasta ou formar laços).
/// Limitação conhecida: permissões (ACL) e fluxos alternativos NTFS não são preservados; ver docs/ARQUITETURA.md.
/// </remarks>
public sealed class ServicoBackup : IServicoBackup
{
    private const string NomeManifesto = "manifesto.json";
    private const string PastaDados = "dados";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly OpcoesBackup _opcoes;
    private readonly IRegistroEscrita _registro;
    private readonly ILogger<ServicoBackup> _log;
    private readonly IGerenciadorSistema? _sistema;
    private readonly OpcoesSistema _opcoesSistema;
    private readonly IAgendadorRemocaoNoReinicio? _agendador;

    /// <param name="sistema">
    /// Necessário só para RESTAURAR tarefas agendadas (recriá-las via schtasks). Sem ele, o backup de tarefas
    /// não é oferecido — melhor recusar do que salvar algo que não saberíamos devolver.
    /// </param>
    public ServicoBackup(
        OpcoesBackup opcoes,
        IRegistroEscrita registro,
        ILogger<ServicoBackup> log,
        IGerenciadorSistema? sistema = null,
        OpcoesSistema? opcoesSistema = null,
        IAgendadorRemocaoNoReinicio? agendador = null)
    {
        _agendador = agendador;
        _sistema = sistema;
        _opcoesSistema = opcoesSistema ?? new OpcoesSistema();
        _opcoes = opcoes;
        _registro = registro;
        _log = log;
    }

    public Task<PontoRestauracao> CriarAsync(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento = default, IProgress<ProgressoItem>? progresso = null)
    {
        ArgumentNullException.ThrowIfNull(itens);
        return Task.Run(() => Criar(descricao, itens, cancelamento, progresso), cancelamento);
    }

    public Task<ResultadoRestauracao> RestaurarAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(ponto);
        return Task.Run(() => Restaurar(ponto, cancelamento), cancelamento);
    }

    public Task<IReadOnlyList<PontoRestauracao>> ListarAsync(CancellationToken cancelamento = default)
        => Task.Run(() => Listar(cancelamento), cancelamento);

    public Task ExcluirAsync(PontoRestauracao ponto, CancellationToken cancelamento = default)
    {
        ArgumentNullException.ThrowIfNull(ponto);
        return Task.Run(() => Excluir(ponto), cancelamento);
    }

    /// <summary>
    /// Só apaga o que este serviço criou: a pasta é RECALCULADA a partir do Id (nunca usamos o caminho do objeto recebido,
    /// que poderia apontar para qualquer lugar) e precisa ser uma subpasta direta da raiz de backups.
    /// </summary>
    private void Excluir(PontoRestauracao ponto)
    {
        var pasta = Path.Combine(_opcoes.PastaRaiz, ponto.Id.ToString("N"));
        if (!Directory.Exists(pasta))
        {
            return; // já não existe: idempotente
        }

        // Se a pasta do backup for um link, removemos só o link: nunca o conteúdo para onde ele aponta.
        var info = new DirectoryInfo(pasta);
        if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            info.Delete(recursive: false);
        }
        else
        {
            // Atributo somente leitura impediria a exclusão de cópias de arquivos que eram somente leitura.
            foreach (var arquivo in info.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                if (arquivo.Attributes.HasFlag(FileAttributes.ReadOnly))
                {
                    arquivo.Attributes = FileAttributes.Normal;
                }
            }

            info.Delete(recursive: true);
        }

        _log.LogInformation("Ponto de restauração {Id} excluído.", ponto.Id);
    }

    private IReadOnlyList<PontoRestauracao> Listar(CancellationToken cancelamento)
    {
        var pontos = new List<PontoRestauracao>();
        if (!Directory.Exists(_opcoes.PastaRaiz))
        {
            return pontos;
        }

        foreach (var pasta in Directory.EnumerateDirectories(_opcoes.PastaRaiz))
        {
            cancelamento.ThrowIfCancellationRequested();

            // Só o manifesto (escrito por último, atomicamente) prova que o backup está completo.
            // Pasta sem manifesto = backup interrompido: ignoramos em vez de oferecer algo que não restaura.
            var manifesto = Path.Combine(pasta, NomeManifesto);
            if (!File.Exists(manifesto))
            {
                continue;
            }

            try
            {
                var m = JsonSerializer.Deserialize<ManifestoBackup>(File.ReadAllText(manifesto), Json);
                if (m is not null)
                {
                    pontos.Add(new PontoRestauracao(m.Id, m.CriadoEm, m.Descricao, pasta));
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _log.LogWarning(ex, "Backup ilegível ignorado: {Pasta}.", pasta);
            }
        }

        return pontos.OrderByDescending(p => p.CriadoEm).ToList();
    }

    // =====================================================================================================
    // CRIAR
    // =====================================================================================================

    private PontoRestauracao Criar(string descricao, IReadOnlyCollection<ItemResidual> itens, CancellationToken cancelamento, IProgress<ProgressoItem>? progresso)
    {
        var id = Guid.NewGuid();
        var pasta = Path.Combine(_opcoes.PastaRaiz, id.ToString("N"));
        var manifesto = new ManifestoBackup { Id = id, CriadoEm = DateTimeOffset.UtcNow, Descricao = descricao };
        long bytesTotal = 0;

        try
        {
            Directory.CreateDirectory(Path.Combine(pasta, PastaDados));

            var indice = 0;
            foreach (var item in itens)
            {
                cancelamento.ThrowIfCancellationRequested();
                progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, indice + 1, itens.Count, item.Tipo, item.Caminho, EstadoItem.Iniciado));

                try
                {
                    manifesto.Entradas.Add(SalvarItem(item, indice, pasta, ref bytesTotal));
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Dizemos EXATAMENTE qual item impediu o backup (e a tela marca este item como falho).
                    var erro = ex is FalhaBackupException ? ex.Message : $"Falha ao salvar '{item.Caminho}' ({item.Tipo}): {ex.Message}";
                    progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, indice + 1, itens.Count, item.Tipo, item.Caminho, EstadoItem.Falhou, erro));
                    throw ex is FalhaBackupException ? ex : new FalhaBackupException(erro, ex);
                }

                progresso?.Report(new ProgressoItem(FaseLimpeza.Backup, indice + 1, itens.Count, item.Tipo, item.Caminho, EstadoItem.Concluido));
                indice++;
            }

            // Manifesto por último e de forma atômica (arquivo temporário + renomear).
            var destino = Path.Combine(pasta, NomeManifesto);
            var temporario = destino + ".tmp";
            File.WriteAllText(temporario, JsonSerializer.Serialize(manifesto, Json));
            File.Move(temporario, destino, overwrite: true);

            _log.LogInformation("Backup {Id} criado: {Itens} item(ns), {Bytes} byte(s) em {Pasta}.", id, manifesto.Entradas.Count, bytesTotal, pasta);
            return new PontoRestauracao(id, manifesto.CriadoEm, descricao, pasta);
        }
        catch (Exception ex)
        {
            // Backup parcial é perigoso (parece válido, mas não é): apagamos tudo.
            ApagarPastaSilenciosamente(pasta);
            if (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Falha ao criar o backup {Id}.", id);
            }

            throw;
        }
    }

    private EntradaBackup SalvarItem(ItemResidual item, int indice, string pastaBackup, ref long bytesTotal)
    {
        var entrada = new EntradaBackup { Indice = indice, Tipo = item.Tipo, CaminhoOriginal = item.Caminho };
        var dados = Path.Combine(pastaBackup, PastaDados, indice.ToString());

        switch (item.Tipo)
        {
            case TipoResiduo.Arquivo:
            case TipoResiduo.Atalho:
                if (File.Exists(item.Caminho))
                {
                    entrada.Existia = true;
                    entrada.Arquivos.Add(CopiarArquivo(item.Caminho, Path.Combine(dados, Path.GetFileName(item.Caminho)), Path.GetFileName(item.Caminho), ref bytesTotal));
                }

                break;

            case TipoResiduo.Pasta:
                if (Directory.Exists(item.Caminho))
                {
                    entrada.Existia = true;
                    SalvarPasta(item.Caminho, dados, entrada, ref bytesTotal);
                }

                break;

            case TipoResiduo.ChaveRegistro:
                if (_registro.Existe(item.Caminho))
                {
                    entrada.Existia = true;
                    var contador = 0;
                    entrada.Chave = ExportarChave(item.Caminho, UltimoTrecho(item.Caminho), nivel: 0, ref contador);
                }

                break;

            case TipoResiduo.ValorRegistro:
                var (chave, nome) = SepararValor(item.Caminho);
                var valor = _registro.LerValores(chave).FirstOrDefault(v => string.Equals(v.Nome, nome, StringComparison.OrdinalIgnoreCase));
                if (valor is not null)
                {
                    entrada.Existia = true;
                    entrada.Valor = valor;
                }

                break;

            case TipoResiduo.Servico:
                SalvarServico(item, entrada);
                break;

            case TipoResiduo.TarefaAgendada:
                if (_sistema is null)
                {
                    throw new NotSupportedException("Backup de tarefas agendadas exige o gerenciador do sistema (não configurado).");
                }

                SalvarTarefa(item, entrada, dados, ref bytesTotal);
                break;

            default:
                throw new NotSupportedException($"Backup de '{item.Tipo}' ainda não é suportado.");
        }

        return entrada;
    }

    /// <summary>
    /// Serviço = toda a chave dele em HKLM\SYSTEM\...\Services (ImagePath, Start, dependências, parâmetros...).
    /// É isso que o Windows lê para recriar o serviço; por isso o backup é a exportação completa da chave.
    /// Nome inválido NÃO é erro de backup: não salvamos nada e o removedor recusa o mesmo nome (mesma regra).
    /// </summary>
    private void SalvarServico(ItemResidual item, EntradaBackup entrada)
    {
        if (!ValidadorSistema.NomeServicoValido(item.Caminho))
        {
            return;
        }

        var chave = $@"{_opcoesSistema.ChaveServicos}\{item.Caminho}";
        if (_registro.Existe(chave))
        {
            entrada.Existia = true;
            var contador = 0;
            entrada.Chave = ExportarChave(chave, item.Caminho, nivel: 0, ref contador);
        }
    }

    /// <summary>
    /// Tarefa = o XML dela (pasta "System32\Tasks"). Se o item for uma PASTA de tarefas, salvamos cada XML dentro dela.
    /// O caminho é resolvido e conferido para nunca sair da pasta de tarefas (defesa contra "..").
    /// </summary>
    private void SalvarTarefa(ItemResidual item, EntradaBackup entrada, string dados, ref long bytesTotal)
    {
        var local = ResolverTarefaLocal(item.Caminho, _opcoesSistema);
        if (local is null)
        {
            return;
        }

        if (File.Exists(local))
        {
            entrada.Existia = true;
            var nome = Path.GetFileName(local);
            entrada.Arquivos.Add(CopiarArquivo(local, Path.Combine(dados, nome), nome, ref bytesTotal));
        }
        else if (Directory.Exists(local))
        {
            entrada.Existia = true;
            entrada.EhPastaDeTarefas = true;

            var arquivos = new List<(FileInfo, string)>();
            ColetarArvore(new DirectoryInfo(local), string.Empty, arquivos, new List<string>());
            foreach (var (arquivo, relativo) in arquivos)
            {
                entrada.Arquivos.Add(CopiarArquivo(arquivo.FullName, Path.Combine(dados, relativo.Replace('/', Path.DirectorySeparatorChar)), relativo, ref bytesTotal));
            }
        }
    }

    /// <summary>Caminho local do XML/pasta da tarefa, ou null se o caminho é inválido, do sistema ou escapa da pasta de tarefas.</summary>
    internal static string? ResolverTarefaLocal(string caminhoTarefa, OpcoesSistema? opcoes = null)
    {
        var pasta = (opcoes ?? new OpcoesSistema()).PastaTarefas;
        if (pasta is null || !ValidadorSistema.CaminhoTarefaValido(caminhoTarefa))
        {
            return null;
        }

        var raiz = Path.GetFullPath(pasta);
        var local = Path.GetFullPath(Path.Combine(raiz, caminhoTarefa.TrimStart('\\').Replace('\\', Path.DirectorySeparatorChar)));
        return local.StartsWith(raiz.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? local
            : null;
    }

    private void SalvarPasta(string origem, string destino, EntradaBackup entrada, ref long bytesTotal)
    {
        var arquivos = new List<(FileInfo Arquivo, string Relativo)>();
        var diretorios = new List<string>();
        ColetarArvore(new DirectoryInfo(origem), string.Empty, arquivos, diretorios);

        // Conferimos o tamanho ANTES de copiar: falhar cedo evita encher o disco para depois recusar.
        var tamanho = arquivos.Sum(a => a.Arquivo.Length);
        if (bytesTotal + tamanho > _opcoes.LimiteBytes)
        {
            throw new FalhaBackupException(
                $"O backup excede o limite de {_opcoes.LimiteBytes / (1024 * 1024)} MiB (esta pasta tem {tamanho / (1024 * 1024)} MiB). Nada será removido.");
        }

        Directory.CreateDirectory(destino);
        entrada.Diretorios.AddRange(diretorios);

        foreach (var (arquivo, relativo) in arquivos)
        {
            var copia = Path.Combine(destino, relativo.Replace('/', Path.DirectorySeparatorChar));
            entrada.Arquivos.Add(CopiarArquivo(arquivo.FullName, copia, relativo, ref bytesTotal));
        }
    }

    /// <summary>Percorre a árvore sem seguir links simbólicos, anotando arquivos e subpastas (inclusive vazias).</summary>
    private static void ColetarArvore(DirectoryInfo pasta, string prefixo, List<(FileInfo, string)> arquivos, List<string> diretorios)
    {
        foreach (var arquivo in pasta.EnumerateFiles())
        {
            if (!arquivo.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                arquivos.Add((arquivo, prefixo + arquivo.Name));
            }
        }

        foreach (var sub in pasta.EnumerateDirectories())
        {
            if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                continue;
            }

            var relativo = prefixo + sub.Name;
            diretorios.Add(relativo);
            ColetarArvore(sub, relativo + "/", arquivos, diretorios);
        }
    }

    private ArquivoSalvo CopiarArquivo(string origem, string destino, string relativo, ref long bytesTotal)
    {
        var tamanho = new FileInfo(origem).Length;
        if (bytesTotal + tamanho > _opcoes.LimiteBytes)
        {
            throw new FalhaBackupException($"O backup excede o limite de {_opcoes.LimiteBytes / (1024 * 1024)} MiB. Nada será removido.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.Copy(origem, destino, overwrite: false);
        bytesTotal += tamanho;

        // O hash é calculado sobre a CÓPIA (o que realmente está guardado), não sobre a origem.
        return new ArquivoSalvo { Relativo = relativo, Tamanho = tamanho, Sha256 = Hash(destino) };
    }

    private ChaveSalva ExportarChave(string caminho, string nome, int nivel, ref int contador)
    {
        if (nivel > _opcoes.ProfundidadeMaximaRegistro)
        {
            throw new FalhaBackupException($"A chave '{caminho}' é funda demais para o backup (mais de {_opcoes.ProfundidadeMaximaRegistro} níveis).");
        }

        if (++contador > _opcoes.LimiteChavesRegistro)
        {
            throw new FalhaBackupException($"A árvore do registro tem mais de {_opcoes.LimiteChavesRegistro} chaves; backup recusado.");
        }

        var chave = new ChaveSalva { Nome = nome };
        chave.Valores.AddRange(_registro.LerValores(caminho));

        foreach (var sub in _registro.ListarSubchaves(caminho))
        {
            chave.Subchaves.Add(ExportarChave($@"{caminho}\{sub}", sub, nivel + 1, ref contador));
        }

        return chave;
    }

    // =====================================================================================================
    // RESTAURAR
    // =====================================================================================================

    private ResultadoRestauracao Restaurar(PontoRestauracao ponto, CancellationToken cancelamento)
    {
        var caminhoManifesto = Path.Combine(ponto.CaminhoArquivoBackup, NomeManifesto);
        if (!File.Exists(caminhoManifesto))
        {
            return new ResultadoRestauracao(0, new[] { $"Backup incompleto ou inexistente: '{caminhoManifesto}' não foi encontrado." });
        }

        ManifestoBackup manifesto;
        try
        {
            manifesto = JsonSerializer.Deserialize<ManifestoBackup>(File.ReadAllText(caminhoManifesto), Json)
                        ?? throw new JsonException("manifesto vazio");
        }
        catch (JsonException ex)
        {
            return new ResultadoRestauracao(0, new[] { $"Manifesto do backup ilegível: {ex.Message}" });
        }

        var restaurados = 0;
        var falhas = new List<string>();

        foreach (var entrada in manifesto.Entradas)
        {
            cancelamento.ThrowIfCancellationRequested();

            try
            {
                RestaurarEntrada(entrada, ponto.CaminhoArquivoBackup);
                restaurados++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Uma entrada com problema não impede a restauração das demais; registramos qual falhou.
                _log.LogError(ex, "Falha ao restaurar '{Caminho}' ({Tipo}) do backup {Id}.", entrada.CaminhoOriginal, entrada.Tipo, manifesto.Id);
                falhas.Add($"{entrada.CaminhoOriginal} ({entrada.Tipo}): {ex.Message}");
            }
        }

        return new ResultadoRestauracao(restaurados, falhas);
    }

    private void RestaurarEntrada(EntradaBackup entrada, string pastaBackup)
    {
        if (!entrada.Existia)
        {
            return; // o item já não existia quando o backup foi feito: nada a devolver
        }

        var dados = Path.Combine(pastaBackup, PastaDados, entrada.Indice.ToString());

        switch (entrada.Tipo)
        {
            case TipoResiduo.Arquivo:
            case TipoResiduo.Atalho:
                foreach (var arquivo in entrada.Arquivos)
                {
                    RestaurarArquivo(Path.Combine(dados, arquivo.Relativo), entrada.CaminhoOriginal, arquivo);
                }

                CancelarRemocaoAgendada(entrada.CaminhoOriginal);
                break;

            case TipoResiduo.Pasta:
                Directory.CreateDirectory(entrada.CaminhoOriginal);
                foreach (var diretorio in entrada.Diretorios)
                {
                    Directory.CreateDirectory(Path.Combine(entrada.CaminhoOriginal, diretorio.Replace('/', Path.DirectorySeparatorChar)));
                }

                foreach (var arquivo in entrada.Arquivos)
                {
                    var relativo = arquivo.Relativo.Replace('/', Path.DirectorySeparatorChar);
                    RestaurarArquivo(Path.Combine(dados, relativo), Path.Combine(entrada.CaminhoOriginal, relativo), arquivo);
                }

                CancelarRemocaoAgendada(entrada.CaminhoOriginal);
                break;

            case TipoResiduo.ChaveRegistro:
                RestaurarChave(entrada.CaminhoOriginal, entrada.Chave ?? throw new InvalidDataException("Backup sem dados de registro."));
                break;

            case TipoResiduo.ValorRegistro:
                var (chave, _) = SepararValor(entrada.CaminhoOriginal);
                _registro.CriarChave(chave);
                _registro.DefinirValor(chave, entrada.Valor ?? throw new InvalidDataException("Backup sem o valor de registro."));
                break;

            case TipoResiduo.Servico:
                if (!ValidadorSistema.NomeServicoValido(entrada.CaminhoOriginal))
                {
                    throw new InvalidDataException("Nome de serviço inválido no backup.");
                }

                RestaurarChave($@"{_opcoesSistema.ChaveServicos}\{entrada.CaminhoOriginal}", entrada.Chave ?? throw new InvalidDataException("Backup sem dados do serviço."));

                // O Gerenciador de Serviços só relê o registro na inicialização; sem isso o serviço volta "no papel", mas não aparece ainda.
                _log.LogWarning("Serviço '{Servico}' restaurado no registro; reinicie o Windows para ele voltar a existir.", entrada.CaminhoOriginal);
                break;

            case TipoResiduo.TarefaAgendada:
                RestaurarTarefas(entrada, dados);
                break;

            default:
                throw new NotSupportedException($"Restauração de '{entrada.Tipo}' não é suportada.");
        }
    }

    /// <summary>
    /// Se o item tinha sido agendado para remoção no reinício (estava em uso), desfaz o agendamento — senão o Windows
    /// apagaria de novo, no próximo boot, o que acabamos de restaurar. Falha aqui é falha de restauração (avisa o usuário).
    /// </summary>
    private void CancelarRemocaoAgendada(string caminho)
    {
        if (_agendador is null)
        {
            return;
        }

        try
        {
            var n = _agendador.CancelarSob(caminho);
            if (n > 0)
            {
                _log.LogInformation("{Qtd} remoção(ões) agendada(s) para o reinício foram canceladas em '{Caminho}'.", n, caminho);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new IOException($"Os arquivos foram restaurados, mas não foi possível cancelar a remoção agendada para o reinício; eles podem ser apagados no próximo boot ({ex.Message}).", ex);
        }
    }

    private void RestaurarTarefas(EntradaBackup entrada, string dados)
    {
        var sistema = _sistema ?? throw new NotSupportedException("Restauração de tarefas exige o gerenciador do sistema (não configurado).");

        foreach (var arquivo in entrada.Arquivos)
        {
            var relativo = arquivo.Relativo.Replace('/', Path.DirectorySeparatorChar);
            var copia = Path.Combine(dados, relativo);
            var nomeTarefa = entrada.EhPastaDeTarefas
                ? entrada.CaminhoOriginal + "\\" + arquivo.Relativo.Replace('/', '\\')
                : entrada.CaminhoOriginal;

            if (!ValidadorSistema.CaminhoTarefaValido(nomeTarefa))
            {
                throw new InvalidDataException($"Nome de tarefa inválido no backup: '{nomeTarefa}'.");
            }

            // Mesmo cuidado dos arquivos: só recria a tarefa se o XML guardado continua idêntico ao original.
            if (!File.Exists(copia) || !string.Equals(Hash(copia), arquivo.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"O XML da tarefa '{nomeTarefa}' está ausente ou corrompido no backup; não foi restaurado.");
            }

            // Já estamos numa thread de trabalho (Task.Run em RestaurarAsync); bloquear aqui não trava a interface.
            sistema.CriarTarefaDeXmlAsync(nomeTarefa, copia).GetAwaiter().GetResult();
        }
    }

    private static void RestaurarArquivo(string copia, string destino, ArquivoSalvo esperado)
    {
        if (!File.Exists(copia))
        {
            throw new FileNotFoundException($"A cópia '{esperado.Relativo}' não está mais no backup.");
        }

        // Verificamos ANTES de devolver: um arquivo corrompido não pode voltar ao sistema como se fosse o original.
        if (!string.Equals(Hash(copia), esperado.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"A cópia '{esperado.Relativo}' está corrompida (o SHA-256 não confere); não foi restaurada.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        File.Copy(copia, destino, overwrite: true);
    }

    private void RestaurarChave(string caminho, ChaveSalva chave)
    {
        _registro.CriarChave(caminho);

        foreach (var valor in chave.Valores)
        {
            _registro.DefinirValor(caminho, valor);
        }

        foreach (var sub in chave.Subchaves)
        {
            RestaurarChave($@"{caminho}\{sub.Nome}", sub);
        }
    }

    // =====================================================================================================
    // Utilidades
    // =====================================================================================================

    private static string Hash(string arquivo)
    {
        using var fluxo = File.OpenRead(arquivo);
        return Convert.ToHexString(SHA256.HashData(fluxo));
    }

    private static string UltimoTrecho(string caminho)
        => caminho[(caminho.LastIndexOf('\\') + 1)..];

    internal static (string Chave, string Nome) SepararValor(string caminho)
    {
        var posicao = caminho.LastIndexOf('\\');
        return posicao < 0 ? (caminho, string.Empty) : (caminho[..posicao], caminho[(posicao + 1)..]);
    }

    private void ApagarPastaSilenciosamente(string pasta)
    {
        try
        {
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Não foi possível apagar o backup parcial em {Pasta}.", pasta);
        }
    }
}
