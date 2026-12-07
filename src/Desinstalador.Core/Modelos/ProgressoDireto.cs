namespace Desinstalador.Core.Modelos;

/// <summary>
/// <see cref="IProgress{T}"/> que chama o método NA HORA, na thread de quem reportou (o <c>Progress&lt;T&gt;</c> padrão
/// agenda a chamada em outro momento, o que perde a ordem em testes e no servidor). Quem usar precisa ser thread-safe
/// ou trocar de thread por conta própria (a interface faz isso com o contexto de UI).
/// </summary>
public sealed class ProgressoDireto<T> : IProgress<T>
{
    private readonly Action<T> _acao;

    public ProgressoDireto(Action<T> acao) => _acao = acao;

    public void Report(T valor) => _acao(valor);
}
