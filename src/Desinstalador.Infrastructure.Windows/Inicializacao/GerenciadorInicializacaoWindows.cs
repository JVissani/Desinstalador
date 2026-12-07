using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Inicializacao;
using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Registro;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Inicializacao;

/// <summary>
/// Lê as entradas de inicialização (chaves Run e pastas Inicializar) e liga/desliga cada uma pelo mesmo mecanismo do
/// Gerenciador de Tarefas do Windows ("StartupApproved"), em vez de apagar.
/// </summary>
/// <remarks>
/// POR QUE desativar não apaga: é reversível e não exige backup; o Windows apenas deixa de iniciar o item.
/// "StartupApproved" guarda 12 bytes por item: o primeiro é 02 (ativado) ou 03 (desativado) e o resto é a data (FILETIME).
/// Ausência do valor significa ativado.
/// SEGURANÇA: o app NUNCA confia na entrada recebida — reencontra-a na lista atual pelo Id e recalcula se é protegida.
/// </remarks>
public sealed class GerenciadorInicializacaoWindows : IGerenciadorInicializacao
{
    private const byte Ativado = 0x02;
    private const byte Desativado = 0x03;

    private readonly IRegistroEscrita _registro;
    private readonly OpcoesInicializacao _opcoes;
    private readonly ProtecaoCaminhos _protecao;
    private readonly ILogger<GerenciadorInicializacaoWindows> _log;
    private readonly Func<DateTimeOffset> _agora;

    public GerenciadorInicializacaoWindows(
        IRegistroEscrita registro,
        OpcoesInicializacao opcoes,
        ProtecaoCaminhos protecao,
        ILogger<GerenciadorInicializacaoWindows> log,
        Func<DateTimeOffset>? agora = null)
    {
        _registro = registro;
        _opcoes = opcoes;
        _protecao = protecao;
        _log = log;
        _agora = agora ?? (() => DateTimeOffset.UtcNow);
    }

    public IReadOnlyList<EntradaInicializacao> Listar()
    {
        var lista = new List<EntradaInicializacao>();

        LerRegistro(lista, _opcoes.ChaveRunUsuario, OrigemInicializacao.RegistroUsuario);
        LerRegistro(lista, _opcoes.ChaveRunMaquina, OrigemInicializacao.RegistroMaquina);
        LerRegistro(lista, _opcoes.ChaveRunMaquina32, OrigemInicializacao.RegistroMaquina32);
        LerPasta(lista, _opcoes.PastaUsuario, OrigemInicializacao.PastaUsuario);
        LerPasta(lista, _opcoes.PastaComum, OrigemInicializacao.PastaComum);

        return lista.OrderBy(e => e.Nome, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Origem).ToList();
    }

    public void DefinirHabilitada(EntradaInicializacao entrada, bool habilitada)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        // Reencontramos a entrada pela lista ATUAL: se sumiu, não há o que alterar; e "Protegida" é recalculado aqui.
        var atual = Listar().FirstOrDefault(e => string.Equals(e.Id, entrada.Id, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException($"A entrada '{entrada.Nome}' não existe mais.");

        if (atual.Protegida)
        {
            throw new InvalidOperationException($"'{atual.Nome}' aponta para uma área protegida do Windows e não pode ser alterada.");
        }

        var (chave, nome) = LocalAprovacao(atual);
        var dado = new byte[12];
        dado[0] = habilitada ? Ativado : Desativado;
        if (!habilitada)
        {
            // Mesmo formato do Gerenciador de Tarefas: o FILETIME de quando foi desativado.
            BitConverter.GetBytes(_agora().ToFileTime()).CopyTo(dado, 4);
        }

        _registro.CriarChave(chave);
        _registro.DefinirValor(chave, new ValorRegistroSalvo(nome, TipoValorRegistro.Binary, Binario: dado));
        _log.LogInformation("Inicialização: '{Nome}' ({Origem}) {Estado}.", atual.Nome, atual.Origem, habilitada ? "ativada" : "desativada");
    }

    public ItemResidual ParaItemResidual(EntradaInicializacao entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        // Recalcula a proteção sobre o comando, sem confiar no campo recebido.
        var protegida = EhProtegida(entrada.Comando);

        return protegida
            ? new ItemResidual(entrada.TipoItem, entrada.CaminhoItem, NivelSeguranca.Protegido, 0,
                new[] { "Aponta para uma área protegida do Windows: nunca será removida." }, false)
            : new ItemResidual(entrada.TipoItem, entrada.CaminhoItem, NivelSeguranca.Moderado, 50,
                new[] { "Escolhido por você na lista de inicialização." }, false);
    }

    // ------------------------------------------------------------------ leitura

    private void LerRegistro(List<EntradaInicializacao> lista, string chave, OrigemInicializacao origem)
    {
        try
        {
            if (!_registro.Existe(chave))
            {
                return;
            }

            foreach (var valor in _registro.LerValores(chave))
            {
                // O valor padrão ("") não é uma entrada de inicialização.
                if (valor.Nome.Length == 0)
                {
                    continue;
                }

                var comando = valor.Texto ?? string.Empty;
                lista.Add(Montar(origem, valor.Nome, comando, TipoResiduo.ValorRegistro, $@"{chave}\{valor.Nome}"));
            }
        }
        catch (Exception ex)
        {
            // Uma chave ilegível (sem permissão) não pode esconder as outras origens.
            _log.LogWarning(ex, "Inicialização: não foi possível ler {Chave}", chave);
        }
    }

    private void LerPasta(List<EntradaInicializacao> lista, string? pasta, OrigemInicializacao origem)
    {
        if (string.IsNullOrEmpty(pasta) || !Directory.Exists(pasta))
        {
            return;
        }

        try
        {
            foreach (var arquivo in new DirectoryInfo(pasta).EnumerateFiles())
            {
                // desktop.ini é metadado da pasta, não um programa; links nunca são seguidos.
                if (arquivo.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)
                    || arquivo.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                lista.Add(Montar(origem, arquivo.Name, arquivo.FullName, TipoResiduo.Atalho, arquivo.FullName));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _log.LogWarning(ex, "Inicialização: não foi possível ler a pasta {Pasta}", pasta);
        }
    }

    private EntradaInicializacao Montar(OrigemInicializacao origem, string nome, string comando, TipoResiduo tipo, string caminhoItem)
    {
        var temp = new EntradaInicializacao($"{origem}|{nome}", nome, comando, origem, tipo, caminhoItem, true, false);
        return temp with { Habilitada = EstaHabilitada(temp), Protegida = EhProtegida(comando) };
    }

    /// <summary>Protegida se o executável citado no comando fica numa área protegida (ex.: C:\Windows\System32).</summary>
    private bool EhProtegida(string comando)
    {
        var exe = ComandoUtil.ExtrairCaminhoExecutavel(comando) ?? comando;
        return _protecao.EhProtegido(exe);
    }

    // ------------------------------------------------------------------ StartupApproved

    private bool EstaHabilitada(EntradaInicializacao e)
    {
        try
        {
            var (chave, nome) = LocalAprovacao(e);
            var valor = _registro.Existe(chave)
                ? _registro.LerValores(chave).FirstOrDefault(v => string.Equals(v.Nome, nome, StringComparison.OrdinalIgnoreCase))
                : null;

            // Sem registro de aprovação = ativado. Bit 0 ligado (03) = desativado; 02 e 06 = ativado.
            return valor?.Binario is not { Length: > 0 } b || (b[0] & 1) == 0;
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Inicialização: estado de {Nome} não pôde ser lido; assumindo ativado.", e.Nome);
            return true;
        }
    }

    private (string Chave, string Nome) LocalAprovacao(EntradaInicializacao e) => e.Origem switch
    {
        OrigemInicializacao.RegistroUsuario => ($@"{_opcoes.AprovadoUsuario}\Run", e.Nome),
        OrigemInicializacao.RegistroMaquina => ($@"{_opcoes.AprovadoMaquina}\Run", e.Nome),
        OrigemInicializacao.RegistroMaquina32 => ($@"{_opcoes.AprovadoMaquina}\Run32", e.Nome),
        OrigemInicializacao.PastaUsuario => ($@"{_opcoes.AprovadoUsuario}\StartupFolder", e.Nome),
        _ => ($@"{_opcoes.AprovadoMaquina}\StartupFolder", e.Nome),
    };
}
