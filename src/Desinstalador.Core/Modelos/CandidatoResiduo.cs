namespace Desinstalador.Core.Modelos;

/// <summary>
/// Algo encontrado pelo varredor que PODE ser um resto do programa. Ainda não foi avaliado.
/// </summary>
/// <remarks>
/// Separar "candidato" (bruto, vindo do varredor) de "item residual" (avaliado, com nível e motivos)
/// mantém o varredor burro e rápido, e concentra a decisão — a parte que precisa de testes — no classificador.
/// </remarks>
/// <param name="Tipo">Categoria do achado.</param>
/// <param name="Caminho">
/// Caminho de arquivo/pasta ("C:\Users\...") ou de registro ("HKCU\SOFTWARE\...", sempre com a sigla do hive).
/// Para serviços e tarefas agendadas, o nome/caminho do item.
/// </param>
public sealed record CandidatoResiduo(TipoResiduo Tipo, string Caminho);
