namespace Desinstalador.Core.Desinstalacao;

/// <summary>Significado de um código de saída de desinstalador.</summary>
/// <param name="Sucesso">Se a remoção deve ser considerada bem-sucedida.</param>
/// <param name="PrecisaReiniciar">Se é preciso reiniciar o Windows.</param>
/// <param name="JaRemovido">Se o produto já não estava instalado (não há o que verificar depois).</param>
/// <param name="Mensagem">Texto legível em português.</param>
public sealed record InterpretacaoSaida(bool Sucesso, bool PrecisaReiniciar, bool JaRemovido, string Mensagem);

/// <summary>Traduz o código de saída do desinstalador em um resultado compreensível.</summary>
public static class InterpretadorCodigoSaida
{
    public static InterpretacaoSaida Interpretar(TipoDesinstalador tipo, int codigo)
    {
        if (codigo == 0)
        {
            return new(true, false, false, "Desinstalador concluído com sucesso.");
        }

        // Códigos do Windows Installer (documentados pela Microsoft).
        if (tipo == TipoDesinstalador.WindowsInstaller)
        {
            return codigo switch
            {
                3010 => new(true, true, false, "Remoção concluída; é necessário reiniciar o Windows."),
                1641 => new(true, true, false, "Remoção concluída; o Windows será reiniciado."),
                1605 => new(true, false, true, "O produto já não estava instalado."),
                1602 => new(false, false, false, "A remoção foi cancelada."),
                1618 => new(false, false, false, "Outra instalação ou remoção está em andamento; tente novamente depois."),
                1603 => new(false, false, false, "Erro fatal durante a remoção (código 1603)."),
                _ => new(false, false, false, $"O Windows Installer terminou com o código {codigo}."),
            };
        }

        // Códigos genéricos do Windows (valem para qualquer processo).
        return codigo switch
        {
            1223 => new(false, false, false, "Operação cancelada: a permissão de administrador (UAC) foi negada."),
            740 => new(false, false, false, "O desinstalador exige permissão de administrador."),
            _ => new(false, false, false, $"O desinstalador terminou com o código {codigo}."),
        };
    }
}
