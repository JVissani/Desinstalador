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
/// Para valores de registro, o caminho da chave + "\" + nome do valor.
/// Para serviços e tarefas agendadas, o nome do item.
/// </param>
/// <param name="Detalhe">
/// Informação extra que ajuda a decidir: o comando de um serviço (ImagePath) ou o dado de uma entrada de inicialização.
/// Permite saber se o executável aponta para a pasta de instalação do programa.
/// </param>
/// <param name="ConfirmadoPeloMonitor">
/// true quando o item vem de um perfil do monitor de instalações: foi OBSERVADO sendo criado pelo instalador do programa.
/// É a evidência mais forte que existe (não depende de adivinhar pelo nome), mas não libera área protegida.
/// </param>
public sealed record CandidatoResiduo(TipoResiduo Tipo, string Caminho, string? Detalhe = null, bool ConfirmadoPeloMonitor = false);
