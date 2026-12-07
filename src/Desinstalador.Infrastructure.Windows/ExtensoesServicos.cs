using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Classificacao;
using Desinstalador.Core.Desinstalacao;
using Desinstalador.Core.Limpeza;
using Desinstalador.Infrastructure.Windows.Desinstalacao;
using Desinstalador.Infrastructure.Windows.Limpeza;
using Desinstalador.Infrastructure.Windows.Programas;
using Desinstalador.Infrastructure.Windows.Registro;
using Desinstalador.Infrastructure.Windows.Varredura;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        servicos.AddSingleton<IVarredorResiduos, VarredorResiduosComposto>();

        servicos.TryAddSingleton(new OpcoesDesinstalacao());
        servicos.AddSingleton<IExecutorProcessos, ExecutorProcessosWindows>();
        servicos.AddSingleton<IExecutorDesinstalacao, ExecutorDesinstalacao>();

        // Limpeza: o orquestrador garante "backup completo antes de qualquer remoção".
        servicos.TryAddSingleton(_ => OpcoesBackup.PadraoDoAmbiente());
        servicos.AddSingleton<IRegistroEscrita, RegistroEscritaWindows>();
        servicos.AddSingleton(p => new ProtecaoCaminhos(p.GetRequiredService<OpcoesClassificacao>()));
        servicos.TryAddSingleton(new OpcoesSistema());
        servicos.AddSingleton<IGerenciadorSistema, GerenciadorSistemaWindows>();
        servicos.AddSingleton<IServicoBackup, ServicoBackup>();
        servicos.AddSingleton<IRemovedorResiduos, RemovedorResiduos>();
        servicos.AddSingleton<ServicoLimpezaResiduos>();

        servicos.AddSingleton<IClassificadorResiduos>(p => new ClassificadorResiduos(p.GetRequiredService<OpcoesClassificacao>()));

        return servicos;
    }
}
