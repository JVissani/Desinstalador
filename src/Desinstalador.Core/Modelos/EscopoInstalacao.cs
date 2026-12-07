namespace Desinstalador.Core.Modelos;

/// <summary>Para quem o programa foi instalado. Define se a remoção exige privilégio de administrador.</summary>
public enum EscopoInstalacao
{
    /// <summary>Instalado para todos os usuários (HKLM) → remover exige administrador.</summary>
    Maquina = 0,

    /// <summary>Instalado só para o usuário atual (HKCU) → não exige administrador.</summary>
    Usuario = 1,
}
