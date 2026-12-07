namespace Desinstalador.Core.Classificacao;

/// <summary>
/// Verificação pública de áreas protegidas, para quem EXECUTA remoções repetir a checagem do classificador.
/// </summary>
/// <remarks>
/// Defesa em profundidade: o classificador já marca como "Protegido", mas o objeto <c>ItemResidual</c> pode ser
/// criado por qualquer código (um bug, um arquivo adulterado). Quem apaga NÃO confia no nível recebido e confere de novo.
/// </remarks>
public sealed class ProtecaoCaminhos
{
    private readonly PoliticaCaminhosProtegidos _politica;

    public ProtecaoCaminhos(OpcoesClassificacao? opcoes = null)
    {
        _politica = new PoliticaCaminhosProtegidos(opcoes ?? OpcoesClassificacao.Padrao);
    }

    /// <summary>Verdadeiro para áreas críticas, caminhos de rede, vazios e caminhos ambíguos ("..", "PROGRA~1", "\\?\").</summary>
    public bool EhProtegido(string? caminho)
        => string.IsNullOrWhiteSpace(caminho) || _politica.EhProtegido(caminho);
}
