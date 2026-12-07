using Desinstalador.Core.Abstracoes;
using Desinstalador.Core.Modelos;

namespace Desinstalador.Core.Classificacao;

/// <summary>
/// Decide o que é resto do programa e o quão seguro é removê-lo, somando evidências em uma pontuação.
/// </summary>
/// <remarks>
/// RACIOCÍNIO (por que pontuação e não regras do tipo "se/senão"):
/// nenhuma evidência isolada é confiável — o nome pode coincidir com outro programa, e a editora é
/// compartilhada entre produtos. Somar evidências independentes e aplicar limiares dá resultados graduais
/// (Seguro / Moderado / Avançado) e é fácil de ajustar, pois os pesos ficam em <see cref="OpcoesClassificacao"/>.
///
/// ORDEM DAS DECISÕES:
///  1) Área protegida do Windows → nível Protegido e fim. Nenhuma pontuação pode "liberar" isso.
///  2) Soma das evidências positivas (local de instalação, chave própria, nome, editora).
///  3) Penalidade se o item parece de OUTRO programa instalado.
///  4) Pontuação → nível pelos limiares; abaixo do mínimo o candidato é descartado.
/// </remarks>
public sealed class ClassificadorResiduos : IClassificadorResiduos
{
    private readonly OpcoesClassificacao _opcoes;
    private readonly PoliticaCaminhosProtegidos _politica;

    public ClassificadorResiduos(OpcoesClassificacao? opcoes = null)
    {
        _opcoes = opcoes ?? OpcoesClassificacao.Padrao;
        _politica = new PoliticaCaminhosProtegidos(_opcoes);
    }

    /// <inheritdoc />
    public ItemResidual? Classificar(ContextoClassificacao contexto, CandidatoResiduo candidato)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(candidato);

        // Sem caminho não há o que avaliar (e comparar "vazio" com nomes geraria falsos positivos).
        if (string.IsNullOrWhiteSpace(candidato.Caminho))
        {
            return null;
        }

        // 1) Barreira de segurança: vem ANTES de qualquer pontuação.
        if (_politica.EhProtegido(candidato.Caminho))
        {
            return Montar(candidato, NivelSeguranca.Protegido, 0,
                new[] { "Área protegida do sistema: nunca será removida." });
        }

        // 1b) Observado pelo monitor: o instalador do programa criou este item. Não precisamos somar pistas por nome;
        // a pontuação fica abaixo de 100 só para ordenar depois dos itens que o próprio programa declarou.
        if (candidato.ConfirmadoPeloMonitor)
        {
            return Montar(candidato, NivelSeguranca.Seguro, 95,
                new[] { "Foi criado pela instalação deste programa (observado pelo monitor de instalações)." });
        }

        var alvo = contexto.Alvo;
        var motivos = new List<string>();
        var pontos = 0;

        var trechosCandidato = PoliticaCaminhosProtegidos.Segmentar(candidato.Caminho, manterUnidade: true);
        var parteVariavel = _politica.ParteVariavel(candidato.Caminho);

        // Executável citado em serviços/entradas de inicialização (aspas e argumentos são descartados).
        var executavel = ComandoUtil.ExtrairCaminhoExecutavel(candidato.Detalhe);
        var trechosDetalhe = executavel is null ? null : PoliticaCaminhosProtegidos.Segmentar(executavel, manterUnidade: true);
        var localDoAlvo = LocalConfiavel(alvo);
        var detalheNoLocalDoAlvo = trechosDetalhe is not null && localDoAlvo is not null && IniciaCom(trechosDetalhe, localDoAlvo);

        // 2a) Evidência mais forte: a informação vem do próprio programa.
        var dentroDoLocalDoAlvo = EstaDentroDoLocalConfiavel(trechosCandidato, alvo);
        if (dentroDoLocalDoAlvo)
        {
            pontos += _opcoes.PesoLocalInstalacao;
            motivos.Add("Está dentro da pasta de instalação do programa.");
        }
        else if (EhChaveDesinstalacaoDoAlvo(trechosCandidato, alvo))
        {
            // A chave "Uninstall\Foo" que sobra depois de remover o Foo é, por definição, dele.
            pontos += _opcoes.PesoLocalInstalacao;
            motivos.Add("É a entrada de desinstalação do próprio programa.");
        }
        else if (detalheNoLocalDoAlvo)
        {
            // Serviços e entradas de inicialização: o que importa é ONDE está o executável que eles chamam.
            pontos += _opcoes.PesoLocalInstalacao;
            motivos.Add("O executável chamado fica na pasta de instalação do programa.");
        }

        // 2b) Nome do programa nos trechos "variáveis" do caminho.
        var nomeNormalizado = Normalizar(alvo.Nome);
        var trechosNormalizados = parteVariavel.Select(Normalizar).ToArray();

        if (nomeNormalizado.Length >= _opcoes.MinimoCaracteresIgualdade
            && trechosNormalizados.Any(t => t == nomeNormalizado))
        {
            pontos += _opcoes.PesoNomeExato;
            motivos.Add($"O nome do programa ('{alvo.Nome}') aparece exatamente no caminho.");
        }
        else if (nomeNormalizado.Length >= _opcoes.MinimoCaracteresParcial
                 && trechosNormalizados.Any(t => t.Contains(nomeNormalizado, StringComparison.Ordinal)))
        {
            pontos += _opcoes.PesoNomeParcial;
            motivos.Add($"O caminho contém o nome do programa ('{alvo.Nome}').");
        }

        // 2c) Editora: evidência fraca, pois vale para TODOS os produtos dela.
        var editoraNormalizada = Normalizar(alvo.Editora);
        if (editoraNormalizada.Length >= _opcoes.MinimoCaracteresIgualdade)
        {
            var igual = trechosNormalizados.Any(t => t == editoraNormalizada);
            var contem = !igual
                         && editoraNormalizada.Length >= _opcoes.MinimoCaracteresParcial
                         && trechosNormalizados.Any(t => t.Contains(editoraNormalizada, StringComparison.Ordinal));

            if (igual || contem)
            {
                pontos += _opcoes.PesoEditora;
                motivos.Add($"Corresponde à editora ('{alvo.Editora}'); pode ser compartilhado com outros produtos dela.");
            }
        }

        // 3) Pertence a um vizinho? Então reduzimos a confiança.
        var vizinho = ProcurarOutroProprietario(contexto, trechosCandidato, trechosDetalhe, trechosNormalizados, nomeNormalizado, dentroDoLocalDoAlvo || detalheNoLocalDoAlvo);
        if (vizinho is not null)
        {
            pontos -= _opcoes.PenalidadeOutroPrograma;
            motivos.Add($"Parece pertencer a outro programa instalado ('{vizinho.Nome}').");
        }

        pontos = Math.Clamp(pontos, 0, 100);

        // 4) Pontuação → nível. Abaixo do mínimo: não é resto, não mostramos.
        NivelSeguranca nivel;
        if (pontos >= _opcoes.LimiarSeguro)
        {
            nivel = NivelSeguranca.Seguro;
        }
        else if (pontos >= _opcoes.LimiarModerado)
        {
            nivel = NivelSeguranca.Moderado;
        }
        else if (pontos >= _opcoes.LimiarAvancado)
        {
            nivel = NivelSeguranca.Avancado;
        }
        else
        {
            return null;
        }

        return Montar(candidato, nivel, pontos, motivos);
    }

    /// <inheritdoc />
    public IReadOnlyList<ItemResidual> ClassificarLote(ContextoClassificacao contexto, IEnumerable<CandidatoResiduo> candidatos)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(candidatos);

        // Deduplicamos pelo caminho normalizado: o varredor pode achar o mesmo item por rotas diferentes
        // (ex.: via pasta de instalação E via AppData) e o usuário não deve vê-lo duas vezes.
        // Se houver duplicata, vale a avaliação de MAIOR pontuação.
        var melhoresPorChave = new Dictionary<string, ItemResidual>(StringComparer.Ordinal);

        foreach (var candidato in candidatos)
        {
            var item = Classificar(contexto, candidato);
            if (item is null)
            {
                continue;
            }

            var chave = $"{item.Tipo}|{string.Join('\\', PoliticaCaminhosProtegidos.Segmentar(item.Caminho, manterUnidade: true)).ToLowerInvariant()}";

            if (!melhoresPorChave.TryGetValue(chave, out var existente) || item.Pontuacao > existente.Pontuacao)
            {
                melhoresPorChave[chave] = item;
            }
        }

        // Ordem de exibição: mais seguro primeiro, depois maior pontuação, depois caminho (estável e previsível).
        return melhoresPorChave.Values
            .OrderBy(i => i.Nivel)
            .ThenByDescending(i => i.Pontuacao)
            .ThenBy(i => i.Caminho, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private ItemResidual Montar(CandidatoResiduo candidato, NivelSeguranca nivel, int pontos, IReadOnlyList<string> motivos)
        => new(candidato.Tipo, candidato.Caminho, nivel, pontos, motivos, DeveVirMarcado(nivel));

    /// <summary>Protegido nunca vem marcado, independentemente da configuração.</summary>
    private bool DeveVirMarcado(NivelSeguranca nivel)
        => nivel != NivelSeguranca.Protegido
           && (int)nivel <= (int)_opcoes.NivelMaximoSelecaoAutomatica;

    private string Normalizar(string? texto) => NormalizadorTexto.Normalizar(texto, _opcoes.PalavrasIgnoradas);

    private bool EstaDentroDoLocalConfiavel(string[] trechosCandidato, ProgramaInstalado programa)
    {
        var trechosLocal = _politica.LocalConfiavel(programa);
        return trechosLocal is not null && IniciaCom(trechosCandidato, trechosLocal);
    }

    private string[]? LocalConfiavel(ProgramaInstalado programa) => _politica.LocalConfiavel(programa);

    private static bool EhChaveDesinstalacaoDoAlvo(string[] trechosCandidato, ProgramaInstalado alvo)
    {
        if (string.IsNullOrWhiteSpace(alvo.ChaveRegistro))
        {
            return false;
        }

        var chave = PoliticaCaminhosProtegidos.Segmentar(alvo.ChaveRegistro, manterUnidade: true);
        return chave.Length == trechosCandidato.Length && IniciaCom(trechosCandidato, chave);
    }

    /// <summary>
    /// Procura outro programa instalado que seja dono provável do item:
    ///  (a) o item está dentro da pasta de instalação de OUTRO programa (e não na do alvo); ou
    ///  (b) algum trecho é exatamente o nome de outro programa cujo nome é diferente do alvo.
    /// </summary>
    private ProgramaInstalado? ProcurarOutroProprietario(
        ContextoClassificacao contexto,
        string[] trechosCandidato,
        string[]? trechosDetalhe,
        string[] trechosNormalizados,
        string nomeNormalizadoDoAlvo,
        bool dentroDoLocalDoAlvo)
    {
        foreach (var outro in contexto.OutrosProgramas)
        {
            if (string.Equals(outro.Id, contexto.Alvo.Id, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var nomeDoOutro = Normalizar(outro.Nome);

            // Mesmo nome normalizado (ex.: versões x86 e x64 do mesmo programa): não é "vizinho",
            // senão os dois se penalizariam mutuamente.
            if (nomeDoOutro.Length == 0 || nomeDoOutro == nomeNormalizadoDoAlvo)
            {
                continue;
            }

            if (!dentroDoLocalDoAlvo)
            {
                var localDoOutro = LocalConfiavel(outro);
                if (localDoOutro is not null
                    && (IniciaCom(trechosCandidato, localDoOutro)
                        || (trechosDetalhe is not null && IniciaCom(trechosDetalhe, localDoOutro))))
                {
                    return outro;
                }
            }

            if (nomeDoOutro.Length >= _opcoes.MinimoCaracteresIgualdade && trechosNormalizados.Any(t => t == nomeDoOutro))
            {
                return outro;
            }
        }

        return null;
    }

    private static bool IniciaCom(string[] trechos, string[] prefixo)
    {
        if (prefixo.Length > trechos.Length)
        {
            return false;
        }

        for (var i = 0; i < prefixo.Length; i++)
        {
            if (!string.Equals(trechos[i], prefixo[i], StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}
