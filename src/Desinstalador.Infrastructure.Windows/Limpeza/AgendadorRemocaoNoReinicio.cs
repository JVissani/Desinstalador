using System.ComponentModel;
using System.Runtime.InteropServices;
using Desinstalador.Infrastructure.Windows.Registro;

namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>
/// Remoção de arquivos EM USO: o Windows guarda uma lista de "apagar no próximo boot" e executa antes de qualquer
/// programa carregar (quando nada mais trava o arquivo). Esta interface esconde esse mecanismo.
/// </summary>
public interface IAgendadorRemocaoNoReinicio
{
    /// <summary>Pede ao Windows para apagar o arquivo (ou a pasta VAZIA) no próximo reinício. Exige administrador.</summary>
    void Agendar(string caminho);

    /// <summary>
    /// Cancela agendamentos de remoção do caminho e de tudo que estiver dentro dele. Devolve quantos cancelou.
    /// Necessário ao restaurar um backup: sem isto, o que foi restaurado seria apagado de novo no reinício.
    /// </summary>
    int CancelarSob(string caminho);
}

/// <summary>
/// Implementação real. Agendar usa a API oficial (MoveFileEx com DELAY_UNTIL_REBOOT), que grava em
/// HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\PendingFileRenameOperations. Cancelar edita esse mesmo valor.
/// </summary>
public sealed class AgendadorRemocaoWindows : IAgendadorRemocaoNoReinicio
{
    internal const string ChaveSessionManager = @"HKLM\SYSTEM\CurrentControlSet\Control\Session Manager";
    internal const string ValorPendentes = "PendingFileRenameOperations";

    // O Windows grava os caminhos com este prefixo ("caminho NT").
    private const string PrefixoNt = @"\??\";
    private const uint MoveFileDelayUntilReboot = 0x4;

    private readonly IRegistroEscrita _registro;

    public AgendadorRemocaoWindows(IRegistroEscrita registro) => _registro = registro;

    public void Agendar(string caminho)
    {
        // Segundo parâmetro nulo + DELAY_UNTIL_REBOOT = "apagar no próximo boot".
        if (!MoveFileEx(caminho, null, MoveFileDelayUntilReboot))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"Não foi possível agendar a remoção de '{caminho}' para o reinício.");
        }
    }

    public int CancelarSob(string caminho)
    {
        var valor = _registro.LerValores(ChaveSessionManager)
            .FirstOrDefault(v => v.Nome.Equals(ValorPendentes, StringComparison.OrdinalIgnoreCase));
        if (valor?.Linhas is not { Length: > 0 } linhas)
        {
            return 0;
        }

        var alvo = caminho.TrimEnd('\\');
        var restantes = new List<string>();
        var cancelados = 0;

        // O valor é uma lista de PARES: origem, destino. Destino vazio = "apagar a origem".
        // Só tocamos em pares de exclusão do nosso caminho; renomeações e entradas de outros programas ficam como estão.
        for (var i = 0; i + 1 < linhas.Length; i += 2)
        {
            var origem = linhas[i];
            var destino = linhas[i + 1];

            if (destino.Length == 0 && EstaSob(origem, alvo))
            {
                cancelados++;
                continue;
            }

            restantes.Add(origem);
            restantes.Add(destino);
        }

        if (cancelados == 0)
        {
            return 0;
        }

        if (restantes.Count == 0)
        {
            _registro.ExcluirValor(ChaveSessionManager, ValorPendentes);
        }
        else
        {
            _registro.DefinirValor(ChaveSessionManager, valor with { Linhas = restantes.ToArray() });
        }

        return cancelados;
    }

    private static bool EstaSob(string origemNt, string alvo)
    {
        var origem = (origemNt.StartsWith(PrefixoNt, StringComparison.Ordinal) ? origemNt[PrefixoNt.Length..] : origemNt).TrimEnd('\\');
        return origem.Equals(alvo, StringComparison.OrdinalIgnoreCase)
               || origem.StartsWith(alvo + "\\", StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string existente, string? novo, uint flags);
}
