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
public sealed record ResultadoRemocao(int Removidos, IReadOnlyList<FalhaRemocao> Falhas)
{
    public bool TeveFalhas => Falhas.Count > 0;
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
