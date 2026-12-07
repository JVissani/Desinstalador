namespace Desinstalador.Core.Modelos;

/// <summary>De onde veio a informação do programa instalado.</summary>
public enum OrigemPrograma
{
    /// <summary>Entrada comum da chave "Uninstall" do registro (instaladores EXE: Inno, NSIS etc.).</summary>
    RegistroWin32 = 0,

    /// <summary>Instalado pelo Windows Installer (.msi); o comando de remoção usa o msiexec.</summary>
    WindowsInstaller = 1,

    /// <summary>Aplicativo da Microsoft Store (UWP/MSIX); a remoção usa o PackageManager.</summary>
    LojaMicrosoft = 2,
}
