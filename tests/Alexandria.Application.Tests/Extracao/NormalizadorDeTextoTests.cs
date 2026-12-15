using System.Text;
using Alexandria.Application.Extracao;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>
/// Regras de ARCHITECTURE 4.6 e PoC-2 A4/A8.5, uma a uma, mais a ordem em que valem. Cada teste diz qual regra prova.
/// </summary>
public class NormalizadorDeTextoTests
{
    private readonly NormalizadorDeTexto _n = new();

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   \t\r\n  ", "")]
    [InlineData("texto simples", "texto simples")]
    public void Vazio_nulo_ou_so_espaco_vira_texto_curto_sem_lancar(string? entrada, string esperado)
    {
        Assert.Equal(esperado, _n.Normalizar(entrada));
    }

    [Fact]
    public void Passo_1_FFFE_marca_de_hifen_do_PDFium_e_removida_e_junta_a_palavra()
    {
        // PoC-2 A4 item 2: o PDFium poe U+FFFE no lugar do hifen de quebra e, na amostra, sem quebra de linha depois.
        Assert.Equal("felizmente coragem", _n.Normalizar("fe\uFFFElizmente co\uFFFEragem"));
    }

    [Fact]
    public void Passo_1_FFFE_antes_de_uma_quebra_de_linha_leva_a_quebra_junto()
    {
        Assert.Equal("mamifero", _n.Normalizar("mami\uFFFE\r\nfero"));
        Assert.Equal("mamifero", _n.Normalizar("mami\uFFFE  \n  fero"));
        Assert.Equal("mamifero", _n.Normalizar("mami\u00AD\nfero"));
    }

    [Fact]
    public void Passo_1_FFFE_sem_quebra_nao_engole_os_espacos_que_vem_depois()
    {
        Assert.Equal("a b", _n.Normalizar("a\uFFFE b"));
    }

    [Fact]
    public void Passo_1_FFFE_e_FFFF_nao_fazem_Normalize_lancar_regressao_do_achado_2()
    {
        // string.Normalize lanca ArgumentException se U+FFFE ficar no texto (PoC-2 achado 2): a ordem da regra e o que protege.
        Assert.Throws<ArgumentException>(() => "a\uFFFEb".Normalize());
        Assert.Equal("ab", _n.Normalizar("a\uFFFEb"));
        Assert.Equal("ab", _n.Normalizar("a\uFFFFb"));
    }

    [Fact]
    public void Passo_1_hifen_condicional_U00AD_e_removido()
    {
        Assert.Equal("informacao", _n.Normalizar("infor\u00ADma\u00AD\u00ADcao"));
    }

    [Fact]
    public void Passo_1_substituicao_U_FFFD_e_removida()
    {
        // Pedido do E5-1: o texto que vai ao indice nao tem U+FFFD.
        var saida = _n.Normalizar("a\uFFFDb \uFFFD\uFFFD c");
        Assert.DoesNotContain('\uFFFD', saida);
        Assert.Equal("ab c", saida);
    }

    [Fact]
    public void Passo_1_NUL_e_controles_C0_e_C1_sao_removidos_mas_tab_e_quebras_viram_espaco()
    {
        Assert.Equal("ab", _n.Normalizar("a\0b"));
        Assert.Equal("ab", _n.Normalizar("a\u0001\u0002\u001Fb\u007F"));
        Assert.Equal("ab", _n.Normalizar("a\u0080\u0090\u0095\u009Fb"));
        Assert.Equal("a b c d", _n.Normalizar("a\tb\fc\vd"));
    }

    [Fact]
    public void Passo_1_substitutos_soltos_e_nao_caracteres_sao_removidos_sem_lancar()
    {
        Assert.Equal("ab", _n.Normalizar("a\uD800b"));
        Assert.Equal("ab", _n.Normalizar("a\uDC00b"));
        Assert.Equal("ab", _n.Normalizar("a\uFDD0\uFDEFb"));
        Assert.Equal("ab", _n.Normalizar("a\uD83F\uDFFEb")); // U+1FFFE, nao-caractere fora do plano basico
        Assert.Equal("a\U0001F600b", _n.Normalizar("a\U0001F600b")); // emoji (par valido) fica
    }

    [Fact]
    public void Passo_1_invisiveis_ZWSP_WORD_JOINER_e_BOM_somem()
    {
        Assert.Equal("ab", _n.Normalizar("a\u200Bb\u2060\uFEFF"));
    }

    [Fact]
    public void Passo_2_NFC_compoe_acentos_decompostos()
    {
        var decomposto = "a\u0301o\u0303 c\u0327";
        Assert.Equal("\u00E1\u00F5 \u00E7", _n.Normalizar(decomposto));
    }

    [Fact]
    public void Passo_2_NFC_e_nao_NFKC_ordinal_e_fracao_ficam()
    {
        Assert.Equal("n\u00BA 1\u00BD", _n.Normalizar("n\u00BA 1\u00BD"));
    }

    [Theory]
    [InlineData("\uFB00", "ff")]
    [InlineData("\uFB01", "fi")]
    [InlineData("\uFB02", "fl")]
    [InlineData("\uFB03", "ffi")]
    [InlineData("\uFB04", "ffl")]
    [InlineData("\uFB05", "st")]
    [InlineData("\uFB06", "st")]
    public void Passo_3_ligaduras_viram_letras_comuns(string ligadura, string esperado)
    {
        Assert.Equal("o " + esperado + "a", _n.Normalizar("o " + ligadura + "a"));
    }

    [Fact]
    public void Passo_3_ligadura_seguida_de_acento_combinante_continua_idempotente()
    {
        var uma = _n.Normalizar("\uFB01\u0301x");
        Assert.Equal(uma, _n.Normalizar(uma));
    }

    [Fact]
    public void Passo_4_aspas_C1_viram_aspas_ASCII()
    {
        // PoC-2 A4 item 6: 60 a 185 por livro em Da Terra a Lua.
        Assert.Equal("'oi' \"ola\"", _n.Normalizar("\u0091oi\u0092 \u0093ola\u0094"));
    }

    [Theory]
    [InlineData("mam\u00ED-\nfero", "mam\u00EDfero")]
    [InlineData("mam\u00ED-\r\nfero", "mam\u00EDfero")]
    [InlineData("mam\u00ED- \n  fero", "mam\u00EDfero")]
    [InlineData("mam\u00ED\u2010\nfero", "mam\u00EDfero")]
    [InlineData("mam\u00ED-\u2028fero", "mam\u00EDfero")]
    public void Passo_5_hifenizacao_letra_hifen_quebra_minuscula_e_desfeita(string entrada, string esperado)
    {
        Assert.Equal(esperado, _n.Normalizar(entrada));
    }

    [Theory]
    [InlineData("Brasil-\nFran\u00E7a", "Brasil- Fran\u00E7a")] // seguinte maiuscula: hifen de verdade
    [InlineData("2020-\n2021", "2020- 2021")] // antes do hifen nao ha letra
    [InlineData("tudo - \nfim", "tudo - fim")] // hifen solto, nao colado numa letra
    [InlineData("sem-hifen no meio", "sem-hifen no meio")]
    [InlineData("termina-\n\nParagrafo", "termina- Paragrafo")] // paragrafo novo
    public void Passo_5_hifen_que_nao_e_de_quebra_de_palavra_fica(string entrada, string esperado)
    {
        Assert.Equal(esperado, _n.Normalizar(entrada));
    }

    [Fact]
    public void Passo_5_composto_legitimo_quebrado_na_linha_tambem_junta_limitacao_aceita_da_PoC_2()
    {
        Assert.Equal("guardachuva", _n.Normalizar("guarda-\nchuva"));
    }

    [Fact]
    public void Passo_6_quebras_e_espacos_repetidos_viram_um_espaco_e_as_pontas_sao_aparadas()
    {
        Assert.Equal("a b c d", _n.Normalizar("  a \r\n\r\n b\u00A0\u00A0c\u2003d \n"));
    }

    [Fact]
    public void Nao_cola_letras_espacadas_nem_exclui_cabecalho_nem_faz_stemming_fora_do_MVP()
    {
        // ARCHITECTURE 4.6 linhas 7 a 9: ficam de fora no MVP.
        Assert.Equal("G E N E B R A", _n.Normalizar("G E N E B R A"));
        Assert.Equal("A REPUBLICA 62", _n.Normalizar("A REPUBLICA\n62"));
        Assert.Equal("informa\u00E7\u00F5es", _n.Normalizar("informa\u00E7\u00F5es"));
    }

    [Fact]
    public void Caixa_e_acentos_nao_sao_tocados_isso_e_do_tokenizador_do_FTS5()
    {
        Assert.Equal("Ali\u00F3cha CORA\u00C7\u00C3O", _n.Normalizar("Ali\u00F3cha  CORA\u00C7\u00C3O"));
    }

    [Fact]
    public void Versao_do_normalizador_e_um_inteiro_positivo_igual_a_constante()
    {
        Assert.Equal(NormalizadorDeTexto.Versao, _n.VersaoDoNormalizador);
        Assert.True(_n.VersaoDoNormalizador >= 1);
    }

    [Fact]
    public void Texto_enorme_e_normalizado_em_tempo_razoavel_e_sem_perder_palavras()
    {
        var pagina = string.Join("\r\n", Enumerable.Repeat("palavra\uFFFEmente " + new string('x', 70), 5_000));
        var relogio = System.Diagnostics.Stopwatch.StartNew();

        var saida = _n.Normalizar(pagina);

        Assert.True(relogio.ElapsedMilliseconds < 5_000, $"demorou {relogio.ElapsedMilliseconds} ms");
        Assert.Equal(5_000, saida.Split(' ', StringSplitOptions.RemoveEmptyEntries).Count(p => p == "palavramente"));
    }

    [Fact]
    public void Todo_ponto_de_codigo_Unicode_sozinho_ou_cercado_nunca_lanca_e_a_saida_e_valida()
    {
        var invalidos = new List<string>();
        for (var ponto = 0; ponto <= 0x10FFFF; ponto++)
        {
            if (ponto is >= 0xD800 and <= 0xDFFF)
            {
                // Substitutos soltos, em todas as posicoes.
                foreach (var texto in new[] { $"{(char)ponto}", $"a{(char)ponto}", $"{(char)ponto}a", $"a{(char)ponto}b" })
                {
                    Conferir(texto, invalidos);
                }

                continue;
            }

            var s = char.ConvertFromUtf32(ponto);
            Conferir(s, invalidos);
            Conferir("a" + s + "\u0301b", invalidos);
        }

        Assert.True(invalidos.Count == 0, "Saida invalida ou excecao para: " + string.Join(", ", invalidos.Take(20)));

        void Conferir(string texto, List<string> falhas)
        {
            try
            {
                var saida = _n.Normalizar(texto);
                if (!SaidaEhValida(saida))
                {
                    falhas.Add(Descrever(texto));
                }
            }
            catch (Exception e)
            {
                falhas.Add(Descrever(texto) + " -> " + e.GetType().Name);
            }
        }
    }

    internal static bool SaidaEhValida(string saida)
    {
        foreach (var rune in saida.EnumerateRunes())
        {
            var v = rune.Value;
            // Sem substituto solto (EnumerateRunes os devolve como U+FFFD), sem nao-caractere, sem controle, sem U+FFFD, sem marcas de hifen.
            if (v == 0xFFFD || v == 0xAD || (v & 0xFFFE) == 0xFFFE || v is >= 0xFDD0 and <= 0xFDEF || Rune.IsControl(rune))
            {
                return false;
            }
        }

        return !saida.Contains("  ", StringComparison.Ordinal) && saida == saida.Trim();
    }

    private static string Descrever(string texto) => string.Join(' ', texto.Select(c => "U+" + ((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
}
