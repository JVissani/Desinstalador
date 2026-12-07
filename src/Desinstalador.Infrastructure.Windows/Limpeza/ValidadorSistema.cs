using Desinstalador.Core.Classificacao;

namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>
/// Regras de segurança para serviços e tarefas, compartilhadas por quem salva (backup) e por quem apaga (removedor).
/// Por que compartilhar: o que o removedor aceita TEM de ser algo que o backup soube salvar — senão haveria remoção sem backup.
/// </summary>
public static class ValidadorSistema
{
    private static readonly char[] Proibidos = { '\\', '/', '"', '<', '>', '|', '*', '?', ':' };

    /// <summary>Nome de serviço seguro para usar em caminho de registro e em linha de comando.</summary>
    public static bool NomeServicoValido(string? nome)
        => !string.IsNullOrWhiteSpace(nome)
           && nome.Length <= 256
           && nome.IndexOfAny(Proibidos) < 0
           && !nome.Any(char.IsControl)
           && nome[0] != '-';   // evita que o nome seja lido como opção pelo sc.exe

    /// <summary>
    /// Caminho de tarefa no formato "\Pasta\Tarefa". Recusa travessia ("..", "."), aspas, curingas e a raiz.
    /// </summary>
    public static bool CaminhoTarefaValido(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || caminho.Length > 512 || caminho[0] != '\\' || caminho.Length == 1)
        {
            return false;
        }

        if (caminho.Any(char.IsControl) || caminho.IndexOfAny(new[] { '/', '"', '<', '>', '|', '*', '?', ':' }) >= 0)
        {
            return false;
        }

        var partes = caminho.Split('\\', StringSplitOptions.None).Skip(1).ToArray();
        return partes.All(p => p.Length > 0 && p != "." && p != ".." && p.Trim() == p);
    }

    /// <summary>Tarefas internas do Windows (\Microsoft\Windows\...) nunca são removidas, nem a pasta "\Microsoft" inteira.</summary>
    public static bool TarefaDoSistema(string caminho)
    {
        var c = caminho.TrimEnd('\\');
        return c.Equals(@"\Microsoft", StringComparison.OrdinalIgnoreCase)
               || c.Equals(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase)
               || c.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Motivo para NÃO remover um serviço, ou null se pode. Usa o que está no registro (tipo e executável),
    /// não só o nome, porque o nome pode enganar.
    /// </summary>
    public static string? MotivoRecusaServico(long? tipo, string? imagePath, ProtecaoCaminhos protecao)
    {
        // Tipos 1 (driver do kernel), 2 (driver de sistema de arquivos) e 8 (reconhecedor): remover um driver
        // errado pode impedir o Windows de iniciar. Fica fora desta versão.
        if (tipo is 1 or 2 or 8)
        {
            return "É um driver do sistema (kernel/sistema de arquivos); drivers não são removidos por segurança.";
        }

        var executavel = ComandoUtil.ExtrairCaminhoExecutavel(imagePath);

        if (!string.IsNullOrEmpty(executavel)
            // Separamos "\" na mão: o caminho é do Windows mesmo quando o código roda (nos testes) em outro sistema.
            && executavel[(executavel.LastIndexOfAny(new[] { '\\', '/' }) + 1)..].Equals("svchost.exe", StringComparison.OrdinalIgnoreCase))
        {
            return "O serviço roda dentro do svchost.exe (serviço do Windows); não é removido.";
        }

        if (!string.IsNullOrEmpty(executavel) && protecao.EhProtegido(executavel))
        {
            return "O executável do serviço está em uma área protegida do sistema (ou o caminho é ambíguo); não é removido.";
        }

        return null;
    }
}
