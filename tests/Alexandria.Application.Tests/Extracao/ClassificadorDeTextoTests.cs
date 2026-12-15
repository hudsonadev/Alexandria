using Alexandria.Application.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>
/// Classificador por pagina e do livro (ARCHITECTURE 4.4, 4.5, 8.1). Casos SINTETICOS no nivel do texto: PDF escaneado e multi-coluna reais
/// continuam sem prova (Q-02 sem resposta); o que se prova aqui e a regra, nao o mundo.
/// </summary>
public class ClassificadorDeTextoTests
{
    private static readonly ClassificadorDeTexto Padrao = new(new NormalizadorDeTexto());

    private static PaginaExtraida Pagina(string texto, int imagens = 0, int numero = 1) =>
        new(numero, SituacaoDaLeituraDaPagina.Ok, texto, new IndicadoresDaPagina(texto.Length, imagens, false, 0));

    private static string Prosa(int palavras) => string.Join(' ', Enumerable.Repeat("palavra", palavras));

    // ------------------------------------------------------------------ por pagina

    [Fact]
    public void Pagina_de_prosa_e_texto_bom_e_indexavel()
    {
        var a = Padrao.AvaliarPagina(Pagina(Prosa(50)));

        Assert.Equal(ClasseDaPagina.TextoBom, a.Classe);
        Assert.True(a.Indexavel);
        Assert.Equal(Prosa(50), a.TextoNormalizado);
        Assert.Equal(50 * 7, a.LetrasEDigitos);
    }

    [Fact]
    public void Pagina_que_o_extrator_nao_leu_e_Falhou_sem_texto()
    {
        var falha = new PaginaExtraida(4, SituacaoDaLeituraDaPagina.Falhou, string.Empty, new IndicadoresDaPagina(0, 0, false, 0), "pdfium_pagina");

        var a = Padrao.AvaliarPagina(falha);

        Assert.Equal(ClasseDaPagina.Falhou, a.Classe);
        Assert.Equal(4, a.Numero);
        Assert.Equal(string.Empty, a.TextoNormalizado);
        Assert.False(a.Indexavel);
    }

    [Theory]
    [InlineData("", 0, ClasseDaPagina.Vazia)]
    [InlineData("   \r\n  ", 0, ClasseDaPagina.Vazia)]
    [InlineData("", 1, ClasseDaPagina.SuspeitaDeEscaneada)]
    [InlineData("", 3, ClasseDaPagina.SuspeitaDeEscaneada)]
    [InlineData("12 ab", 0, ClasseDaPagina.Vazia)] // 4 letras e digitos: abaixo do minimo de 5
    [InlineData("12 ab", 1, ClasseDaPagina.SuspeitaDeEscaneada)]
    [InlineData("123 ab", 0, ClasseDaPagina.TextoBom)] // 5: no limite, passa
    [InlineData("123 ab", 1, ClasseDaPagina.TextoBom)] // imagem nao tira a pagina que TEM texto de texto bom
    public void Limiar_de_5_letras_e_digitos_e_a_imagem_separa_vazia_de_suspeita_de_escaneada(string texto, int imagens, ClasseDaPagina esperada)
    {
        Assert.Equal(esperada, Padrao.AvaliarPagina(Pagina(texto, imagens)).Classe);
    }

    [Fact]
    public void Pagina_digitalizada_nao_e_erro_e_nao_vai_ao_indice()
    {
        var a = Padrao.AvaliarPagina(Pagina(string.Empty, imagens: 1));

        Assert.Equal(ClasseDaPagina.SuspeitaDeEscaneada, a.Classe);
        Assert.False(a.Indexavel);
        Assert.NotEqual(ClasseDaPagina.Falhou, a.Classe);
    }

    [Fact]
    public void Letras_e_digitos_sao_contados_no_texto_normalizado_ligadura_conta_como_duas_letras()
    {
        // "\uFB01" tem 1 letra no texto bruto e "fi" (2 letras) depois de normalizado: 2 + 3 = 5, no minimo.
        var a = Padrao.AvaliarPagina(Pagina("\uFB01 abc"));

        Assert.Equal(5, a.LetrasEDigitos);
        Assert.Equal(ClasseDaPagina.TextoBom, a.Classe);
    }

    [Theory]
    [InlineData(2, ClasseDaPagina.TextoBom)] // 2 em 200 = 1%
    [InlineData(4, ClasseDaPagina.TextoBom)] // 4 em 200 = 2%: igual ao limite nao passa dele
    [InlineData(5, ClasseDaPagina.Lixo)] // 2,5%
    [InlineData(60, ClasseDaPagina.Lixo)]
    public void Proporcao_de_U_FFFD_acima_de_2_por_cento_e_lixo(int substituicoes, ClasseDaPagina esperada)
    {
        var texto = new string('a', 200 - substituicoes) + new string('\uFFFD', substituicoes);

        var a = Padrao.AvaliarPagina(Pagina(texto));

        Assert.Equal(esperada, a.Classe);
        Assert.Equal(substituicoes / 200d, a.ProporcaoDeSubstituicao, 6);
    }

    [Theory]
    [InlineData(10, ClasseDaPagina.TextoBom)] // 10 em 200 = 5%: no limite
    [InlineData(11, ClasseDaPagina.Lixo)] // 5,5%
    public void Proporcao_de_controle_acima_de_5_por_cento_e_lixo(int controles, ClasseDaPagina esperada)
    {
        var texto = new string('a', 200 - controles) + new string('\u0001', controles);

        Assert.Equal(esperada, Padrao.AvaliarPagina(Pagina(texto)).Classe);
    }

    [Fact]
    public void Controle_inclui_NUL_area_privada_e_C1_exceto_as_aspas()
    {
        var comNul = new string('a', 180) + new string('\0', 20);
        var comPrivada = new string('a', 180) + new string('\uE000', 20);
        var comC1 = new string('a', 180) + new string('\u0080', 5) + new string('\u009F', 15);

        Assert.Equal(ClasseDaPagina.Lixo, Padrao.AvaliarPagina(Pagina(comNul)).Classe);
        Assert.Equal(ClasseDaPagina.Lixo, Padrao.AvaliarPagina(Pagina(comPrivada)).Classe);
        Assert.Equal(ClasseDaPagina.Lixo, Padrao.AvaliarPagina(Pagina(comC1)).Classe);
    }

    [Fact]
    public void Aspas_C1_U0091_a_U0094_nao_contam_como_controle_o_normalizador_as_converte()
    {
        // Da Terra a Lua: 185 aspas C1 em 241 paginas. Mesmo numa pagina cheia delas, e texto.
        var texto = string.Join(' ', Enumerable.Repeat("\u0093palavra\u0094", 40));

        var a = Padrao.AvaliarPagina(Pagina(texto));

        Assert.Equal(0, a.ProporcaoDeControle);
        Assert.Equal(ClasseDaPagina.TextoBom, a.Classe);
    }

    [Fact]
    public void Proporcao_de_letras_e_digitos_abaixo_de_25_por_cento_e_lixo()
    {
        // 100 caracteres visiveis: n letras e o resto simbolo. 24% -> lixo; 25% -> bom (limite); 29% -> bom.
        Assert.Equal(ClasseDaPagina.Lixo, Padrao.AvaliarPagina(Pagina(Mistura(24))).Classe);
        Assert.Equal(ClasseDaPagina.TextoBom, Padrao.AvaliarPagina(Pagina(Mistura(25))).Classe);
        Assert.Equal(ClasseDaPagina.TextoBom, Padrao.AvaliarPagina(Pagina(Mistura(29))).Classe);

        static string Mistura(int n) => new string('a', n) + new string('#', 100 - n);
    }

    [Fact]
    public void Poucos_caracteres_nao_bastam_para_julgar_lixo()
    {
        // 19 substituicoes: abaixo do minimo de 20 caracteres visiveis. Sem letras, e pagina sem texto, nao lixo.
        var a = Padrao.AvaliarPagina(Pagina(new string('\uFFFD', 19)));
        var b = Padrao.AvaliarPagina(Pagina(new string('\uFFFD', 20)));

        Assert.Equal(ClasseDaPagina.Vazia, a.Classe);
        Assert.Equal(ClasseDaPagina.Lixo, b.Classe);
    }

    [Fact]
    public void Pagina_cheia_de_U_FFFD_e_lixo_mesmo_com_imagem_nao_e_escaneada()
    {
        Assert.Equal(ClasseDaPagina.Lixo, Padrao.AvaliarPagina(Pagina(new string('\uFFFD', 100), imagens: 2)).Classe);
    }

    [Fact]
    public void Marcas_de_hifen_do_PDFium_nao_contam_como_lixo()
    {
        // PoC-2 A4: 6 a 1.964 U+FFFE por livro. Uma pagina com uma marca a cada palavra continua texto bom.
        var texto = string.Join(' ', Enumerable.Repeat("pala\uFFFEvra", 60)) + new string('\uFFFF', 10) + new string('\u00AD', 10);

        var a = Padrao.AvaliarPagina(Pagina(texto));

        Assert.Equal(ClasseDaPagina.TextoBom, a.Classe);
        Assert.Equal(0, a.ProporcaoDeSubstituicao);
        Assert.Equal(0, a.ProporcaoDeControle);
        Assert.Equal(60 * 7, a.CaracteresVisiveis); // so as 7 letras de cada palavra contam como visiveis (sem as marcas)
    }

    [Fact]
    public void Substituto_solto_conta_como_substituicao()
    {
        var texto = new string('a', 180) + new string('\uD800', 20);

        var a = Padrao.AvaliarPagina(Pagina(texto));

        Assert.Equal(ClasseDaPagina.Lixo, a.Classe);
        Assert.Equal(0.1, a.ProporcaoDeSubstituicao, 6);
    }

    [Fact]
    public void Texto_so_de_simbolos_e_lixo_numeros_tabelas_e_sumarios_com_pontilhado_nao()
    {
        var tabela = string.Join(' ', Enumerable.Range(1000, 40).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var simbolos = string.Join(' ', Enumerable.Repeat("#$%&*", 20)) + " texto";

        Assert.Equal(ClasseDaPagina.TextoBom, Padrao.AvaliarPagina(Pagina(tabela)).Classe);
        Assert.Equal(ClasseDaPagina.Lixo, Padrao.AvaliarPagina(Pagina(simbolos)).Classe);
    }

    [Fact]
    public void Sumario_com_pontilhado_e_texto_bom_como_nos_4_sumarios_reais_da_amostra()
    {
        // Calibracao com os 16 livros: tres sumarios foram lixo por engano (14% a 25% de letras) porque 85% da pagina e pontilhado.
        var sumario = string.Join("\r\n", Enumerable.Range(1, 12).Select(i => $"Capitulo {i} " + new string('.', 80) + $" {i * 11}"));

        var a = Padrao.AvaliarPagina(Pagina(sumario));

        Assert.Equal(ClasseDaPagina.TextoBom, a.Classe);
        Assert.True(a.ProporcaoDeLetrasEDigitos > 0.8, a.ProporcaoDeLetrasEDigitos.ToString());
    }

    [Fact]
    public void Pagina_de_so_pontilhado_ou_tracos_nao_e_lixo_e_sim_vazia()
    {
        var ornamento = new string('-', 60) + " " + new string('.', 60) + " " + new string('\u2026', 20);

        Assert.Equal(ClasseDaPagina.Vazia, Padrao.AvaliarPagina(Pagina(ornamento)).Classe);
        Assert.Equal(ClasseDaPagina.SuspeitaDeEscaneada, Padrao.AvaliarPagina(Pagina(ornamento, imagens: 1)).Classe);
    }

    // ------------------------------------------------------------------ limiares configuraveis

    [Fact]
    public void Limiares_padrao_sao_os_documentados()
    {
        var l = LimiaresDeClassificacao.Padrao;

        Assert.Equal(5, l.MinimoDeLetrasEDigitos);
        Assert.Equal(20, l.MinimoDeCaracteresParaJulgarLixo);
        Assert.Equal(0.02, l.MaximoDeProporcaoDeSubstituicao);
        Assert.Equal(0.05, l.MaximoDeProporcaoDeControle);
        Assert.Equal(0.25, l.MinimoDeProporcaoDeLetrasEDigitos);
        Assert.Equal(0.5, l.ProporcaoDePaginasSemTextoParaParcial);
    }

    [Fact]
    public void Limiares_configurados_mudam_a_classe()
    {
        var mais = new ClassificadorDeTexto(new NormalizadorDeTexto(), new LimiaresDeClassificacao { MinimoDeLetrasEDigitos = 1 });
        var menos = new ClassificadorDeTexto(new NormalizadorDeTexto(), new LimiaresDeClassificacao { MinimoDeLetrasEDigitos = 50 });
        var tolerante = new ClassificadorDeTexto(new NormalizadorDeTexto(), new LimiaresDeClassificacao { MaximoDeProporcaoDeSubstituicao = 0.5 });
        var texto = new string('a', 150) + new string('\uFFFD', 50);

        Assert.Equal(ClasseDaPagina.TextoBom, mais.AvaliarPagina(Pagina("a")).Classe);
        Assert.Equal(ClasseDaPagina.Vazia, menos.AvaliarPagina(Pagina(Prosa(5))).Classe);
        Assert.Equal(ClasseDaPagina.Lixo, Padrao.AvaliarPagina(Pagina(texto)).Classe);
        Assert.Equal(ClasseDaPagina.TextoBom, tolerante.AvaliarPagina(Pagina(texto)).Classe);
    }

    [Fact]
    public void Limiar_do_livro_configuravel_muda_a_situacao()
    {
        var rigoroso = new ClassificadorDeTexto(new NormalizadorDeTexto(), new LimiaresDeClassificacao { ProporcaoDePaginasSemTextoParaParcial = 0.1 });
        var paginas = Enumerable.Repeat(ClasseDaPagina.TextoBom, 80).Concat(Enumerable.Repeat(ClasseDaPagina.Vazia, 20)).ToList();

        Assert.Equal(SituacaoTexto.Ok, Padrao.Classificar(paginas));
        Assert.Equal(SituacaoTexto.Parcial, rigoroso.Classificar(paginas));
    }

    [Theory]
    [InlineData(-1, 20, 0.02, 0.05, 0.25, 0.5)]
    [InlineData(5, -1, 0.02, 0.05, 0.25, 0.5)]
    [InlineData(5, 20, -0.01, 0.05, 0.25, 0.5)]
    [InlineData(5, 20, 0.02, 1.01, 0.25, 0.5)]
    [InlineData(5, 20, 0.02, 0.05, double.NaN, 0.5)]
    [InlineData(5, 20, 0.02, 0.05, 0.25, 2)]
    public void Limiares_invalidos_sao_recusados_na_construcao(int letras, int julgar, double subst, double controle, double letrasMin, double parcial)
    {
        var limiares = new LimiaresDeClassificacao
        {
            MinimoDeLetrasEDigitos = letras,
            MinimoDeCaracteresParaJulgarLixo = julgar,
            MaximoDeProporcaoDeSubstituicao = subst,
            MaximoDeProporcaoDeControle = controle,
            MinimoDeProporcaoDeLetrasEDigitos = letrasMin,
            ProporcaoDePaginasSemTextoParaParcial = parcial,
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => new ClassificadorDeTexto(new NormalizadorDeTexto(), limiares));
    }

    [Fact]
    public void Entradas_nulas_sao_defeito_de_quem_chama()
    {
        Assert.Throws<ArgumentNullException>(() => new ClassificadorDeTexto(null!));
        Assert.Throws<ArgumentNullException>(() => Padrao.AvaliarPagina(null!));
        Assert.Throws<ArgumentNullException>(() => Padrao.Classificar(null!));
    }

    [Fact]
    public void Propriedade_texto_aleatorio_nunca_lanca_e_as_proporcoes_ficam_entre_0_e_1()
    {
        var rng = new Random(20261212);
        string[] pecas = ["a", "Z", "7", " ", "\n", "-", "\uFFFE", "\uFFFD", "\0", "\u0001", "\u0091", "\u009F", "\uE000", "\uD800", "\uDC00", "\uD83D\uDE00", "\uFB01", "\u4E2D", "#", "."];
        for (var i = 0; i < 20_000; i++)
        {
            var texto = string.Concat(Enumerable.Range(0, rng.Next(0, 60)).Select(_ => pecas[rng.Next(pecas.Length)]));

            var a = Padrao.AvaliarPagina(Pagina(texto, imagens: rng.Next(0, 3)));

            Assert.InRange(a.ProporcaoDeSubstituicao, 0, 1);
            Assert.InRange(a.ProporcaoDeControle, 0, 1);
            Assert.InRange(a.ProporcaoDeLetrasEDigitos, 0, 1);
            Assert.True(NormalizadorDeTextoTests.SaidaEhValida(a.TextoNormalizado), $"caso {i}");
        }
    }

    // ------------------------------------------------------------------ livro

    public static TheoryData<string, ClasseDaPagina[], SituacaoTexto> LivrosPorCaso() => new()
    {
        { "sem paginas", [], SituacaoTexto.NaoIndexado },
        { "1 pagina boa", [ClasseDaPagina.TextoBom], SituacaoTexto.Ok },
        { "1 pagina vazia", [ClasseDaPagina.Vazia], SituacaoTexto.SemCamadaDeTexto },
        { "1 pagina suspeita", [ClasseDaPagina.SuspeitaDeEscaneada], SituacaoTexto.SemCamadaDeTexto },
        { "1 pagina lixo", [ClasseDaPagina.Lixo], SituacaoTexto.SemCamadaDeTexto },
        { "1 pagina que falhou", [ClasseDaPagina.Falhou], SituacaoTexto.ExtracaoFalhou },
        { "so falhas", [ClasseDaPagina.Falhou, ClasseDaPagina.Falhou], SituacaoTexto.ExtracaoFalhou },
        { "falha e vazia, nada bom", [ClasseDaPagina.Falhou, ClasseDaPagina.Vazia], SituacaoTexto.ExtracaoFalhou },
        { "uma boa e uma falha", [ClasseDaPagina.TextoBom, ClasseDaPagina.Falhou], SituacaoTexto.Parcial },
        { "2 de 3 sem texto", [ClasseDaPagina.TextoBom, ClasseDaPagina.Vazia, ClasseDaPagina.Vazia], SituacaoTexto.Parcial },
        { "1 de 2 sem texto = 50%", [ClasseDaPagina.TextoBom, ClasseDaPagina.Vazia], SituacaoTexto.Ok },
        { "1 de 3 sem texto", [ClasseDaPagina.TextoBom, ClasseDaPagina.TextoBom, ClasseDaPagina.Vazia], SituacaoTexto.Ok },
        { "escaneado misto", [ClasseDaPagina.TextoBom, ClasseDaPagina.SuspeitaDeEscaneada, ClasseDaPagina.SuspeitaDeEscaneada], SituacaoTexto.Parcial },
        { "todas escaneadas", [ClasseDaPagina.SuspeitaDeEscaneada, ClasseDaPagina.SuspeitaDeEscaneada, ClasseDaPagina.SuspeitaDeEscaneada], SituacaoTexto.SemCamadaDeTexto },
        { "vazia + suspeita + lixo contam juntas", [ClasseDaPagina.TextoBom, ClasseDaPagina.Vazia, ClasseDaPagina.SuspeitaDeEscaneada, ClasseDaPagina.Lixo], SituacaoTexto.Parcial },
    };

    [Theory]
    [MemberData(nameof(LivrosPorCaso))]
    public void Situacao_do_livro_por_caso(string _, ClasseDaPagina[] paginas, SituacaoTexto esperada)
    {
        Assert.Equal(esperada, Padrao.Classificar(paginas));
    }

    [Theory]
    [InlineData(0, 1000, SituacaoTexto.Ok)]
    [InlineData(1, 1000, SituacaoTexto.Ok)]
    [InlineData(499, 1000, SituacaoTexto.Ok)] // 49,9%
    [InlineData(500, 1000, SituacaoTexto.Ok)] // 50% exato: "mais de 50%" (ARCHITECTURE 4.5), ainda Ok
    [InlineData(501, 1000, SituacaoTexto.Parcial)] // 50,1%
    [InlineData(999, 1000, SituacaoTexto.Parcial)]
    [InlineData(1000, 1000, SituacaoTexto.SemCamadaDeTexto)] // 100%
    public void Fronteira_dos_50_por_cento(int semTexto, int total, SituacaoTexto esperada)
    {
        var paginas = Enumerable.Repeat(ClasseDaPagina.Vazia, semTexto).Concat(Enumerable.Repeat(ClasseDaPagina.TextoBom, total - semTexto)).ToList();

        Assert.Equal(esperada, Padrao.Classificar(paginas));
    }

    [Fact]
    public void Uma_pagina_que_falhou_entre_mil_boas_ja_e_parcial()
    {
        var paginas = Enumerable.Repeat(ClasseDaPagina.TextoBom, 999).Append(ClasseDaPagina.Falhou).ToList();

        Assert.Equal(SituacaoTexto.Parcial, Padrao.Classificar(paginas));
    }

    [Fact]
    public void O_pior_caso_da_amostra_29_de_213_sem_texto_e_Ok()
    {
        // O Meu Pe de Laranja Lima: 29 de 213 (13,6%) sem texto (ARCHITECTURE 4.5).
        var paginas = Enumerable.Repeat(ClasseDaPagina.Vazia, 29).Concat(Enumerable.Repeat(ClasseDaPagina.TextoBom, 184)).ToList();

        Assert.Equal(SituacaoTexto.Ok, Padrao.Classificar(paginas));
    }

    [Fact]
    public void Escaneado_nunca_vira_ExtracaoFalhou_so_SemCamadaDeTexto()
    {
        // A regra do E5-1: PDF escaneado NAO e erro. ExtracaoFalhou fica para quando o extrator falhou.
        var escaneado = Enumerable.Repeat(ClasseDaPagina.SuspeitaDeEscaneada, 300).ToList();

        var situacao = Padrao.Classificar(escaneado);

        Assert.Equal(SituacaoTexto.SemCamadaDeTexto, situacao);
        Assert.NotEqual(SituacaoTexto.ExtracaoFalhou, situacao);
    }
}
