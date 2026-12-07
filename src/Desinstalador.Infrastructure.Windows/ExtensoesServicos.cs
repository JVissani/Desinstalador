using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Desinstalacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Infrastructure.Windows.Desinstalacao;
using Desinstalador.Infrastructure.Windows.Elevado;
using Desinstalador.Infrastructure.Windows.ExclusaoSegura;
using Desinstalador.Infrastructure.Windows.Extensoes;
using Desinstalador.Infrastructure.Windows.Inicializacao;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Desinstalador.Infrastructure.Windows.Programas;
using Desinstalador.Infrastructure.Windows.Monitor;
using Desinstalador.Infrastructure.Windows.Registro;
using Desinstalador.Infrastructure.Windows.Varredura;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows;

/// <summary>Registro de tudo desta camada no contêiner de injeção de dependência (um único ponto, usado pela UI e pelo Serviço).</summary>
public static class ExtensoesServicos
{
    /// <summary>
    /// Registra provedor de programas, varredores (somente leitura) e classificador.
    /// O chamador deve registrar logging (<c>AddLogging</c>); o host do serviço já o faz.
    /// </summary>
    public static IServiceCollection AddInfraestruturaWindows(this IServiceCollection servicos)
    {
        servicos.TryAddSingleton(OpcoesClassificacao.Padrao);
        servicos.TryAddSingleton(_ => OpcoesVarredura.DoAmbiente());

        servicos.AddSingleton<IRepositorioRegistro, RepositorioRegistroWindows>();
        servicos.AddSingleton<IProvedorProgramas, ProvedorProgramasRegistro>();

        // Cada fonte é independente; o composto soma todas. Para adicionar uma nova fonte, basta registrá-la aqui.
        servicos.AddSingleton<IFonteResiduos, VarredorArquivos>();
        servicos.AddSingleton<IFonteResiduos, VarredorAtalhos>();
        servicos.AddSingleton<IFonteResiduos, VarredorRegistro>();
        servicos.AddSingleton<IFonteResiduos, VarredorServicos>();
        servicos.AddSingleton<IFonteResiduos, VarredorTarefas>();
        servicos.AddSingleton<IFonteResiduos, VarredorPerfilMonitor>();
        servicos.AddSingleton<IRepositorioPerfis>(p => new RepositorioPerfisJson(
            RepositorioPerfisJson.PastaPadrao(), p.GetRequiredService<ILogger<RepositorioPerfisJson>>()));
        servicos.TryAddSingleton(new OpcoesMonitor());
        servicos.AddSingleton<ICapturadorInstantaneo, CapturadorInstantaneo>();
        servicos.AddSingleton<IVarredorResiduos, VarredorResiduosComposto>();

        servicos.TryAddSingleton(new OpcoesDesinstalacao());
        servicos.AddSingleton<IExecutorProcessos, ExecutorProcessosWindows>();
        servicos.AddSingleton<IExecutorDesinstalacao, ExecutorDesinstalacao>();
        // Trava "restos só depois da desinstalação oficial": relê o registro (a chave Uninstall) na hora de decidir.
        servicos.AddSingleton<IVerificadorInstalacao>(p => new VerificadorInstalacao(
            p.GetRequiredService<IProvedorProgramas>(), File.Exists, p.GetRequiredService<OpcoesDesinstalacao>()));

        // Limpeza: o orquestrador garante "backup completo antes de qualquer remoção".
        servicos.TryAddSingleton(_ => OpcoesBackup.PadraoDoAmbiente());
        servicos.AddSingleton<IRegistroEscrita, RegistroEscritaWindows>();
        servicos.AddSingleton(p => new ProtecaoCaminhos(p.GetRequiredService<OpcoesClassificacao>()));
        servicos.TryAddSingleton(new OpcoesSistema());
        servicos.AddSingleton<IGerenciadorSistema, GerenciadorSistemaWindows>();
        servicos.AddSingleton<IAgendadorRemocaoNoReinicio, AgendadorRemocaoWindows>();
        servicos.TryAddSingleton(new OpcoesExtensoes());
        servicos.AddSingleton<IProvedorExtensoes, LeitorExtensoesNavegador>();
        servicos.TryAddSingleton(new OpcoesTrituracao());
        servicos.AddSingleton<ITrituradorArquivos, TrituradorArquivos>();
        servicos.TryAddSingleton(new OpcoesInicializacao());
        servicos.AddSingleton<IGerenciadorInicializacao, GerenciadorInicializacaoWindows>();
        servicos.AddSingleton<IServicoBackup, ServicoBackup>();
        servicos.AddSingleton<IRemovedorResiduos, RemovedorResiduos>();
        servicos.AddSingleton(p => new ServicoLimpezaResiduos(
            p.GetRequiredService<IServicoBackup>(), p.GetRequiredService<IRemovedorResiduos>(), p.GetRequiredService<IVerificadorInstalacao>()));

        servicos.AddSingleton<IClassificadorResiduos>(p => new ClassificadorResiduos(p.GetRequiredService<OpcoesClassificacao>()));

        return servicos;
    }

    /// <summary>
    /// Lado do SERVIÇO: registra o processador e o servidor do pipe. As implementações locais (registradas por
    /// <see cref="AddInfraestruturaWindows"/>) é que executam o trabalho, já com privilégio de administrador.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static IServiceCollection AddServidorElevado(this IServiceCollection servicos, OpcoesElevado opcoes)
    {
        servicos.AddSingleton(opcoes);
        servicos.AddSingleton<IAutorizadorPipe, AutorizadorPipeWindows>();
        servicos.AddSingleton<ProcessadorElevado>();
        servicos.AddSingleton(p => new ServidorPipeElevado(
            p.GetRequiredService<ProcessadorElevado>(),
            p.GetRequiredService<IAutorizadorPipe>(),
            primeira => FabricaPipeWindows.Criar(opcoes, primeira),
            opcoes,
            p.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ServidorPipeElevado>>()));
        return servicos;
    }

    /// <summary>
    /// Lado da INTERFACE: se o serviço elevado estiver instalado e respondendo, troca backup e remoção pelas versões
    /// remotas (sem avisos de UAC por operação). Se não estiver, mantém as locais — o app continua funcionando.
    /// Devolve true quando o modo elevado ficou ativo.
    /// </summary>
    public static bool UsarServicoElevadoSeDisponivel(this IServiceCollection servicos, OpcoesElevado? opcoes = null)
    {
        opcoes ??= new OpcoesElevado();
        var cliente = new ClientePipeElevado(opcoes);

        // Verificação única, com tempo curto (1 s: sem serviço instalado, o app não pode demorar para abrir), na partida do app. (Task.Run evita travar por contexto de UI.)
        var tipos = Task.Run(() => cliente.TentarConectarAsync(TimeSpan.FromSeconds(1))).GetAwaiter().GetResult();
        if (tipos is null)
        {
            return false;
        }

        servicos.AddSingleton(cliente);
        servicos.Replace(ServiceDescriptor.Singleton<IServicoBackup>(new ServicoBackupRemoto(cliente)));
        servicos.Replace(ServiceDescriptor.Singleton<IRemovedorResiduos>(new RemovedorResiduosRemoto(cliente, tipos)));
        return true;
    }
}
