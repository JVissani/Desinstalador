namespace Desinstalador.Core.Modelos;

/// <summary>Arquitetura do programa. Importa porque x86 e x64 usam locais diferentes do registro.</summary>
public enum ArquiteturaPrograma
{
    Desconhecida = 0,
    X86 = 1,
    X64 = 2,
    Arm64 = 3,
}
