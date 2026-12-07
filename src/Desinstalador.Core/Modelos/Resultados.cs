namespace Desinstalador.Core.Modelos;

/// <summary>Resultado da execução do desinstalador oficial.</summary>
/// <param name="Sucesso">Se terminou sem erro.</param>
/// <param name="CodigoSaida">Código de saída do processo (0 = ok na maioria dos instaladores).</param>
/// <param name="Mensagem">Detalhe legível, principalmente em caso de falha.</param>
/// <param name="PrecisaReiniciar">Se o Windows precisa ser reiniciado para concluir a remoção.</param>
public sealed record ResultadoDesinstalacao(bool Sucesso, int CodigoSaida, string? Mensagem = null, bool PrecisaReiniciar = false);

/// <summary>Um item que não pôde ser removido, com o motivo — para o log mostrar EXATAMENTE qual falhou.</summary>
public sealed record FalhaRemocao(ItemResidual Item, string Erro);

/// <summary>Resultado de uma remoção de restos.</summary>
/// <param name="AgendadosNoReinicio">
/// Itens em uso que o Windows apagará no próximo reinício. NÃO entram em <paramref name="Removidos"/>:
/// ainda existem até lá, e dá para cancelar o agendamento restaurando o backup.
/// </param>
public sealed record ResultadoRemocao(int Removidos, IReadOnlyList<FalhaRemocao> Falhas, int AgendadosNoReinicio = 0)
{
    public bool TeveFalhas => Falhas.Count > 0;

    public bool PrecisaReiniciar => AgendadosNoReinicio > 0;
}

/// <summary>Ponto de restauração criado antes de remover restos (permite desfazer).</summary>
public sealed record PontoRestauracao(Guid Id, DateTimeOffset CriadoEm, string Descricao, string CaminhoArquivoBackup);

/// <summary>Resultado de uma restauração de backup.</summary>
/// <param name="Restaurados">Itens restaurados (ou que já estavam como no backup).</param>
/// <param name="Falhas">Descrição de cada item que falhou, com o caminho — para o log mostrar exatamente qual.</param>
public sealed record ResultadoRestauracao(int Restaurados, IReadOnlyList<string> Falhas)
{
    public bool Completa => Falhas.Count == 0;
}

/// <summary>Em qual etapa da limpeza o item está.</summary>
public enum FaseLimpeza
{
    /// <summary>Salvando uma cópia (nada foi alterado no sistema ainda).</summary>
    Backup = 0,

    /// <summary>Removendo do sistema.</summary>
    Remocao = 1,
}

public enum EstadoItem
{
    Iniciado = 0,
    Concluido = 1,
    Falhou = 2,

    /// <summary>O arquivo está em uso: o Windows o apagará no próximo reinício.</summary>
    AgendadoNoReinicio = 3,
}

/// <summary>
/// Um passo de progresso, por item, para a tela mostrar o que está acontecendo AGORA.
/// <paramref name="Indice"/> e <paramref name="Total"/> contam só os itens aceitos para aquela fase (alimentam a barra);
/// itens recusados antes (protegidos, sem suporte) chegam como <see cref="EstadoItem.Falhou"/> da fase Remocao com Indice 0.
/// </summary>
public sealed record ProgressoItem(
    FaseLimpeza Fase,
    int Indice,
    int Total,
    TipoResiduo Tipo,
    string Caminho,
    EstadoItem Estado,
    string? Erro = null);
