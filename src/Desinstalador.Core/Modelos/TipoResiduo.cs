namespace Desinstalador.Core.Modelos;

/// <summary>Categoria do que sobrou no sistema depois de um programa ser removido.</summary>
public enum TipoResiduo
{
    Arquivo = 0,
    Pasta = 1,
    ChaveRegistro = 2,
    ValorRegistro = 3,
    Servico = 4,
    TarefaAgendada = 5,
    Atalho = 6,
}
