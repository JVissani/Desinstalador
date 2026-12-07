using System.Text.Json;
using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Extensoes;
using Microsoft.Extensions.Logging;

namespace Desinstalador.Infrastructure.Windows.Extensoes;

/// <summary>Onde procurar. Parametrizado para testar com pastas temporárias.</summary>
public sealed record OpcoesExtensoes
{
    /// <summary>Pastas "User Data" dos navegadores baseados em Chromium.</summary>
    public IReadOnlyList<(Navegador Navegador, string Pasta)> RaizesChromium { get; init; } = Padrao();

    /// <summary>Pasta "Profiles" do Firefox.</summary>
    public string? PastaPerfisFirefox { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mozilla", "Firefox", "Profiles");

    private static IReadOnlyList<(Navegador, string)> Padrao()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new[]
        {
            (Navegador.Chrome, Path.Combine(local, "Google", "Chrome", "User Data")),
            (Navegador.Edge, Path.Combine(local, "Microsoft", "Edge", "User Data")),
            (Navegador.Brave, Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data")),
        };
    }
}

/// <summary>
/// Lê as extensões diretamente das pastas dos navegadores (manifestos e arquivos de preferências). SOMENTE LEITURA.
/// </summary>
/// <remarks>
/// POR QUE só listar (e não remover): o Chrome/Edge/Brave protegem as preferências com um código de integridade (MAC);
/// apagar a pasta da extensão ou editar esses arquivos faz o navegador acusar corrupção, reinstalar ou redefinir configurações.
/// O jeito confiável de remover é pela própria página de extensões do navegador, que o app abre para o usuário.
/// Falhas: um perfil ou extensão ilegível é ignorado e registrado; nunca derruba a lista.
/// </remarks>
public sealed class LeitorExtensoesNavegador : IProvedorExtensoes
{
    private readonly OpcoesExtensoes _opcoes;
    private readonly ILogger<LeitorExtensoesNavegador> _log;

    public LeitorExtensoesNavegador(OpcoesExtensoes opcoes, ILogger<LeitorExtensoesNavegador> log)
    {
        _opcoes = opcoes;
        _log = log;
    }

    public Task<IReadOnlyList<ExtensaoNavegador>> ListarAsync(CancellationToken cancelamento = default)
        => Task.Run<IReadOnlyList<ExtensaoNavegador>>(() => Listar(cancelamento), cancelamento);

    private List<ExtensaoNavegador> Listar(CancellationToken ct)
    {
        var lista = new List<ExtensaoNavegador>();

        foreach (var (navegador, raiz) in _opcoes.RaizesChromium)
        {
            ct.ThrowIfCancellationRequested();
            LerChromium(lista, navegador, raiz, ct);
        }

        if (!string.IsNullOrEmpty(_opcoes.PastaPerfisFirefox))
        {
            LerFirefox(lista, _opcoes.PastaPerfisFirefox, ct);
        }

        return lista
            .OrderBy(e => e.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(e => e.Navegador)
            .ToList();
    }

    // ------------------------------------------------------------------ Chromium (Chrome, Edge, Brave)

    private void LerChromium(List<ExtensaoNavegador> lista, Navegador navegador, string raiz, CancellationToken ct)
    {
        if (!Directory.Exists(raiz))
        {
            return;
        }

        IEnumerable<string> perfis;
        try
        {
            // Perfis são as pastas que têm "Extensions": "Default", "Profile 1"... (evita "System Profile", caches etc.).
            perfis = Directory.EnumerateDirectories(raiz).Where(p => Directory.Exists(Path.Combine(p, "Extensions"))).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning(ex, "Extensões: não foi possível ler {Raiz}", raiz);
            return;
        }

        foreach (var pastaPerfil in perfis)
        {
            ct.ThrowIfCancellationRequested();
            var perfil = Path.GetFileName(pastaPerfil);
            var estados = LerEstadosChromium(pastaPerfil);

            foreach (var pastaExtensao in SubpastasSeguras(Path.Combine(pastaPerfil, "Extensions")))
            {
                var id = Path.GetFileName(pastaExtensao);
                var extensao = LerExtensaoChromium(navegador, perfil, id, pastaExtensao, estados);
                if (extensao is not null)
                {
                    lista.Add(extensao);
                }
            }
        }
    }

    private ExtensaoNavegador? LerExtensaoChromium(Navegador navegador, string perfil, string id, string pastaExtensao, Dictionary<string, bool> estados)
    {
        try
        {
            // Pode haver várias versões lado a lado (a antiga fica até o navegador limpar): usamos a mais nova.
            var pastaVersao = SubpastasSeguras(pastaExtensao)
                .OrderByDescending(p => ChaveVersao(Path.GetFileName(p)))
                .FirstOrDefault(p => File.Exists(Path.Combine(p, "manifest.json")));
            if (pastaVersao is null)
            {
                return null;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(pastaVersao, "manifest.json")));
            var raiz = doc.RootElement;

            var permissoes = new List<string>();
            AdicionarTextos(raiz, "permissions", permissoes);
            AdicionarTextos(raiz, "host_permissions", permissoes);
            // Manifesto v2 mistura sites e permissões em "permissions"; "optional_*" não conta (o usuário precisa conceder depois).

            var nome = Traduzir(Texto(raiz, "name"), pastaVersao, Texto(raiz, "default_locale")) ?? id;
            var descricao = Traduzir(Texto(raiz, "description"), pastaVersao, Texto(raiz, "default_locale"));

            return new ExtensaoNavegador(
                navegador, perfil, id, nome, Texto(raiz, "version"), descricao, permissoes,
                // Sem registro de estado = ativada (padrão do navegador).
                !estados.TryGetValue(id, out var ativada) || ativada,
                AvaliadorRiscoExtensao.Avaliar(permissoes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _log.LogDebug(ex, "Extensões: ignorada {Id} em {Perfil}", id, perfil);
            return null;
        }
    }

    /// <summary>Lê "Secure Preferences" e "Preferences": extensions.settings.&lt;id&gt;.state (1 ativada, 0 desativada).</summary>
    private Dictionary<string, bool> LerEstadosChromium(string pastaPerfil)
    {
        var estados = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var arquivo in new[] { "Secure Preferences", "Preferences" })
        {
            try
            {
                var caminho = Path.Combine(pastaPerfil, arquivo);
                if (!File.Exists(caminho))
                {
                    continue;
                }

                using var doc = JsonDocument.Parse(File.ReadAllText(caminho));
                if (doc.RootElement.TryGetProperty("extensions", out var ext)
                    && ext.TryGetProperty("settings", out var configuracoes)
                    && configuracoes.ValueKind == JsonValueKind.Object)
                {
                    foreach (var item in configuracoes.EnumerateObject())
                    {
                        if (item.Value.ValueKind == JsonValueKind.Object
                            && item.Value.TryGetProperty("state", out var estado)
                            && estado.ValueKind == JsonValueKind.Number)
                        {
                            estados[item.Name] = estado.GetInt32() != 0;
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _log.LogDebug(ex, "Extensões: preferências ilegíveis em {Pasta}", pastaPerfil);
            }
        }

        return estados;
    }

    /// <summary>Resolve "__MSG_chave__" lendo _locales/&lt;idioma&gt;/messages.json (idioma padrão, depois en e en_US).</summary>
    private static string? Traduzir(string? texto, string pastaVersao, string? idiomaPadrao)
    {
        if (texto is null || !texto.StartsWith("__MSG_", StringComparison.Ordinal) || !texto.EndsWith("__", StringComparison.Ordinal))
        {
            return texto;
        }

        var chave = texto[6..^2];
        foreach (var idioma in new[] { idiomaPadrao, "en", "en_US" }.Where(i => !string.IsNullOrEmpty(i)).Distinct())
        {
            try
            {
                var arquivo = Path.Combine(pastaVersao, "_locales", idioma!, "messages.json");
                if (!File.Exists(arquivo))
                {
                    continue;
                }

                using var doc = JsonDocument.Parse(File.ReadAllText(arquivo));
                // As chaves das mensagens não diferenciam maiúsculas de minúsculas.
                foreach (var m in doc.RootElement.EnumerateObject())
                {
                    if (string.Equals(m.Name, chave, StringComparison.OrdinalIgnoreCase)
                        && m.Value.TryGetProperty("message", out var mensagem))
                    {
                        return mensagem.GetString();
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // tenta o próximo idioma
            }
        }

        return null;   // chamador cai para o Id
    }

    // ------------------------------------------------------------------ Firefox

    private void LerFirefox(List<ExtensaoNavegador> lista, string pastaPerfis, CancellationToken ct)
    {
        if (!Directory.Exists(pastaPerfis))
        {
            return;
        }

        foreach (var pastaPerfil in SubpastasSeguras(pastaPerfis))
        {
            ct.ThrowIfCancellationRequested();
            var arquivo = Path.Combine(pastaPerfil, "extensions.json");
            if (!File.Exists(arquivo))
            {
                continue;
            }

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(arquivo));
                if (!doc.RootElement.TryGetProperty("addons", out var addons) || addons.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                var perfil = Path.GetFileName(pastaPerfil);
                foreach (var addon in addons.EnumerateArray())
                {
                    // Só extensões que o USUÁRIO instalou ("app-profile"); as do sistema/do próprio Firefox ficam de fora.
                    if (Texto(addon, "type") != "extension" || Texto(addon, "location") != "app-profile")
                    {
                        continue;
                    }

                    var permissoes = new List<string>();
                    if (addon.TryGetProperty("userPermissions", out var up))
                    {
                        AdicionarTextos(up, "permissions", permissoes);
                        AdicionarTextos(up, "origins", permissoes);
                    }

                    var nome = addon.TryGetProperty("defaultLocale", out var loc) ? Texto(loc, "name") : null;
                    var id = Texto(addon, "id") ?? "?";
                    var ativa = !addon.TryGetProperty("active", out var a) || a.ValueKind != JsonValueKind.False;

                    lista.Add(new ExtensaoNavegador(
                        Navegador.Firefox, perfil, id, nome ?? id, Texto(addon, "version"),
                        addon.TryGetProperty("defaultLocale", out var l2) ? Texto(l2, "description") : null,
                        permissoes, ativa, AvaliadorRiscoExtensao.Avaliar(permissoes)));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _log.LogWarning(ex, "Extensões: não foi possível ler {Arquivo}", arquivo);
            }
        }
    }

    // ------------------------------------------------------------------ utilidades

    private static string? Texto(JsonElement elemento, string propriedade)
        => elemento.ValueKind == JsonValueKind.Object
           && elemento.TryGetProperty(propriedade, out var v)
           && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static void AdicionarTextos(JsonElement elemento, string propriedade, List<string> destino)
    {
        if (elemento.ValueKind == JsonValueKind.Object
            && elemento.TryGetProperty(propriedade, out var lista)
            && lista.ValueKind == JsonValueKind.Array)
        {
            // Permissões podem ser objetos em alguns manifestos; guardamos só as que são texto.
            destino.AddRange(lista.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!));
        }
    }

    private IEnumerable<string> SubpastasSeguras(string pasta)
    {
        try
        {
            // Links não são seguidos: uma junção dentro da pasta de extensões não deve levar a leitura para fora dela.
            return new DirectoryInfo(pasta).EnumerateDirectories()
                .Where(d => !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .Select(d => d.FullName)
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.LogDebug(ex, "Extensões: pasta ilegível {Pasta}", pasta);
            return Array.Empty<string>();
        }
    }

    /// <summary>"1.10.2_0" -> (1,10,2,0), para a versão 1.10 vir depois da 1.9.</summary>
    private static (int, int, int, int) ChaveVersao(string texto)
    {
        var partes = new int[4];
        var pedacos = texto.Split(new[] { '.', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < 4 && i < pedacos.Length; i++)
        {
            partes[i] = int.TryParse(new string(pedacos[i].TakeWhile(char.IsDigit).ToArray()), out var n) ? n : 0;
        }

        return (partes[0], partes[1], partes[2], partes[3]);
    }
}
