using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Desinstalador.Infrastructure.Windows.Elevado;

/// <summary>
/// Segurança do pipe no Windows. Duas camadas independentes:
///  1) ACL do pipe: o Windows nem deixa conectar quem não está na lista (e recusa acesso pela rede);
///  2) autorização por pedido: o serviço confere de novo QUEM é o cliente antes de executar.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class AutorizadorPipeWindows : IAutorizadorPipe
{
    private readonly HashSet<string> _sidsPermitidos;

    public AutorizadorPipeWindows(OpcoesElevado opcoes)
    {
        _sidsPermitidos = new HashSet<string>(opcoes.UsuariosPermitidos, StringComparer.OrdinalIgnoreCase);
    }

    public bool Autorizar(NamedPipeServerStream pipe)
    {
        try
        {
            // Executa o bloco "como o cliente" para descobrir a identidade dele (token de identificação).
            var permitido = false;
            pipe.RunAsClient(() =>
            {
                using var identidade = WindowsIdentity.GetCurrent();
                var sid = identidade.User?.Value;

                // Administrador ELEVADO (token completo) ou usuário explicitamente autorizado na instalação.
                permitido = (sid is not null && _sidsPermitidos.Contains(sid))
                            || new WindowsPrincipal(identidade).IsInRole(WindowsBuiltInRole.Administrator);
            });

            return permitido;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return false;   // na dúvida, recusa
        }
    }
}

[SupportedOSPlatform("windows")]
public static class FabricaPipeWindows
{
    /// <summary>Cria uma instância do pipe com a ACL: SYSTEM e Administradores (controle total), usuários autorizados (ler/escrever) e rede negada.</summary>
    public static NamedPipeServerStream Criar(OpcoesElevado opcoes, bool primeiraInstancia)
    {
        var seguranca = new PipeSecurity();

        seguranca.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        seguranca.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        seguranca.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));

        foreach (var sid in opcoes.UsuariosPermitidos)
        {
            // ReadWrite apenas: o cliente não pode alterar a ACL do pipe nem criar instâncias.
            seguranca.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(sid), PipeAccessRights.ReadWrite, AccessControlType.Allow));
        }

        // FirstPipeInstance: falha se OUTRO processo já criou o pipe com este nome — evita que um programa
        // qualquer se passe pelo serviço. (Vale só para a primeira instância; as demais herdam o dono.)
        var opcoesPipe = PipeOptions.Asynchronous | (primeiraInstancia ? PipeOptions.FirstPipeInstance : PipeOptions.None);

        return NamedPipeServerStreamAcl.Create(
            opcoes.NomePipe,
            PipeDirection.InOut,
            opcoes.MaximoConexoes + 1,
            PipeTransmissionMode.Byte,
            opcoesPipe,
            inBufferSize: 64 * 1024,
            outBufferSize: 64 * 1024,
            seguranca);
    }
}

[SupportedOSPlatform("windows")]
public static class ProtecaoPastaBackup
{
    /// <summary>
    /// Deixa a pasta de backups só com SYSTEM e Administradores. Por quê: o serviço restaura o que está lá COMO SYSTEM;
    /// se um usuário comum pudesse gravar nessa pasta, poderia forjar um backup para escrever onde quisesse.
    /// </summary>
    public static void Aplicar(string pasta)
    {
        Directory.CreateDirectory(pasta);

        var seguranca = new DirectorySecurity();
        seguranca.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);   // corta heranças do ProgramData

        const InheritanceFlags heranca = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        seguranca.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, heranca, PropagationFlags.None, AccessControlType.Allow));
        seguranca.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, heranca, PropagationFlags.None, AccessControlType.Allow));

        new DirectoryInfo(pasta).SetAccessControl(seguranca);
    }
}
