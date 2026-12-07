using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Inicializacao;

/// <summary>De onde vem uma entrada de inicialização automática.</summary>
public enum OrigemInicializacao
{
    /// <summary>Valor em HKCU\...\Run (só o usuário atual).</summary>
    RegistroUsuario = 0,

    /// <summary>Valor em HKLM\...\Run (todos os usuários; alterar exige administrador).</summary>
    RegistroMaquina = 1,

    /// <summary>Valor em HKLM\SOFTWARE\WOW6432Node\...\Run (programas de 32 bits, todos os usuários).</summary>
    RegistroMaquina32 = 2,

    /// <summary>Arquivo na pasta Inicializar do usuário.</summary>
    PastaUsuario = 3,

    /// <summary>Arquivo na pasta Inicializar comum a todos (exige administrador).</summary>
    PastaComum = 4,
}

/// <summary>Um programa configurado para abrir junto com o Windows.</summary>
/// <param name="Id">Identificador estável: "origem|nome". É por ele que o gerenciador reencontra a entrada.</param>
/// <param name="Nome">Nome do valor do registro ou do arquivo na pasta.</param>
/// <param name="Comando">Linha de comando (registro) ou caminho do arquivo (pasta).</param>
/// <param name="CaminhoItem">Onde o item mora de verdade: "chave\nome" (registro) ou caminho do arquivo. É o que a remoção usa.</param>
/// <param name="Habilitada">Se vai realmente iniciar com o Windows (estado de "StartupApproved").</param>
/// <param name="Protegida">O executável fica numa área protegida do Windows: não pode ser desativado nem removido por este app.</param>
public sealed record EntradaInicializacao(
    string Id,
    string Nome,
    string Comando,
    OrigemInicializacao Origem,
    TipoResiduo TipoItem,
    string CaminhoItem,
    bool Habilitada,
    bool Protegida)
{
    /// <summary>Alterar entradas de todos os usuários exige administrador.</summary>
    public bool RequerAdministrador => Origem is OrigemInicializacao.RegistroMaquina or OrigemInicializacao.RegistroMaquina32 or OrigemInicializacao.PastaComum;

    /// <summary>Pode ser removida pela limpeza (tem backup e desfazer).</summary>
    public bool PodeRemover => !Protegida;
}
