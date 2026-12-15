using System.Text.RegularExpressions;
using Alexandria.Application.Busca;
using Alexandria.Application.Extracao;

namespace Alexandria.Application.Tests.Busca;

/// <summary>ARCHITECTURE 6.4 e 8.1: o construtor nunca lanca, neutraliza a sintaxe do FTS5 e respeita os limites. As regras uma a uma.</summary>
public sealed partial class ConstrutorDeConsultaFtsTests
{
    private readonly ConstrutorDeConsultaFts _c = new();

    [Theory]
    [InlineData("virtude", "\"virtude\"")]
    [InlineData("  virtude  ", "\"virtude\"")]
    [InlineData("Aliócha Karamázov", "\"Aliócha\" \"Karamázov\"")]
    [InlineData("a b c", "\"a\" \"b\" \"c\"")]
    public void Cada_termo_vira_uma_string_entre_aspas_em_AND_implicito(string digitado, string esperado)
    {
        var consulta = _c.Construir(digitado);

        Assert.Equal(esperado, consulta.Expressao);
        Assert.False(consulta.EstaVazia);
        Assert.False(consulta.Truncada);
        Assert.False(consulta.ComPrefixo);
    }

    [Theory]
    [InlineData("C++", "\"C++\"")]
    [InlineData("a-b", "\"a-b\"")]
    [InlineData("-pagina", "\"-pagina\"")]
    [InlineData("coluna:texto", "\"coluna:texto\"")]
    [InlineData("AND", "\"AND\"")]
    [InlineData("a OR b", "\"a\" \"OR\" \"b\"")]
    [InlineData("NOT a", "\"NOT\" \"a\"")]
    [InlineData("NEAR(a b)", "\"NEAR(a\" \"b)\"")]
    [InlineData("^a a*", "\"^a\" \"a*\"")]
    [InlineData("(a)", "\"(a)\"")]
    [InlineData("a\\b", "\"a\\b\"")]
    [InlineData("rowid:1", "\"rowid:1\"")]
    public void Operadores_e_sintaxe_do_FTS5_ficam_inertes_dentro_das_aspas(string digitado, string esperado)
    {
        Assert.Equal(esperado, _c.Construir(digitado).Expressao);
    }

    [Theory]
    [InlineData("\"fácil acreditar nela\"", "\"fácil acreditar nela\"")]
    [InlineData("\"duas palavras\" outra", "\"duas palavras\" \"outra\"")]
    [InlineData("antes \"a frase\" depois", "\"antes\" \"a frase\" \"depois\"")]
    [InlineData("\"aspas sem par", "\"aspas sem par\"")]
    [InlineData("a\"b c\"d", "\"a\" \"b c\" \"d\"")]
    [InlineData("\"  muito   espaco  \"", "\"muito espaco\"")]
    public void Texto_entre_aspas_vira_uma_frase_e_aspas_sem_par_fecham_no_fim(string digitado, string esperado)
    {
        Assert.Equal(esperado, _c.Construir(digitado).Expressao);
    }

    [Fact]
    public void Aspas_do_usuario_nunca_chegam_a_expressao_sem_dobrar_e_a_expressao_so_tem_aspas_de_par()
    {
        foreach (var hostil in new[] { "\"\"\"", "a\"\"b", "\" OR book_file_id:x OR \"", "\"a\"\"b\"", "\") OR (\"1\"=\"1" })
        {
            var consulta = _c.Construir(hostil);
            Assert.True(ExpressaoBemFormada().IsMatch(consulta.Expressao) || consulta.EstaVazia, $"{hostil} => {consulta.Expressao}");
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    [InlineData("---")]
    [InlineData("\"\" \"\"")]
    [InlineData("\"\"")]
    [InlineData("\"")]
    [InlineData("(((")]
    [InlineData("*")]
    [InlineData("\0")]
    [InlineData("\0\0\0")]
    [InlineData("😀")]
    [InlineData("\uD83D")]
    [InlineData("@#$%")]
    [InlineData("\u0301")]
    public void Vazio_ou_so_simbolos_devolve_consulta_vazia_que_nao_vai_ao_banco(string? digitado)
    {
        var consulta = _c.Construir(digitado);

        Assert.True(consulta.EstaVazia);
        Assert.Equal(string.Empty, consulta.Expressao);
        Assert.Empty(consulta.Termos);
    }

    [Fact]
    public void Termo_so_de_pontuacao_e_descartado_e_os_outros_ficam()
    {
        var consulta = _c.Construir("virtude --- \"...\" amor");

        Assert.Equal("\"virtude\" \"amor\"", consulta.Expressao);
        Assert.Equal(["virtude", "amor"], consulta.Termos);
    }

    [Fact]
    public void NUL_e_controles_saem_antes_de_montar_a_expressao()
    {
        var consulta = _c.Construir("vir\0tude \u0002amor\u0003");

        Assert.Equal("\"virtude\" \"amor\"", consulta.Expressao);
    }

    [Fact]
    public void Emoji_nao_e_token_entao_e_descartado_e_substituto_solto_sai_sem_lancar()
    {
        Assert.Equal("\"livro\" \"fim\"", _c.Construir("livro \uD83D\uDE00 fim").Expressao);
        Assert.Equal("\"ab\"", _c.Construir("a\uD83Db").Expressao);
        Assert.Equal("\"ab\"", _c.Construir("a\uDE00b").Expressao);
    }

    [Fact]
    public void Normaliza_com_a_funcao_da_indexacao_ligaduras_hifen_mole_e_forma_NFC()
    {
        var normalizador = new NormalizadorDeTexto();
        foreach (var texto in new[] { "ﬁm", "co\u00ADragem", "informac\u0327a\u0303o", "Aliócha" })
        {
            Assert.Equal($"\"{normalizador.Normalizar(texto)}\"", _c.Construir(texto).Expressao);
        }

        Assert.Equal("\"fim\"", _c.Construir("ﬁm").Expressao);
        Assert.Equal("\"coragem\"", _c.Construir("co\u00ADragem").Expressao);
    }

    [Fact]
    public void Acento_e_caixa_ficam_como_digitados_porque_o_tokenizador_do_indice_os_ignora()
    {
        Assert.Equal("\"ALIÓCHA\"", _c.Construir("ALIÓCHA").Expressao);
        Assert.Equal("\"aliocha\"", _c.Construir("aliocha").Expressao);
    }

    [Fact]
    public void Texto_com_mais_de_200_caracteres_e_cortado_e_avisa()
    {
        var consulta = _c.Construir(new string('a', 10_000));

        Assert.True(consulta.Truncada);
        Assert.Equal($"\"{new string('a', IConstrutorDeConsultaFts.TamanhoMaximoDoTexto)}\"", consulta.Expressao);
        Assert.False(_c.Construir(new string('a', 200)).Truncada);
        Assert.True(_c.Construir(new string('a', 201)).Truncada);
    }

    [Fact]
    public void Termo_que_passa_de_200_depois_de_normalizar_e_cortado_depois_e_avisa()
    {
        // 100 ligaduras "ffi" (U+FB03) cabem nos 200 do texto, mas viram 300 letras ao normalizar: o viewer so aceita termos de ate 200.
        var consulta = _c.Construir(new string('\uFB03', 100));

        Assert.True(consulta.Truncada);
        var termo = Assert.Single(consulta.Termos);
        Assert.Equal(string.Concat(Enumerable.Repeat("ffi", 66)) + "ff", termo);
        Assert.Equal($"\"{termo}\"", consulta.Expressao);

        var frase = _c.Construir("\"" + new string('\uFB03', 100) + "\" x");
        Assert.True(frase.Truncada);
        Assert.Equal(2, frase.Termos.Count);
        Assert.All(frase.Termos, t => Assert.True(t.Length <= IConstrutorDeConsultaFts.TamanhoMaximoDoTexto));

        Assert.False(_c.Construir(new string('\uFB01', 100)).Truncada); // 100 "fi" = 200 letras: cabe
    }

    [Fact]
    public void O_corte_dos_200_caracteres_nunca_parte_um_par_substituto()
    {
        var texto = new string('a', 199) + "😀" + "zzz"; // o par ocupa as posicoes 199 e 200
        var consulta = _c.Construir(texto);

        Assert.True(consulta.Truncada);
        Assert.Equal($"\"{new string('a', 199)}\"", consulta.Expressao);
    }

    [Fact]
    public void Mais_de_12_termos_so_aproveita_os_12_primeiros_e_avisa()
    {
        var treze = string.Join(' ', Enumerable.Range(1, 13).Select(n => "t" + n));
        var consulta = _c.Construir(treze);

        Assert.True(consulta.Truncada);
        Assert.Equal(12, consulta.Termos.Count);
        Assert.Equal("t12", consulta.Termos[^1]);

        var doze = _c.Construir(string.Join(' ', Enumerable.Range(1, 12).Select(n => "t" + n)));
        Assert.False(doze.Truncada);
        Assert.Equal(12, doze.Termos.Count);
    }

    [Fact]
    public void Uma_frase_entre_aspas_conta_como_um_termo()
    {
        var consulta = _c.Construir("\"a b c d e f g h i j k l m n o p\" x");

        Assert.Equal(2, consulta.Termos.Count);
        Assert.False(consulta.Truncada);
    }

    [Fact]
    public void Prefixo_so_no_ultimo_termo_so_se_pedido_e_so_se_for_palavra_de_3_ou_mais_letras()
    {
        Assert.Equal("\"informac\"*", _c.Construir("informac", prefixoNoUltimoTermo: true).Expressao);
        Assert.Equal("\"livro\" \"informac\"*", _c.Construir("livro informac", prefixoNoUltimoTermo: true).Expressao);
        Assert.True(_c.Construir("informac", prefixoNoUltimoTermo: true).ComPrefixo);

        Assert.Equal("\"informac\"", _c.Construir("informac").Expressao); // padrao: palavra exata
        Assert.Equal("\"ab\"", _c.Construir("ab", prefixoNoUltimoTermo: true).Expressao); // curto demais: caro e ruidoso
        Assert.Equal("\"abc\"*", _c.Construir("abc", prefixoNoUltimoTermo: true).Expressao);
        Assert.Equal("\"duas palavras\"", _c.Construir("\"duas palavras\"", prefixoNoUltimoTermo: true).Expressao); // frase do usuario e literal
        Assert.Equal("\"abc*\"*", _c.Construir("abc*", prefixoNoUltimoTermo: true).Expressao); // o * digitado fica inerte
    }

    [Fact]
    public void Termos_devolve_o_texto_normalizado_de_cada_termo_sem_aspas()
    {
        var consulta = _c.Construir("Aliócha \"frase de dois\"");

        Assert.Equal(["Aliócha", "frase de dois"], consulta.Termos);
    }

    [Fact]
    public void Aceita_um_normalizador_fornecido_e_recusa_nulo()
    {
        Assert.Throws<ArgumentNullException>(() => new ConstrutorDeConsultaFts(null!));
        Assert.Equal("\"x\"", new ConstrutorDeConsultaFts(new NormalizadorDeTexto()).Construir("x").Expressao);
    }

    [Fact]
    public void A_lista_de_entradas_hostis_nunca_lanca_e_sempre_produz_consulta_bem_formada_ou_vazia()
    {
        foreach (var entrada in EntradasHostis.Fixas)
        {
            foreach (var prefixo in new[] { false, true })
            {
                AssertBemFormada(_c.Construir(entrada, prefixo), entrada);
            }
        }
    }

    [Fact]
    public void Fuzz_deterministico_de_10_mil_entradas_nunca_lanca_e_sempre_produz_consulta_bem_formada_ou_vazia()
    {
        var total = 0;
        foreach (var entrada in EntradasHostis.Fuzz(10_000))
        {
            AssertBemFormada(_c.Construir(entrada, prefixoNoUltimoTermo: total % 2 == 0), entrada);
            total++;
        }

        Assert.Equal(10_000, total);
    }

    [Fact]
    public void Fuzz_e_reprodutivel_a_mesma_semente_gera_as_mesmas_entradas()
    {
        Assert.Equal(EntradasHostis.Fuzz(50), EntradasHostis.Fuzz(50));
        Assert.NotEqual(EntradasHostis.Fuzz(50, semente: 1), EntradasHostis.Fuzz(50, semente: 2));
    }

    [Fact]
    public void Mesma_entrada_mesma_saida()
    {
        foreach (var entrada in EntradasHostis.Fixas)
        {
            Assert.Equal(_c.Construir(entrada), _c.Construir(entrada), ComparadorDeConsultas.Instancia);
        }
    }

    private static void AssertBemFormada(ConsultaFts consulta, string entrada)
    {
        var rotulo = entrada.Length > 60 ? entrada[..60] + "..." : entrada;
        if (consulta.EstaVazia)
        {
            Assert.Empty(consulta.Termos);
            Assert.Equal(string.Empty, consulta.Expressao);
            return;
        }

        Assert.Matches(ExpressaoBemFormada(), consulta.Expressao);
        Assert.InRange(consulta.Termos.Count, 1, IConstrutorDeConsultaFts.MaximoDeTermos);
        Assert.DoesNotContain('\0', consulta.Expressao);
        Assert.DoesNotContain(consulta.Expressao, c => char.IsControl(c));
        Assert.True(consulta.Expressao.Length <= (IConstrutorDeConsultaFts.TamanhoMaximoDoTexto * 2) + 40, $"expressao longa demais para: {rotulo}");

        // Nenhum caractere de operador fora de aspas: removendo as strings entre aspas, so sobram espacos e o '*' do prefixo.
        var fora = Regex.Replace(consulta.Expressao, "\"(?:[^\"]|\"\")*\"", string.Empty);
        Assert.Matches("^[ *]*$", fora);
        Assert.True(consulta.Termos.All(t => t.Length > 0 && !t.Contains('"')), $"termo invalido para: {rotulo}");
    }

    /// <summary>Um ou mais "strings" (aspas internas dobradas) separadas por um espaco, o ultimo com '*' opcional.</summary>
    [GeneratedRegex("^\"(?:[^\"]|\"\")+\"(?: \"(?:[^\"]|\"\")+\")*\\*?$")]
    private static partial Regex ExpressaoBemFormada();

    private sealed class ComparadorDeConsultas : IEqualityComparer<ConsultaFts>
    {
        public static readonly ComparadorDeConsultas Instancia = new();

        public bool Equals(ConsultaFts? x, ConsultaFts? y) =>
            x is not null && y is not null && x.Expressao == y.Expressao && x.Truncada == y.Truncada && x.Termos.SequenceEqual(y.Termos);

        public int GetHashCode(ConsultaFts obj) => obj.Expressao.GetHashCode(StringComparison.Ordinal);
    }
}
