using System.Text.Json;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E5-4: os modulos JS da busca rodando DENTRO do WebView2 real (import dinamico na pagina do viewer): o validador de <c>definirOcorrencias</c> do lado do
/// viewer (espelho do C#) e o casador puro de <c>busca.js</c> (acento, caixa, ligatura, hifen, prefixo, palavras curtas). Sem documento aberto.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class OcorrenciasJsTests(AmbienteDoViewer amb) : IClassFixture<AmbienteDoViewer>
{
    private async Task<JsonElement> ValidarAsync(string mensagemJson) =>
        await amb.JsAsync($"(async () => {{ const p = await import('./protocolo.js'); return p.validarComando({mensagemJson}); }})()");

    private static string Definir(string dados, string v = "1") => "{v:" + v + ",tipo:'definirOcorrencias',dados:" + dados + "}";

    [FatoDoViewer]
    public async Task O_viewer_aceita_o_definirOcorrencias_valido_e_o_limpar()
    {
        var ok = await ValidarAsync(Definir("{termos:['virtude','a alma'],prefixoNoUltimoTermo:true,atual:{pagina:7,ordemNaPagina:3}}"));
        Assert.True(ok.GetProperty("ok").GetBoolean());
        Assert.Equal("definirOcorrencias", ok.GetProperty("tipo").GetString());
        Assert.Equal(3, ok.GetProperty("dados").GetProperty("atual").GetProperty("ordemNaPagina").GetInt32());

        Assert.True((await ValidarAsync(Definir("{termos:['x'],prefixoNoUltimoTermo:false}"))).GetProperty("ok").GetBoolean());
        Assert.True((await ValidarAsync("{v:1,tipo:'limparOcorrencias'}")).GetProperty("ok").GetBoolean());
        Assert.True((await ValidarAsync("{v:1,tipo:'limparOcorrencias',dados:{}}")).GetProperty("ok").GetBoolean());
        Assert.True((await ValidarAsync(Definir("{termos:['" + new string('a', 200) + "'],prefixoNoUltimoTermo:false}"))).GetProperty("ok").GetBoolean());
    }

    [FatoDoViewer]
    public async Task O_viewer_recusa_o_hostil_o_de_versao_errada_e_o_que_passa_dos_limites()
    {
        string[] hostis =
        [
            Definir("{termos:[],prefixoNoUltimoTermo:false}"),
            Definir("{termos:['a','b','c','d','e','f','g','h','i','j','k','l','m'],prefixoNoUltimoTermo:false}"),
            Definir("{termos:['" + new string('a', 201) + "'],prefixoNoUltimoTermo:false}"),
            Definir("{termos:['   '],prefixoNoUltimoTermo:false}"),
            Definir("{termos:[''],prefixoNoUltimoTermo:false}"),
            Definir("{termos:['a\\u0000b'],prefixoNoUltimoTermo:false}"),
            Definir("{termos:['a\\nb'],prefixoNoUltimoTermo:false}"),
            Definir("{termos:['a\\ud800b'],prefixoNoUltimoTermo:false}"),
            Definir("{termos:[1],prefixoNoUltimoTermo:false}"),
            Definir("{termos:[null],prefixoNoUltimoTermo:false}"),
            Definir("{termos:[{}],prefixoNoUltimoTermo:false}"),
            Definir("{termos:'virtude',prefixoNoUltimoTermo:false}"),
            Definir("{prefixoNoUltimoTermo:false}"),
            Definir("{termos:['a']}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:'sim'}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,extra:1}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,atual:null}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,atual:{pagina:0,ordemNaPagina:1}}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,atual:{pagina:1,ordemNaPagina:0}}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,atual:{pagina:1,ordemNaPagina:100001}}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,atual:{pagina:1.5,ordemNaPagina:1}}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,atual:{pagina:1}}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false,atual:{pagina:1,ordemNaPagina:1,x:2}}"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false}", v: "2"),
            Definir("{termos:['a'],prefixoNoUltimoTermo:false}", v: "0"),
            "{v:1,tipo:'definirOcorrencias'}",
            "{v:1,tipo:'limparOcorrencias',dados:{x:1}}",
            "{v:1,tipo:'limparOcorrencias',dados:[]}",
        ];

        foreach (var h in hostis)
        {
            var r = await ValidarAsync(h);
            Assert.False(r.GetProperty("ok").GetBoolean(), "deveria recusar: " + h);
        }
    }

    [FatoDoViewer]
    public async Task O_validador_do_evento_ocorrenciaMarcada_confere_com_o_do_host()
    {
        async Task<bool> Ok(string corpo) => (await amb.JsAsync($"(async () => {{ const p = await import('./protocolo.js'); return p.validarOcorrenciaMarcada({corpo}).ok; }})()")).GetBoolean();

        Assert.True(await Ok("{pagina:4,ordemNaPagina:2,achada:true}"));
        Assert.True(await Ok("{pagina:1000000,ordemNaPagina:100000,achada:false}"));
        Assert.False(await Ok("{pagina:0,ordemNaPagina:2,achada:true}"));
        Assert.False(await Ok("{pagina:4,ordemNaPagina:0,achada:true}"));
        Assert.False(await Ok("{pagina:4,ordemNaPagina:100001,achada:true}"));
        Assert.False(await Ok("{pagina:4,ordemNaPagina:2,achada:'sim'}"));
        Assert.False(await Ok("{pagina:4,ordemNaPagina:2}"));
        Assert.False(await Ok("{pagina:4,ordemNaPagina:2,achada:true,texto:'trecho'}"));
        Assert.False(await Ok("null"));
    }

    // ---------- busca.js (puro) ----------

    /// <summary>Quantas ocorrencias da consulta o casador acha no texto (com '\n' onde a camada de texto tem fim de linha), e os trechos originais.</summary>
    private async Task<string[]> AcharAsync(string texto, string termosJs, bool prefixo = false)
    {
        var js = $$"""
            (async () => {
              const b = await import('./busca.js');
              const texto = {{JsonSerializer.Serialize(texto)}};
              const partes = b.prepararConsulta({{termosJs}}, {{(prefixo ? "true" : "false")}});
              return b.acharOcorrencias(b.tokenizar(texto), partes).map((o) => (o.curta ? '~' : '') + texto.slice(o.i, o.f));
            })()
            """;
        return [.. (await amb.JsAsync(js)).EnumerateArray().Select(e => e.GetString()!)];
    }

    [FatoDoViewer]
    public async Task Casador_ignora_acento_caixa_e_liga_as_ligaturas_como_o_indice()
    {
        Assert.Equal(["ação", "AÇÃO", "Acao"], await AcharAsync("ação, AÇÃO e Acao", "['acao']"));
        Assert.Equal(["coração"], await AcharAsync("o coração bate", "['CORAÇÃO']"));
        Assert.Equal(["ﬁnal"], await AcharAsync("o ﬁnal do ﬂuxo", "['final']"));            // ligatura U+FB01 no texto
        Assert.Equal(["naïve"], await AcharAsync("naïve idea", "['naive']"));
        Assert.Equal(["Łódź"], await AcharAsync("cidade Łódź", "['lodz']"));
        Assert.Empty(await AcharAsync("virtudes", "['virtude']"));                           // palavra inteira (sem prefixo)
        Assert.Equal(["virtudes"], await AcharAsync("virtudes", "['virtude']", prefixo: true));
    }

    [FatoDoViewer]
    public async Task Casador_dobra_as_11_letras_da_dobra_v2_no_texto_e_nos_termos_como_o_indice()
    {
        Assert.Equal(["Søren"], await AcharAsync("o Søren veio", "['soren']"));
        Assert.Equal(["soren"], await AcharAsync("o soren veio", "['SØREN']"));
        Assert.Equal(["Łukasz"], await AcharAsync("Łukasz", "['lukasz']"));
        Assert.Equal(["Ħamrun"], await AcharAsync("Ħamrun", "['hamrun']"));
        Assert.Equal(["Đorđe"], await AcharAsync("Đorđe", "['dorde']"));
        Assert.Equal(["Ŧ"], await AcharAsync("a Ŧ b", "['t']"));
        Assert.Equal(["ı"], await AcharAsync("a ı b", "['i']"));
    }

    [FatoDoViewer]
    public async Task Acento_de_letra_grega_e_cirilica_nao_e_tirado_como_no_SQLite()
    {
        // remove_diacritics 2 do unicode61 so tira o acento de letra latina: a, e, i com tonos e a, e com trema ou breve ficam como estao.
        Assert.Empty(await AcharAsync("άλφα", "['αλφα']"));
        Assert.Equal(["άλφα"], await AcharAsync("άλφα", "['άλφα']"));
        Assert.Equal(["ΆΛΦΑ"], await AcharAsync("ΆΛΦΑ", "['άλφα']"));                       // a caixa continua nao contando
        Assert.Empty(await AcharAsync("война", "['воина']"));                                // i breve
        Assert.Equal(["война"], await AcharAsync("война", "['ВОЙНА']"));
        Assert.Empty(await AcharAsync("ёлка", "['елка']"));
        Assert.Equal(["ЁЛКА"], await AcharAsync("ЁЛКА", "['ёлка']"));
        Assert.Equal(["coração"], await AcharAsync("coração", "['coracao']"));              // o latim continua sem acento
    }

    [FatoDoViewer]
    public async Task A_dobra_v2_do_JS_e_a_do_NormalizadorDeTexto_do_C_sao_a_mesma()
    {
        (string De, string Para)[] esperada =
        [
            ("ø", "o"), ("Ø", "O"), ("ł", "l"), ("Ł", "L"), ("đ", "d"), ("Đ", "D"), ("ħ", "h"), ("Ħ", "H"), ("ŧ", "t"), ("Ŧ", "T"), ("ı", "i"),
        ];

        var doJs = (await amb.JsAsync("(async () => { const b = await import('./busca.js'); return [...b.DOBRA_V2.entries()]; })()"))
            .EnumerateArray().Select(e => (De: e[0].GetString()!, Para: e[1].GetString()!)).ToArray();
        Assert.Equal(11, doJs.Length);
        Assert.Equal(esperada.OrderBy(p => p.De, StringComparer.Ordinal), doJs.OrderBy(p => p.De, StringComparer.Ordinal));

        var normalizador = new Alexandria.Application.Extracao.NormalizadorDeTexto();
        foreach (var (de, para) in esperada)
        {
            Assert.Equal(para, normalizador.Normalizar(de)); // o C# dobra, caixa preservada
            var token = (await amb.JsAsync($"(async () => {{ const b = await import('./busca.js'); return b.tokenizar({JsonSerializer.Serialize(de)}).map((x) => x.t); }})()"))
                .EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.Equal([para.ToLowerInvariant()], token); // o JS tokeniza para a mesma letra (em minuscula)
        }

        // letras parecidas que NENHUM dos dois dobra: ficam como estao
        foreach (var fora in new[] { "ð", "þ", "ß", "æ", "œ" })
        {
            Assert.Equal(fora, normalizador.Normalizar(fora));
            var token = (await amb.JsAsync($"(async () => {{ const b = await import('./busca.js'); return b.tokenizar({JsonSerializer.Serialize(fora)}).map((x) => x.t); }})()"))
                .EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.Equal([fora], token);
        }
    }

    [FatoDoViewer]
    public async Task Casador_junta_a_palavra_partida_por_hifen_de_fim_de_linha_e_nao_a_do_meio_da_linha()
    {
        Assert.Equal(["mamí-\nfero"], await AcharAsync("o mamí-\nfero grande", "['mamifero']"));
        Assert.Equal(["mamí- \n fero"], await AcharAsync("o mamí- \n fero grande", "['mamifero']"));
        Assert.Empty(await AcharAsync("o mamí-fero grande", "['mamifero']"));               // hifen sem quebra: como no indice, nao junta
        Assert.Empty(await AcharAsync("o mamí-\nFero grande", "['mamifero']"));             // proxima letra maiuscula: nao e continuacao
        Assert.Equal(["con­cre­to"], await AcharAsync("o con­cre­to aqui", "['concreto']"));   // hifen suave some sem separar
    }

    [FatoDoViewer]
    public async Task Casador_trata_frase_prefixo_so_no_ultimo_e_palavras_curtas_em_busca_de_varias_palavras()
    {
        Assert.Equal(["virtude moral"], await AcharAsync("a virtude moral e a moral virtude", "['virtude moral']"));
        Assert.Equal(["virtude", "~a", "virtude"], await AcharAsync("virtude e a virtude", "['virtude', 'a']"));
        // palavra curta junto de outra: marcada com "~" (nao contornada), mas conta para a pagina casar
        Assert.Equal(["~a", "virtude", "~a"], await AcharAsync("a virtude e a alma", "['a', 'virtude']"));
        Assert.Empty(await AcharAsync("so a alma", "['a', 'virtude']"));                    // AND: sem "virtude" a pagina nao casa
        // o prefixo vale so para o ultimo termo
        Assert.Empty(await AcharAsync("virtudes e alma", "['virtude', 'alma']", prefixo: true));
        Assert.Equal(["virtude", "almas"], await AcharAsync("virtude e almas", "['virtude', 'alma']", prefixo: true));
    }

    [FatoDoViewer]
    public async Task Ocorrencias_sobrepostas_de_termos_diferentes_viram_uma_so()
    {
        Assert.Equal(["virtude moral"], await AcharAsync("virtude moral", "['virtude moral', 'moral']"));
    }
}
