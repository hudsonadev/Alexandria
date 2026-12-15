using System.Globalization;
using System.Text;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>E4-1: evento <c>selecaoMudou</c> (viewer para host) e comando <c>limparSelecao</c> (host para viewer), com validacao estrita e fuzz.</summary>
public sealed class SelecaoProtocoloTests
{
    private const string Retangulo = "[0.1,0.2,0.5,0.25]";

    private static string Pagina(int pagina, string? retangulos = null, string citacao = "texto") =>
        "{\"pagina\":" + pagina + ",\"retangulos\":[" + (retangulos ?? Retangulo) + "],\"citacao\":\"" + citacao + "\"}";

    private static string Corpo(bool tem, string paginas, bool incompleta = false) =>
        "{\"temSelecao\":" + (tem ? "true" : "false") + ",\"paginas\":[" + paginas + "],\"incompleta\":" + (incompleta ? "true" : "false") + "}";

    private static string Envelope(string dados, string? id = null) =>
        "{\"v\":1,\"tipo\":\"selecaoMudou\"" + (id is null ? "" : ",\"id\":\"" + id + "\"") + ",\"dados\":" + dados + "}";

    private static SelecaoDoLeitor Ler(string dados)
    {
        var leitura = LeitorDeEventos.Ler(Envelope(dados));
        Assert.True(leitura.Valida, "rejeitada: " + leitura.Motivo);
        return Assert.IsType<SelecaoMudou>(leitura.Evento).Selecao;
    }

    // ---------- casos validos ----------

    [Fact]
    public void Sem_selecao_e_a_selecao_vazia()
    {
        var s = Ler(Corpo(false, ""));

        Assert.False(s.TemSelecao);
        Assert.False(s.Incompleta);
        Assert.Empty(s.Paginas);
        Assert.False(s.PodeGravar);
        Assert.Equal(SelecaoDoLeitor.Vazia, s);
    }

    [Fact]
    public void Selecao_de_uma_pagina_traz_retangulos_normalizados_e_citacao()
    {
        var s = Ler(Corpo(true, Pagina(7, "[0.1,0.2,0.5,0.25],[0.1,0.26,0.4,0.31]", "Primeira linha segunda linha")));

        Assert.True(s.TemSelecao);
        Assert.True(s.PodeGravar);
        var pagina = Assert.Single(s.Paginas);
        Assert.Equal(7, pagina.Pagina);
        Assert.Equal(2, pagina.Retangulos.Count);
        Assert.Equal(new RetanguloNormalizado(0.1, 0.2, 0.5, 0.25), pagina.Retangulos[0]);
        Assert.Equal("Primeira linha segunda linha", s.Citacao);
    }

    [Fact]
    public void Duas_paginas_adjacentes_passam_e_a_citacao_junta_as_paginas_em_ordem()
    {
        var s = Ler(Corpo(true, Pagina(3, citacao: "fim da tres") + "," + Pagina(4, citacao: "comeco da quatro")));

        Assert.Equal([3, 4], s.Paginas.Select(p => p.Pagina));
        Assert.False(s.Incompleta);
        Assert.Equal("fim da tres comeco da quatro", s.Citacao);
    }

    [Fact]
    public void Incompleta_aceita_paginas_nao_adjacentes_mas_nunca_pode_gravar()
    {
        var s = Ler(Corpo(true, Pagina(3) + "," + Pagina(11), incompleta: true));

        Assert.True(s.TemSelecao);
        Assert.True(s.Incompleta);
        Assert.False(s.PodeGravar);
        Assert.Equal([3, 11], s.Paginas.Select(p => p.Pagina));
    }

    [Fact]
    public void Incompleta_sem_nenhuma_pagina_descrita_e_aceita_como_aviso_e_nunca_pode_gravar()
    {
        // E4-4: nenhuma ponta tinha camada de texto pronta (virtualizador): o aviso ainda e devido, sem retangulo e sem citacao.
        var s = Ler(Corpo(true, "", incompleta: true));

        Assert.True(s.TemSelecao);
        Assert.True(s.Incompleta);
        Assert.False(s.PodeGravar);
        Assert.Empty(s.Paginas);
        Assert.Equal(string.Empty, s.Citacao);
        Assert.NotEqual(SelecaoDoLeitor.Vazia, s);
    }

    [Fact]
    public void Acao_sobre_selecao_incompleta_ou_sem_paginas_e_recusada_nunca_vira_gravacao()
    {
        foreach (var acao in new[] { "destacar", "anotar" })
        {
            var semPaginas = LeitorDeEventos.Ler("{\"v\":1,\"tipo\":\"acaoSelecao\",\"dados\":{\"acao\":\"" + acao + "\",\"temSelecao\":true,\"paginas\":[],\"incompleta\":true}}");
            var tresPaginas = LeitorDeEventos.Ler("{\"v\":1,\"tipo\":\"acaoSelecao\",\"dados\":{\"acao\":\"" + acao + "\",\"temSelecao\":true,\"paginas\":[" + Pagina(3) + "," + Pagina(9) + "],\"incompleta\":true}}");

            Assert.False(semPaginas.Valida);
            Assert.False(tresPaginas.Valida);
        }
    }

    [Fact]
    public void Retangulos_nas_bordas_da_pagina_e_ate_500_por_pagina_sao_aceitos()
    {
        var quinhentos = string.Join(",", Enumerable.Range(0, 500).Select(i => "[0,0." + (i % 9 + 1) + ",1,1]"));
        var s = Ler(Corpo(true, Pagina(1, quinhentos)));

        Assert.Equal(500, s.Paginas[0].Retangulos.Count);
        Assert.Equal(new RetanguloNormalizado(0, 0.1, 1, 1), s.Paginas[0].Retangulos[0]);
    }

    [Fact]
    public void O_id_do_envelope_e_preservado_e_a_citacao_no_limite_passa()
    {
        var longa = new string('a', LimitesDoProtocolo.CitacaoMaximaPorPagina);
        var leitura = LeitorDeEventos.Ler(Envelope(Corpo(true, Pagina(1, citacao: longa)), "s1"));

        var evento = Assert.IsType<SelecaoMudou>(leitura.Evento);
        Assert.Equal("s1", evento.Id);
        Assert.Equal(LimitesDoProtocolo.CitacaoMaximaPorPagina, evento.Selecao.Paginas[0].Citacao.Length);
    }

    [Fact]
    public void Citacao_com_acentos_aspas_e_barra_invertida_escapadas_passa_inteira()
    {
        var s = Ler(Corpo(true, Pagina(1, citacao: "a\\\"b\\\\c ção — “aspas” \\u00e9")));

        Assert.Equal("a\"b\\c ção — “aspas” é", s.Paginas[0].Citacao);
    }

    // ---------- entrada hostil ----------

    public static TheoryData<string, MotivoDeRejeicao> Hostis => new()
    {
        { "{}", MotivoDeRejeicao.CampoAusente },
        { "{\"temSelecao\":false,\"paginas\":[]}", MotivoDeRejeicao.CampoAusente },
        { "{\"temSelecao\":false,\"incompleta\":false}", MotivoDeRejeicao.CampoAusente },
        { "{\"paginas\":[],\"incompleta\":false}", MotivoDeRejeicao.CampoAusente },
        { "{\"temSelecao\":1,\"paginas\":[],\"incompleta\":false}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"temSelecao\":\"true\",\"paginas\":[],\"incompleta\":false}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"temSelecao\":false,\"paginas\":{},\"incompleta\":false}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"temSelecao\":false,\"paginas\":null,\"incompleta\":false}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"temSelecao\":false,\"paginas\":[],\"incompleta\":null}", MotivoDeRejeicao.TipoDeCampoInvalido },
        { "{\"temSelecao\":false,\"paginas\":[],\"incompleta\":false,\"extra\":1}", MotivoDeRejeicao.CampoDesconhecido },
        { "{\"temSelecao\":false,\"temSelecao\":true,\"paginas\":[],\"incompleta\":false}", MotivoDeRejeicao.CampoDuplicado },
        // Sem selecao: nada de paginas nem de incompleta.
        { Corpo(false, Pagina(1)), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(false, "", incompleta: true), MotivoDeRejeicao.ValorForaDaFaixa },
        // Com selecao: 1 a 2 paginas.
        { Corpo(true, ""), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1) + "," + Pagina(2) + "," + Pagina(3), incompleta: true), MotivoDeRejeicao.ValorForaDaFaixa },
        // Paginas: distintas, crescentes, na faixa, adjacentes se completa.
        { Corpo(true, Pagina(0)), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1000001)), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(-1)), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(5) + "," + Pagina(5)), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(5) + "," + Pagina(4)), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(5) + "," + Pagina(4), incompleta: true), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(5) + "," + Pagina(7)), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, "{\"pagina\":1.5,\"retangulos\":[" + Retangulo + "],\"citacao\":\"a\"}"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, "{\"pagina\":\"1\",\"retangulos\":[" + Retangulo + "],\"citacao\":\"a\"}"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, "1"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, "[]"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, "{\"pagina\":1,\"retangulos\":[" + Retangulo + "],\"citacao\":\"a\",\"x\":1}"), MotivoDeRejeicao.CampoDesconhecido },
        { Corpo(true, "{\"retangulos\":[" + Retangulo + "],\"citacao\":\"a\"}"), MotivoDeRejeicao.CampoAusente },
        { Corpo(true, "{\"pagina\":1,\"citacao\":\"a\"}"), MotivoDeRejeicao.CampoAusente },
        { Corpo(true, "{\"pagina\":1,\"retangulos\":[" + Retangulo + "]}"), MotivoDeRejeicao.CampoAusente },
        // Retangulos: 1 a 500, quatro numeros finitos em [0,1], x0<x1, y0<y1.
        { Corpo(true, "{\"pagina\":1,\"retangulos\":[],\"citacao\":\"a\"}"), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, "{\"pagina\":1,\"retangulos\":" + Retangulo + ",\"citacao\":\"a\"}"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, "{\"pagina\":1,\"retangulos\":{},\"citacao\":\"a\"}"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[0.1,0.2,0.5]")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[0.1,0.2,0.5,0.25,0.9]")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[]")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[0.1,0.2,0.5,\"0.25\"]")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[0.1,0.2,0.5,null]")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[0.1,0.2,0.5,true]")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "{\"x0\":0.1}")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[0.1,0.2,0.5,1e999]")), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, Pagina(1, "[-0.001,0.2,0.5,0.25]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, "[0.1,0.2,1.001,0.25]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, "[0.1,-0.2,0.5,0.25]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, "[0.1,0.2,0.5,2]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, "[0.5,0.2,0.5,0.25]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, "[0.6,0.2,0.5,0.25]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, "[0.1,0.25,0.5,0.25]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, "[0.1,0.3,0.5,0.25]")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, string.Join(",", Enumerable.Repeat(Retangulo, 501)))), MotivoDeRejeicao.ValorForaDaFaixa },
        // Citacao: 1 a 20.000 caracteres, sem controle, texto.
        { Corpo(true, Pagina(1, citacao: "")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, citacao: new string('a', LimitesDoProtocolo.CitacaoMaximaPorPagina + 1))), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, citacao: "a\\nb")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, citacao: "a\\u0000b")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, Pagina(1, citacao: "a\\u0085b")), MotivoDeRejeicao.ValorForaDaFaixa },
        { Corpo(true, "{\"pagina\":1,\"retangulos\":[" + Retangulo + "],\"citacao\":7}"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, "{\"pagina\":1,\"retangulos\":[" + Retangulo + "],\"citacao\":null}"), MotivoDeRejeicao.TipoDeCampoInvalido },
        { Corpo(true, "{\"pagina\":1,\"retangulos\":[" + Retangulo + "],\"citacao\":[\"a\"]}"), MotivoDeRejeicao.TipoDeCampoInvalido },
    };

    [Theory]
    [MemberData(nameof(Hostis))]
    public void Selecao_hostil_e_descartada_com_o_motivo_certo(string dados, MotivoDeRejeicao esperado)
    {
        var leitura = LeitorDeEventos.Ler(Envelope(dados));

        Assert.False(leitura.Valida);
        Assert.Equal(esperado, leitura.Motivo);
        Assert.Equal("selecaoMudou", leitura.TipoConhecido);
    }

    [Fact]
    public void Sem_dados_e_recusada_e_aninhamento_profundo_nao_estoura_a_pilha()
    {
        Assert.Equal(MotivoDeRejeicao.CampoAusente, LeitorDeEventos.Ler("{\"v\":1,\"tipo\":\"selecaoMudou\"}").Motivo);

        var profundo = "{\"v\":1,\"tipo\":\"selecaoMudou\",\"dados\":{\"temSelecao\":true,\"paginas\":" + new string('[', 3000) + new string(']', 3000) + ",\"incompleta\":false}}";
        var leitura = LeitorDeEventos.Ler(profundo);
        Assert.False(leitura.Valida);
        Assert.Equal(MotivoDeRejeicao.JsonInvalido, leitura.Motivo);

        // Um nivel a mais que o legitimo (retangulo dentro de lista dentro de lista) tambem e recusado, sem excecao.
        var umAMais = Corpo(true, "{\"pagina\":1,\"retangulos\":[[[0.1,0.2,0.5,0.25]]],\"citacao\":\"a\"}");
        Assert.False(LeitorDeEventos.Ler(Envelope(umAMais)).Valida);
    }

    [Fact]
    public void Mensagem_de_selecao_acima_de_2_MB_e_descartada_antes_de_processar()
    {
        var enorme = "{\"v\":1,\"tipo\":\"selecaoMudou\",\"dados\":{\"temSelecao\":true,\"paginas\":[" +
            Pagina(1, citacao: new string('ç', 1_100_000)) + "],\"incompleta\":false}}";

        Assert.Equal(MotivoDeRejeicao.MensagemGrandeDemais, LeitorDeEventos.Ler(enorme).Motivo);
    }

    [Fact]
    public void O_log_da_rejeicao_da_selecao_nao_carrega_a_citacao()
    {
        var leitura = LeitorDeEventos.Ler(Envelope(Corpo(true, Pagina(1, citacao: "SEGREDO do livro\\n"))));

        var texto = LeitorDeEventos.DescreverParaLog(leitura);

        Assert.False(leitura.Valida);
        Assert.DoesNotContain("SEGREDO", texto, StringComparison.Ordinal);
    }

    // ---------- fuzz ----------

    [Fact]
    public void Mutacoes_de_uma_selecao_valida_nunca_lancam_excecao()
    {
        var @base = Envelope(Corpo(true, Pagina(3, "[0.1,0.2,0.5,0.25],[0.1,0.26,0.4,0.31]", "linha um") + "," + Pagina(4, citacao: "linha dois")), "s7");
        var aleatorio = new Random(20261210);
        var validas = 0;
        for (var i = 0; i < 30_000; i++)
        {
            var caracteres = @base.ToCharArray();
            for (var m = aleatorio.Next(1, 4); m > 0; m--)
            {
                caracteres[aleatorio.Next(caracteres.Length)] = (char)aleatorio.Next(32, 127);
            }

            var leitura = LeitorDeEventos.Ler(new string(caracteres));
            Assert.True(leitura.Valida || leitura.Motivo is not null);
            if (leitura.Valida && leitura.Evento is SelecaoMudou s)
            {
                validas++;
                Assert.All(s.Selecao.Paginas, p => Assert.All(p.Retangulos, r => Assert.True(r.X0 < r.X1 && r.Y0 < r.Y1 && r.X0 >= 0 && r.X1 <= 1 && r.Y0 >= 0 && r.Y1 <= 1)));
            }
        }

        Assert.True(validas > 0, "o fuzz deveria gerar algumas mutacoes ainda validas (so letras do texto)");
    }

    [Fact]
    public void Rajada_de_selecoes_com_numeros_e_tipos_aleatorios_nunca_lanca_excecao_e_so_aceita_o_que_cumpre_as_regras()
    {
        var aleatorio = new Random(1210);
        string[] numeros = ["0", "1", "0.5", "-0.5", "1.5", "1e999", "-1e999", "NaN", "null", "\"0.5\"", "[]", "{}", "true", "0.0000001", "99999999999999999999"];
        var aceitas = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var sb = new StringBuilder();
            sb.Append("{\"temSelecao\":").Append(aleatorio.Next(5) == 0 ? "1" : "true").Append(",\"paginas\":[");
            var paginas = aleatorio.Next(0, 4);
            for (var p = 0; p < paginas; p++)
            {
                if (p > 0)
                {
                    sb.Append(',');
                }

                sb.Append("{\"pagina\":").Append(aleatorio.Next(-1, 6).ToString(CultureInfo.InvariantCulture)).Append(",\"retangulos\":[");
                for (var r = aleatorio.Next(0, 3); r > 0; r--)
                {
                    sb.Append('[');
                    for (var n = 0; n < 4; n++)
                    {
                        sb.Append(n > 0 ? "," : "").Append(aleatorio.Next(3) == 0 ? numeros[aleatorio.Next(numeros.Length)] : (aleatorio.Next(0, 100) / 100.0).ToString(CultureInfo.InvariantCulture));
                    }

                    sb.Append(']').Append(r > 1 ? "," : "");
                }

                sb.Append("],\"citacao\":\"").Append(aleatorio.Next(4) == 0 ? "" : "t").Append("\"}");
            }

            sb.Append("],\"incompleta\":").Append(aleatorio.Next(2) == 0 ? "true" : "false").Append('}');
            var leitura = LeitorDeEventos.Ler(Envelope(sb.ToString()));
            Assert.True(leitura.Valida || leitura.Motivo is not null);
            if (leitura.Evento is SelecaoMudou s)
            {
                aceitas++;
                var sel = s.Selecao;
                Assert.InRange(sel.Paginas.Count, sel.Incompleta ? 0 : 1, 2);   // E4-4: incompleta pode vir sem pagina descrita
                Assert.True(sel.Paginas.Zip(sel.Paginas.Skip(1)).All(par => par.Second.Pagina > par.First.Pagina));
                Assert.True(sel.Incompleta || sel.Paginas.Zip(sel.Paginas.Skip(1)).All(par => par.Second.Pagina == par.First.Pagina + 1));
            }
        }

        Assert.True(aceitas > 0);
    }

    // ---------- comando limparSelecao ----------

    [Fact]
    public void Limpar_selecao_vira_o_envelope_sem_dados_e_vale_so_com_documento_aberto()
    {
        Assert.Equal("{\"v\":1,\"tipo\":\"limparSelecao\"}", SerializadorDeComandos.Serializar(new ComandoLimparSelecao()));
        Assert.Equal("{\"v\":1,\"tipo\":\"limparSelecao\",\"id\":\"c3\"}", SerializadorDeComandos.Serializar(new ComandoLimparSelecao(), "c3"));
        Assert.Null(ValidadorDeComandos.Validar(new ComandoLimparSelecao()));
    }
}
