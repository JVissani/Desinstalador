using Desinstalador.Core.Modelos;
using Desinstalador.Infrastructure.Windows.Registro;

namespace Desinstalador.Infrastructure.Windows.Limpeza;

/// <summary>Índice de um ponto de restauração (arquivo "manifesto.json"). Gravado POR ÚLTIMO: sem ele, o backup é incompleto.</summary>
public sealed class ManifestoBackup
{
    public int Versao { get; set; } = 1;

    public Guid Id { get; set; }

    public DateTimeOffset CriadoEm { get; set; }

    public string Descricao { get; set; } = string.Empty;

    public List<EntradaBackup> Entradas { get; set; } = new();
}

/// <summary>Um item salvo no backup.</summary>
public sealed class EntradaBackup
{
    public int Indice { get; set; }

    public TipoResiduo Tipo { get; set; }

    public string CaminhoOriginal { get; set; } = string.Empty;

    /// <summary>Se o item existia no momento do backup. Se não, não há o que restaurar.</summary>
    public bool Existia { get; set; }

    /// <summary>Só para tarefas agendadas: o item era uma PASTA de tarefas (cada arquivo salvo é uma tarefa dentro dela).</summary>
    public bool EhPastaDeTarefas { get; set; }

    /// <summary>Arquivos copiados (para Arquivo, Atalho e Pasta).</summary>
    public List<ArquivoSalvo> Arquivos { get; set; } = new();

    /// <summary>Subpastas (inclusive vazias) de uma Pasta, para recriar a estrutura exata.</summary>
    public List<string> Diretorios { get; set; } = new();

    /// <summary>Árvore de registro exportada (ChaveRegistro).</summary>
    public ChaveSalva? Chave { get; set; }

    /// <summary>Valor de registro exportado (ValorRegistro).</summary>
    public ValorRegistroSalvo? Valor { get; set; }
}

/// <summary>Um arquivo guardado no backup, com impressão digital para detectar corrupção antes de restaurar.</summary>
public sealed class ArquivoSalvo
{
    /// <summary>Caminho relativo à pasta original, sempre com "/" como separador.</summary>
    public string Relativo { get; set; } = string.Empty;

    public long Tamanho { get; set; }

    /// <summary>SHA-256 em hexadecimal.</summary>
    public string Sha256 { get; set; } = string.Empty;
}

/// <summary>Árvore de registro exportada.</summary>
public sealed class ChaveSalva
{
    public string Nome { get; set; } = string.Empty;

    public List<ValorRegistroSalvo> Valores { get; set; } = new();

    public List<ChaveSalva> Subchaves { get; set; } = new();
}

/// <summary>Falha ao criar o backup. A mensagem diz exatamente qual item causou o problema.</summary>
public sealed class FalhaBackupException : Exception
{
    public FalhaBackupException(string mensagem, Exception? interna = null)
        : base(mensagem, interna)
    {
    }
}
