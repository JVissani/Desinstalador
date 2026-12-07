using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Core.Modelos;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Apresentacao.ViewModels;

/// <summary>Etapas do assistente de desinstalação (cada uma corresponde a um painel na tela).</summary>
public enum EtapaFluxo
{
    Confirmacao,
    Desinstalando,
    Varrendo,
    Revisao,
    Limpando,
    Concluido,
    Falha,
}

/// <summary>
/// Assistente completo: escolher o modo → rodar o desinstalador oficial → CONFERIR no registro que o programa saiu →
/// varrer restos → revisar por nível → remover em lote (com backup) → desfazer. É uma máquina de estados explícita
/// para a tela nunca ficar num estado impossível (ex.: botão "Remover" ativo enquanto ainda varre).
/// </summary>
/// <remarks>
/// Trava central: enquanto a chave de desinstalação do programa existir no registro, NÃO há varredura nem limpeza
/// (limpar antes apagaria a pasta de instalação e o próprio desinstalador). A situação é relida pelo
/// <see cref="IVerificadorInstalacao"/> depois do desinstalador oficial — o código de saída sozinho não basta — e de
/// novo pelo <see cref="ServicoLimpezaResiduos"/> na hora de remover. Única exceção: entrada órfã (sem desinstalador
/// oficial utilizável), liberada só depois de o usuário pedir explicitamente.
/// </remarks>
public sealed partial class FluxoDesinstalacaoViewModel : ObservableObject
{
    /// <summary>Aviso da exceção consciente: programa registrado, mas sem desinstalador oficial que funcione.</summary>
    public const string MensagemEntradaOrfa =
        "O programa continua registrado no Windows, mas não tem um desinstalador oficial que funcione (comando vazio ou arquivo ausente). "
        + "Você pode remover a entrada órfã e os restos por sua conta; tudo passa por revisão e backup.";

    private readonly IExecutorDesinstalacao _executor;
    private readonly IVarredorResiduos _varredor;
    private readonly IClassificadorResiduos _classificador;
    private readonly ServicoLimpezaResiduos _limpeza;
    private readonly IServicoBackup _backup;
    private readonly IVerificadorInstalacao _verificador;
    private readonly ILogger<FluxoDesinstalacaoViewModel> _log;

    private readonly Action<Action> _despachar;
    private IReadOnlyCollection<ProgramaInstalado> _outros = Array.Empty<ProgramaInstalado>();
    private CancellationTokenSource? _cancelamento;
    private PontoRestauracao? _ponto;

    /// <summary>Última situação lida do registro; <c>null</c> = ainda não conferida (tratada como instalado).</summary>
    private SituacaoInstalacao? _situacao;

    /// <summary>O usuário pediu explicitamente para limpar uma entrada órfã (a exceção consciente).</summary>
    private bool _orfaAceita;

    public FluxoDesinstalacaoViewModel(
        IExecutorDesinstalacao executor,
        IVarredorResiduos varredor,
        IClassificadorResiduos classificador,
        ServicoLimpezaResiduos limpeza,
        IServicoBackup backup,
        IVerificadorInstalacao verificador,
        ILogger<FluxoDesinstalacaoViewModel> log,
        Action<Action>? despachar = null)
    {
        // O progresso chega de threads de trabalho (ou do serviço elevado); a lista exibida só pode mudar na thread da tela.
        // Capturamos o contexto de quem criou o ViewModel (a interface). Sem contexto (testes), executa direto.
        var contexto = SynchronizationContext.Current;
        _despachar = despachar ?? (acao =>
        {
            if (contexto is null)
            {
                acao();
            }
            else
            {
                contexto.Post(_ => acao(), null);
            }
        });

        _executor = executor;
        _varredor = varredor;
        _classificador = classificador;
        _limpeza = limpeza;
        _backup = backup;
        _verificador = verificador;
        _log = log;
    }

    public ObservableCollection<GrupoNivelViewModel> Grupos { get; } = new();

    public ObservableCollection<string> Falhas { get; } = new();

    /// <summary>Uma linha por item sendo limpo, atualizada em tempo real durante o backup e a remoção.</summary>
    public ObservableCollection<ItemProgressoViewModel> Progresso { get; } = new();

    [ObservableProperty]
    private ProgramaInstalado? _programa;

    [ObservableProperty]
    private ModoDesinstalacao _modo = ModoDesinstalacao.Padrao;

    [NotifyPropertyChangedFor(nameof(EstaOcupado), nameof(PodeDesfazer), nameof(MostrarConfirmacao), nameof(MostrarRevisao), nameof(MostrarResultado), nameof(MostrarFalha), nameof(PodeRemover), nameof(MostrarProgressoLimpeza), nameof(MostrarProgressoGenerico), nameof(MostrarAvisoReinicio), nameof(PodeProcurarRestos), nameof(MostrarAvisoOrfa), nameof(MostrarBloqueio))]
    [NotifyCanExecuteChangedFor(nameof(DesinstalarCommand), nameof(ProcurarRestosCommand), nameof(RemoverSelecionadosCommand), nameof(DesfazerCommand))]
    [ObservableProperty]
    private EtapaFluxo _etapa = EtapaFluxo.Confirmacao;

    [ObservableProperty]
    private string _mensagem = string.Empty;

    [NotifyCanExecuteChangedFor(nameof(RemoverSelecionadosCommand))]
    [NotifyPropertyChangedFor(nameof(PodeRemover))]
    [ObservableProperty]
    private int _totalSelecionado;

    [ObservableProperty]
    private bool _temItensAvancadosSelecionados;

    [NotifyCanExecuteChangedFor(nameof(DesfazerCommand))]
    [ObservableProperty]
    private bool _desfeito;

    /// <summary>"Salvando backup" ou "Removendo" (a etapa em andamento).</summary>
    [ObservableProperty]
    private string _faseTexto = string.Empty;

    /// <summary>Barra geral de 0 a 100: a primeira metade é o backup, a segunda a remoção.</summary>
    [ObservableProperty]
    private double _percentualProgresso;

    [ObservableProperty]
    private string _contagemProgresso = string.Empty;

    /// <summary>Há arquivos em uso agendados para o próximo reinício (a tela pede para reiniciar o computador).</summary>
    [NotifyPropertyChangedFor(nameof(MostrarAvisoReinicio))]
    [ObservableProperty]
    private bool _precisaReiniciar;

    public bool MostrarAvisoReinicio => PrecisaReiniciar && Etapa == EtapaFluxo.Concluido;

    public bool MostrarProgressoLimpeza => Etapa == EtapaFluxo.Limpando;

    /// <summary>Anel simples (desinstalando/varrendo): a limpeza tem a sua própria tela, com lista item a item.</summary>
    public bool MostrarProgressoGenerico => EstaOcupado && !MostrarProgressoLimpeza;

    public bool EstaOcupado => Etapa is EtapaFluxo.Desinstalando or EtapaFluxo.Varrendo or EtapaFluxo.Limpando;

    // Uma propriedade por painel: o XAML liga cada painel direto a um bool, sem conversores.
    public bool MostrarConfirmacao => Etapa == EtapaFluxo.Confirmacao;

    public bool MostrarRevisao => Etapa == EtapaFluxo.Revisao;

    public bool MostrarResultado => Etapa == EtapaFluxo.Concluido;

    public bool MostrarFalha => Etapa == EtapaFluxo.Falha;

    /// <summary>
    /// Enquanto <c>true</c>, varredura e limpeza ficam bloqueadas. Só vira <c>false</c> quando o registro, relido depois
    /// do desinstalador oficial, confirma que a chave de desinstalação sumiu.
    /// </summary>
    public bool ProgramaAindaInstalado => _situacao != SituacaoInstalacao.NaoInstalado;

    /// <summary>O registro diz que o programa continua lá, mas sem desinstalador oficial utilizável (entrada órfã).</summary>
    public bool EhEntradaOrfa => _situacao == SituacaoInstalacao.InstaladoSemDesinstalador;

    /// <summary>A limpeza pode acontecer: programa fora do registro, ou entrada órfã aceita explicitamente pelo usuário.</summary>
    public bool LimpezaLiberada => _situacao == SituacaoInstalacao.NaoInstalado || (EhEntradaOrfa && _orfaAceita);

    /// <summary>Botão de procurar restos (na tela de falha): só existe quando a trava permite.</summary>
    public bool PodeProcurarRestos => Programa is not null
                                      && Etapa is EtapaFluxo.Confirmacao or EtapaFluxo.Falha
                                      && _situacao is SituacaoInstalacao.NaoInstalado or SituacaoInstalacao.InstaladoSemDesinstalador;

    public string TextoBotaoRestos => EhEntradaOrfa ? "Remover entrada órfã e restos" : "Procurar restos de novo";

    public bool MostrarAvisoOrfa => EhEntradaOrfa && Etapa is EtapaFluxo.Falha or EtapaFluxo.Revisao;

    /// <summary>Tela de falha com a trava ativa (programa ainda instalado, ou situação desconhecida).</summary>
    public bool MostrarBloqueio => Etapa == EtapaFluxo.Falha && ProgramaAindaInstalado && !EhEntradaOrfa;

    /// <summary>Botão "Remover selecionados" (a tela confirma com o usuário antes de executar o comando).</summary>
    public bool PodeRemover => Etapa == EtapaFluxo.Revisao && TotalSelecionado > 0 && LimpezaLiberada;

    public bool PodeDesfazer => _ponto is not null && !Desfeito && Etapa == EtapaFluxo.Concluido;

    /// <summary>Prepara o assistente para um programa (chamado ao navegar para a tela).</summary>
    public void Iniciar(ProgramaInstalado programa, IReadOnlyCollection<ProgramaInstalado>? outrosProgramas = null)
    {
        Programa = programa;
        _outros = outrosProgramas ?? Array.Empty<ProgramaInstalado>();
        DefinirSituacao(null);
        _ponto = null;
        Desfeito = false;
        PrecisaReiniciar = false;
        Progresso.Clear();
        Modo = ModoDesinstalacao.Padrao;
        Mensagem = string.Empty;
        Grupos.Clear();
        Falhas.Clear();
        AtualizarSelecao();
        Etapa = EtapaFluxo.Confirmacao;
    }

    // ---------------------------------------------------------------------------------------------
    // Etapa 1 e 2: desinstalador oficial e varredura
    // ---------------------------------------------------------------------------------------------

    /// <summary>Desinstalar (ou tentar de novo): não faz sentido depois que o registro já confirmou a remoção.</summary>
    private bool PodeIniciar() => Programa is not null
                                  && Etapa is EtapaFluxo.Confirmacao or EtapaFluxo.Falha
                                  && _situacao != SituacaoInstalacao.NaoInstalado;

    /// <summary>
    /// O único caminho normal: roda o desinstalador oficial, relê o registro e SÓ ENTÃO procura restos.
    /// Falha, cancelamento ou chave ainda presente → para em "Falha" com a limpeza bloqueada (e "Tentar de novo").
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeIniciar))]
    private async Task DesinstalarAsync()
    {
        var alvo = Programa!;
        using var cts = NovoCancelamento();

        DefinirSituacao(null);
        Etapa = EtapaFluxo.Desinstalando;
        Mensagem = $"Executando o desinstalador de {alvo.Nome}…";

        string? detalheOficial = null;
        try
        {
            var resultado = await _executor.ExecutarAsync(alvo, Modo, cts.Token);
            if (!resultado.Sucesso)
            {
                // Não basta para decidir: o desinstalador pode "falhar" e ter removido, ou não existir (entrada órfã).
                // Quem decide é o registro, relido logo abaixo.
                detalheOficial = resultado.Mensagem ?? $"O desinstalador terminou com o código {resultado.CodigoSaida}.";
            }
        }
        catch (OperationCanceledException)
        {
            Bloquear("Desinstalação cancelada. " + ServicoLimpezaResiduos.MensagemAindaInstalado);
            return;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro ao executar o desinstalador de {Programa}.", alvo.Nome);
            detalheOficial = $"Erro ao executar o desinstalador: {ex.Message}";
        }

        var situacao = await ConferirRegistroAsync(alvo, cts.Token);
        switch (situacao)
        {
            case SituacaoInstalacao.NaoInstalado:
                await VarrerAsync(alvo, cts.Token);
                break;

            case SituacaoInstalacao.InstaladoSemDesinstalador:
                Mensagem = MensagemEntradaOrfa;
                Etapa = EtapaFluxo.Falha;
                break;

            case SituacaoInstalacao.Instalado:
                Bloquear(ServicoLimpezaResiduos.MensagemAindaInstalado
                         + (detalheOficial is null ? string.Empty : $" Detalhe: {detalheOficial}"));
                break;

            default:
                // null: a conferência falhou e já deixou a mensagem e a etapa prontas.
                break;
        }
    }

    /// <summary>
    /// Procura restos sem rodar o desinstalador: só quando a trava permite (programa já fora do registro — ex.: a
    /// varredura anterior falhou — ou entrada órfã, que conta como pedido explícito do usuário). Relê o registro antes.
    /// </summary>
    [RelayCommand(CanExecute = nameof(PodeProcurarRestos))]
    private async Task ProcurarRestosAsync()
    {
        var alvo = Programa!;
        using var cts = NovoCancelamento();

        Etapa = EtapaFluxo.Varrendo;
        var situacao = await ConferirRegistroAsync(alvo, cts.Token);
        if (situacao is null)
        {
            return;
        }

        if (situacao == SituacaoInstalacao.Instalado)
        {
            Bloquear(ServicoLimpezaResiduos.MensagemAindaInstalado);
            return;
        }

        if (situacao == SituacaoInstalacao.InstaladoSemDesinstalador)
        {
            _orfaAceita = true;
            NotificarSituacao();
        }

        await VarrerAsync(alvo, cts.Token);
    }

    /// <summary>Relê o registro. Em erro ou cancelamento, bloqueia e devolve <c>null</c>.</summary>
    private async Task<SituacaoInstalacao?> ConferirRegistroAsync(ProgramaInstalado alvo, CancellationToken cancelamento)
    {
        Mensagem = "Conferindo no registro se o programa saiu do Windows…";
        try
        {
            var situacao = await _verificador.VerificarAsync(alvo, cancelamento);
            DefinirSituacao(situacao);
            return situacao;
        }
        catch (OperationCanceledException)
        {
            Bloquear("Cancelado. " + ServicoLimpezaResiduos.MensagemAindaInstalado);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro ao conferir se {Programa} ainda está instalado.", alvo.Nome);
            Bloquear($"Não foi possível confirmar se o programa saiu do Windows ({ex.Message}). A limpeza dos restos continua bloqueada.");
        }

        return null;
    }

    /// <summary>Para em "Falha" com a limpeza travada; "Tentar de novo" (Desinstalar) continua disponível.</summary>
    private void Bloquear(string mensagem)
    {
        DefinirSituacao(null);
        Mensagem = mensagem;
        Etapa = EtapaFluxo.Falha;
    }

    private void DefinirSituacao(SituacaoInstalacao? situacao)
    {
        _situacao = situacao;
        if (situacao != SituacaoInstalacao.InstaladoSemDesinstalador)
        {
            _orfaAceita = false;
        }

        NotificarSituacao();
    }

    private void NotificarSituacao()
    {
        OnPropertyChanged(nameof(ProgramaAindaInstalado));
        OnPropertyChanged(nameof(EhEntradaOrfa));
        OnPropertyChanged(nameof(LimpezaLiberada));
        OnPropertyChanged(nameof(PodeProcurarRestos));
        OnPropertyChanged(nameof(TextoBotaoRestos));
        OnPropertyChanged(nameof(MostrarAvisoOrfa));
        OnPropertyChanged(nameof(MostrarBloqueio));
        OnPropertyChanged(nameof(PodeRemover));
        DesinstalarCommand.NotifyCanExecuteChanged();
        ProcurarRestosCommand.NotifyCanExecuteChanged();
        RemoverSelecionadosCommand.NotifyCanExecuteChanged();
    }

    private async Task VarrerAsync(ProgramaInstalado alvo, CancellationToken cancelamento)
    {
        Etapa = EtapaFluxo.Varrendo;
        Mensagem = "Procurando restos…";

        try
        {
            var candidatos = new List<CandidatoResiduo>();
            await foreach (var c in _varredor.VarrerAsync(alvo, cancelamento))
            {
                candidatos.Add(c);
            }

            var itens = _classificador.ClassificarLote(new ContextoClassificacao(alvo, _outros), candidatos);
            MontarGrupos(itens);

            Mensagem = Grupos.Count == 0 ? "Nenhum resto encontrado." : $"{itens.Count} item(ns) encontrado(s).";
            Etapa = EtapaFluxo.Revisao;
        }
        catch (OperationCanceledException)
        {
            Mensagem = "Varredura cancelada.";
            Etapa = EtapaFluxo.Falha;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro na varredura de restos de {Programa}.", alvo.Nome);
            Mensagem = $"Erro ao procurar restos: {ex.Message}";
            Etapa = EtapaFluxo.Falha;
        }
    }

    private void MontarGrupos(IReadOnlyList<ItemResidual> itens)
    {
        foreach (var g in Grupos)
        {
            foreach (var i in g.Itens)
            {
                i.PropertyChanged -= AoMudarSelecao;
            }
        }

        Grupos.Clear();

        // Ordem fixa Seguro → Protegido: o que o usuário mais precisa ver vem primeiro.
        foreach (var nivel in Enum.GetValues<NivelSeguranca>().OrderBy(n => (int)n))
        {
            var doNivel = itens.Where(i => i.Nivel == nivel)
                .OrderBy(i => i.Tipo).ThenBy(i => i.Caminho, StringComparer.OrdinalIgnoreCase)
                .Select(i => new ResiduoItemViewModel(i))
                .ToList();

            if (doNivel.Count == 0)
            {
                continue;
            }

            foreach (var i in doNivel)
            {
                i.PropertyChanged += AoMudarSelecao;
            }

            Grupos.Add(new GrupoNivelViewModel(nivel, doNivel));
        }

        AtualizarSelecao();
    }

    private void AoMudarSelecao(object? remetente, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResiduoItemViewModel.Selecionado))
        {
            AtualizarSelecao();
        }
    }

    private void AtualizarSelecao()
    {
        var marcados = Grupos.SelectMany(g => g.Itens).Where(i => i.Selecionado).ToList();
        TotalSelecionado = marcados.Count;
        TemItensAvancadosSelecionados = marcados.Any(i => i.Nivel == NivelSeguranca.Avancado);
    }

    // ---------------------------------------------------------------------------------------------
    // Seleção em lote
    // ---------------------------------------------------------------------------------------------

    /// <summary>Volta ao padrão seguro: só o que o classificador marcou por padrão.</summary>
    [RelayCommand]
    private void SelecionarRecomendados()
    {
        foreach (var item in Grupos.SelectMany(g => g.Itens))
        {
            item.Selecionado = item.Item.SelecionadoPorPadrao;
        }
    }

    [RelayCommand]
    private void SelecionarNenhum()
    {
        foreach (var g in Grupos)
        {
            g.DefinirTodos(false);
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Etapa 3: remoção em lote e desfazer
    // ---------------------------------------------------------------------------------------------

    private bool PodeRemoverAgora() => PodeRemover;

    [RelayCommand(CanExecute = nameof(PodeRemoverAgora))]
    private async Task RemoverSelecionadosAsync()
    {
        var itens = Grupos.SelectMany(g => g.Itens).Where(i => i.Selecionado).Select(i => i.Item).ToList();
        using var cts = NovoCancelamento();

        Etapa = EtapaFluxo.Limpando;
        Mensagem = "Criando backup e removendo…";
        Falhas.Clear();
        PrepararProgresso(itens);
        var progresso = new ProgressoDireto<ProgressoItem>(p => _despachar(() => AplicarProgresso(p)));

        try
        {
            // Defesa em profundidade: o serviço relê o registro e recusa se o programa voltou a constar como instalado.
            var resultado = await _limpeza.LimparRestosDoProgramaAsync(
                Programa!, $"Limpeza de {Programa?.Nome}", itens, permitirEntradaOrfa: EhEntradaOrfa && _orfaAceita, cts.Token, progresso);

            if (resultado.Bloqueada)
            {
                Progresso.Clear();
                Bloquear(resultado.MotivoBloqueio!);
                return;
            }

            if (resultado.BackupFalhou)
            {
                // O orquestrador garante que NADA foi removido; voltamos à revisão para o usuário tentar de novo.
                Mensagem = resultado.ErroBackup!;
                Etapa = EtapaFluxo.Revisao;
                return;
            }

            _ponto = resultado.PontoRestauracao;
            // As falhas por item já aparecem na lista de progresso (com o motivo); "Falhas" fica só para a restauração.
            PrecisaReiniciar = resultado.Remocao.PrecisaReiniciar;
            Mensagem = $"{resultado.Remocao.Removidos} item(ns) removido(s)"
                       + (resultado.Remocao.PrecisaReiniciar ? $", {resultado.Remocao.AgendadosNoReinicio} em uso (serão removidos ao reiniciar)" : string.Empty)
                       + (resultado.Remocao.TeveFalhas ? $", {resultado.Remocao.Falhas.Count} falha(s)." : ".");
            Etapa = EtapaFluxo.Concluido;
            OnPropertyChanged(nameof(PodeDesfazer));
            DesfazerCommand.NotifyCanExecuteChanged();
        }
        catch (OperationCanceledException)
        {
            // A lista de progresso mostra exatamente o que já tinha sido removido antes do cancelamento.
            var jaRemovidos = Progresso.Count(i => i.Removido);
            Mensagem = $"Cancelado. {jaRemovidos} item(ns) já tinham sido removidos; o backup está em 'Desfazer'.";
            Etapa = EtapaFluxo.Revisao;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro inesperado na limpeza de {Programa}.", Programa?.Nome);
            Mensagem = $"Erro inesperado: {ex.Message}";
            Etapa = EtapaFluxo.Revisao;
        }
    }

    private void PrepararProgresso(IReadOnlyCollection<ItemResidual> itens)
    {
        Progresso.Clear();
        foreach (var item in itens)
        {
            Progresso.Add(new ItemProgressoViewModel(item));
        }

        FaseTexto = "Preparando…";
        PercentualProgresso = 0;
        ContagemProgresso = string.Empty;
    }

    private void AplicarProgresso(ProgressoItem p)
    {
        // Duplicatas (mesmo tipo e caminho) viram uma só linha; todas recebem o passo.
        foreach (var linha in Progresso.Where(l => l.Corresponde(p)))
        {
            linha.Aplicar(p);
        }

        // Itens recusados antes de tudo chegam com Total 0: só atualizam a linha, não a barra.
        if (p.Total <= 0)
        {
            return;
        }

        FaseTexto = p.Fase == FaseLimpeza.Backup ? "Salvando backup" : "Removendo";

        // Passos "Iniciado" ainda não terminaram o item: a barra conta os já concluídos (Indice - 1).
        var concluidos = p.Estado == EstadoItem.Iniciado ? p.Indice - 1 : p.Indice;
        var fracao = Math.Clamp((double)concluidos / p.Total, 0, 1);
        PercentualProgresso = (p.Fase == FaseLimpeza.Backup ? 0 : 50) + (fracao * 50);
        ContagemProgresso = $"{Math.Min(p.Indice, p.Total)} de {p.Total}";
    }

    private bool PodeDesfazerAgora() => PodeDesfazer;

    [RelayCommand(CanExecute = nameof(PodeDesfazerAgora))]
    private async Task DesfazerAsync()
    {
        var ponto = _ponto!;
        try
        {
            var r = await _backup.RestaurarAsync(ponto);
            Falhas.Clear();
            foreach (var f in r.Falhas)
            {
                Falhas.Add(f);
            }

            // Só consideramos "desfeito" se TUDO voltou; senão o usuário pode tentar de novo.
            Desfeito = r.Completa;

            // Restaurar cancela as remoções agendadas (o backup desfaz o agendamento): não há mais o que reiniciar.
            if (r.Completa)
            {
                PrecisaReiniciar = false;
            }

            Mensagem = r.Completa
                ? $"{r.Restaurados} item(ns) restaurado(s)."
                : $"{r.Restaurados} restaurado(s), {r.Falhas.Count} falha(s).";
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Erro ao restaurar o ponto {Id}.", ponto.Id);
            Mensagem = $"Erro ao restaurar: {ex.Message}";
        }

        OnPropertyChanged(nameof(PodeDesfazer));
        DesfazerCommand.NotifyCanExecuteChanged();
    }

    // ---------------------------------------------------------------------------------------------
    // Cancelar
    // ---------------------------------------------------------------------------------------------

    [RelayCommand]
    private void Cancelar() => _cancelamento?.Cancel();

    private CancellationTokenSource NovoCancelamento()
    {
        _cancelamento = new CancellationTokenSource();
        return _cancelamento;
    }
}
