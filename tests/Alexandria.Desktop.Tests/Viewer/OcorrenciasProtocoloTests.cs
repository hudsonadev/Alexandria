using System.Text;
using Alexandria.Application.Busca;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E5-4: protocolo da busca no leitor. Host para viewer: <c>definirOcorrencias</c> e <c>limparOcorrencias</c>. Viewer para host: <c>ocorrenciaMarcada</c>.
/// Validacao estrita dos dois lados (C# aqui; o JS espelhado em OcorrenciasNoViewerTests), versao, hostil e fuzz.
/// </summary>
public sealed class OcorrenciasProtocoloTests
{
    private static string Envelope(string tipo, string dados, string? id = null, int v = 1) =>
        "{\"v\":" + v + ",\"tipo\":\"" + tipo + "\"" + (id is null ? string.Empty : ",\"id\":\"" + id + "\"") + ",\"dados\":" + dados + "}";

    private static string Marcada(int pagina = 4, int ordem = 2, string achada = "true") =>
        "{\"pagina\":" + pagina + ",\"ordemNaPagina\":" + ordem + ",\"achada\":" + achada + "}";

    // ---------- constantes ----------

    [Fact]
    public void Os_limites_dos_termos_sao_os_do_construtor_da_consulta()
    {
        Assert.Equal(IConstrutorDeConsultaFts.MaximoDeTermos, LimitesDoProtocolo.OcorrenciasTermosMaximos);
        Assert.Equal(IConstrutorDeConsultaFts.TamanhoMaximoDoTexto, LimitesDoProtocolo.OcorrenciaTermoMaximo);
        Assert.Equal(12, LimitesDoProtocolo.OcorrenciasTermosMaximos);
        Assert.Equal(200, LimitesDoProtocolo.OcorrenciaTermoMaximo);
        Assert.Equal(100_000, LimitesDoProtocolo.OrdemNaPaginaMaxima);
    }

    // ---------- host para viewer ----------

    [Fact]
    public void Definir_ocorrencias_vira_o_envelope_com_termos_prefixo_e_atual()
    {
        var json = SerializadorDeComandos.Serializar(new ComandoDefinirOcorrencias(["virtude", "alma"], true, new OcorrenciaAtual(7, 3)), "busca-12");

        Assert.Equal(
            "{\"v\":1,\"tipo\":\"definirOcorrencias\",\"id\":\"busca-12\",\"dados\":{\"termos\":[\"virtude\",\"alma\"],\"prefixoNoUltimoTermo\":true,\"atual\":{\"pagina\":7,\"ordemNaPagina\":3}}}",
            json);
    }

    [Fact]
    public void Sem_atual_o_campo_nao_vai()
    {
        var json = SerializadorDeComandos.Serializar(new ComandoDefinirOcorrencias(["virtude"], false));

        Assert.Equal("{\"v\":1,\"tipo\":\"definirOcorrencias\",\"dados\":{\"termos\":[\"virtude\"],\"prefixoNoUltimoTermo\":false}}", json);
    }

    [Fact]
    public void Limpar_ocorrencias_nao_tem_dados_alem_do_envelope()
    {
        Assert.Equal("{\"v\":1,\"tipo\":\"limparOcorrencias\"}", SerializadorDeComandos.Serializar(new ComandoLimparOcorrencias()));
        Assert.Null(ValidadorDeComandos.Validar(new ComandoLimparOcorrencias()));
    }

    [Fact]
    public void Acentos_aspas_e_emoji_do_termo_atravessam_o_JSON_sem_perda()
    {
        var termos = new[] { "ação \"cética\"", "naïve\\x", "😀 par" };
        var json = SerializadorDeComandos.Serializar(new ComandoDefinirOcorrencias(termos, false));

        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var voltou = doc.RootElement.GetProperty("dados").GetProperty("termos").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.Equal(termos, voltou);
    }

    [Fact]
    public void O_limite_de_termos_e_de_tamanho_vale_nos_dois_extremos()
    {
        var doze = Enumerable.Range(1, 12).Select(i => "t" + i).ToList();
        Assert.Null(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias(doze, false)));
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias([.. doze, "t13"], false)));
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias([], false)));

        Assert.Null(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias([new string('a', 200)], false)));
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias([new string('a', 201)], false)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t")]
    [InlineData("a\u0000b")]
    [InlineData("a\nb")]
    [InlineData("a\u0085b")]
    [InlineData("a\u007fb")]
    public void Termo_vazio_com_controle_ou_substituto_solto_e_recusado_e_o_serializador_nao_o_deixa_passar(string termo)
    {
        var comando = new ComandoDefinirOcorrencias([termo], false);

        Assert.NotNull(ValidadorDeComandos.Validar(comando));
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(comando));
    }

    [Fact]
    public void Substituto_solto_e_recusado_sem_passar_por_InlineData_que_o_trocaria_por_U_FFFD()
    {
        foreach (var termo in new[] { "a" + (char)0xD800 + "b", "a" + (char)0xDC00 + "b", "fim" + (char)0xD800, "x" + (char)0xDC00 + (char)0xD800 })
        {
            var comando = new ComandoDefinirOcorrencias([termo], false);
            Assert.NotNull(ValidadorDeComandos.Validar(comando));
            Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(comando));
        }

        Assert.Null(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias(["x😀y"], false)));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-1, 1)]
    [InlineData(1_000_001, 1)]
    [InlineData(5, 0)]
    [InlineData(5, -3)]
    [InlineData(5, 100_001)]
    public void Atual_fora_da_faixa_e_recusado(int pagina, int ordem)
    {
        Assert.NotNull(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias(["a"], false, new OcorrenciaAtual(pagina, ordem))));
    }

    [Fact]
    public void Atual_nos_limites_e_aceito()
    {
        Assert.Null(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias(["a"], false, new OcorrenciaAtual(1, 1))));
        Assert.Null(ValidadorDeComandos.Validar(new ComandoDefinirOcorrencias(["a"], false, new OcorrenciaAtual(LimitesDoProtocolo.PaginaMaxima, 100_000))));
    }

    [Fact]
    public void Id_de_correlacao_invalido_e_recusado_antes_de_ir()
    {
        var comando = new ComandoDefinirOcorrencias(["a"], false);

        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(comando, "tem espaco"));
        Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(comando, new string('x', LimitesDoProtocolo.TamanhoMaximoDoId + 1)));
    }

    // ---------- viewer para host ----------

    [Fact]
    public void Ocorrencia_marcada_achada_e_nao_achada_viram_o_evento_com_o_id_do_comando()
    {
        var achada = LeitorDeEventos.Ler(Envelope("ocorrenciaMarcada", Marcada(), "busca-12"));
        var perdida = LeitorDeEventos.Ler(Envelope("ocorrenciaMarcada", Marcada(9, 1, "false")));

        Assert.True(achada.Valida, achada.Motivo.ToString());
        var e = Assert.IsType<OcorrenciaMarcada>(achada.Evento);
        Assert.Equal((4, 2, true, "busca-12"), (e.Pagina, e.OrdemNaPagina, e.Achada, e.Id));
        var p = Assert.IsType<OcorrenciaMarcada>(perdida.Evento);
        Assert.Equal((9, 1, false, null), (p.Pagina, p.OrdemNaPagina, p.Achada, p.Id));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":2}")]
    [InlineData("{\"pagina\":4,\"achada\":true}")]
    [InlineData("{\"ordemNaPagina\":2,\"achada\":true}")]
    [InlineData("{\"pagina\":0,\"ordemNaPagina\":2,\"achada\":true}")]
    [InlineData("{\"pagina\":-1,\"ordemNaPagina\":2,\"achada\":true}")]
    [InlineData("{\"pagina\":1000001,\"ordemNaPagina\":2,\"achada\":true}")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":0,\"achada\":true}")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":100001,\"achada\":true}")]
    [InlineData("{\"pagina\":4.5,\"ordemNaPagina\":2,\"achada\":true}")]
    [InlineData("{\"pagina\":\"4\",\"ordemNaPagina\":2,\"achada\":true}")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":2,\"achada\":\"true\"}")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":2,\"achada\":1}")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":2,\"achada\":null}")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":2,\"achada\":true,\"texto\":\"trecho do livro\"}")]
    [InlineData("{\"pagina\":4,\"ordemNaPagina\":2,\"achada\":true,\"x\":1}")]
    public void Ocorrencia_marcada_hostil_e_descartada(string dados)
    {
        Assert.False(LeitorDeEventos.Ler(Envelope("ocorrenciaMarcada", dados)).Valida);
    }

    [Fact]
    public void Ocorrencia_marcada_com_versao_desconhecida_ou_id_invalido_e_descartada()
    {
        Assert.Equal(MotivoDeRejeicao.VersaoDesconhecida, LeitorDeEventos.Ler(Envelope("ocorrenciaMarcada", Marcada(), v: 2)).Motivo);
        Assert.Equal(MotivoDeRejeicao.VersaoDesconhecida, LeitorDeEventos.Ler(Envelope("ocorrenciaMarcada", Marcada(), v: 0)).Motivo);
        Assert.False(LeitorDeEventos.Ler(Envelope("ocorrenciaMarcada", Marcada(), "id com espaco")).Valida);
        Assert.False(LeitorDeEventos.Ler(Envelope("ocorrenciaMarcada", Marcada(), new string('z', LimitesDoProtocolo.TamanhoMaximoDoId + 1))).Valida);
    }

    [Fact]
    public void Ocorrencia_marcada_gigante_e_recusada_pelo_tamanho()
    {
        var gigante = Envelope("ocorrenciaMarcada", "{\"pagina\":1,\"ordemNaPagina\":1,\"achada\":true,\"lixo\":\"" + new string('a', LimitesDoProtocolo.TamanhoMaximoDaMensagemEmBytes) + "\"}");

        Assert.Equal(MotivoDeRejeicao.MensagemGrandeDemais, LeitorDeEventos.Ler(gigante).Motivo);
    }

    // ---------- fuzz ----------

    [Fact]
    public void Mutacoes_de_ocorrenciaMarcada_nunca_lancam_excecao_e_so_aceitam_o_que_cumpre_as_regras()
    {
        var @base = Envelope("ocorrenciaMarcada", Marcada(), "busca-12");
        var aleatorio = new Random(20261213);
        var aceitas = 0;
        for (var i = 0; i < 30_000; i++)
        {
            var c = @base.ToCharArray();
            for (var m = aleatorio.Next(1, 4); m > 0; m--)
            {
                c[aleatorio.Next(c.Length)] = (char)aleatorio.Next(32, 127);
            }

            var leitura = LeitorDeEventos.Ler(new string(c));
            Assert.True(leitura.Valida || leitura.Motivo is not null);
            if (leitura.Evento is OcorrenciaMarcada o)
            {
                aceitas++;
                Assert.InRange(o.Pagina, 1, LimitesDoProtocolo.PaginaMaxima);
                Assert.InRange(o.OrdemNaPagina, 1, LimitesDoProtocolo.OrdemNaPaginaMaxima);
                Assert.True(o.Id is null || ValidadorDeId.Valido(o.Id));
            }
        }

        Assert.True(aceitas > 0);
    }

    [Fact]
    public void Rajada_de_definirOcorrencias_aleatorios_o_validador_nunca_lanca_e_so_aceita_o_que_cumpre_as_regras()
    {
        var aleatorio = new Random(1213);
        var alfabeto = "abc áéç😀 \t\n\u0000\ud800\u007f-*\"\\xyz";
        var aceitos = 0;
        for (var i = 0; i < 30_000; i++)
        {
            var termos = new List<string>();
            for (var n = aleatorio.Next(0, 15); n > 0; n--)
            {
                var sb = new StringBuilder();
                for (var k = aleatorio.Next(0, 6); k > 0; k--)
                {
                    sb.Append(aleatorio.Next(40) == 0 ? new string('q', aleatorio.Next(150, 260)) : alfabeto[aleatorio.Next(alfabeto.Length)].ToString());
                }

                termos.Add(sb.ToString());
            }

            OcorrenciaAtual? atual = aleatorio.Next(3) == 0 ? null : new OcorrenciaAtual(aleatorio.Next(-2, 8), aleatorio.Next(-2, 8));
            var comando = new ComandoDefinirOcorrencias(termos, aleatorio.Next(2) == 0, atual);
            var motivo = ValidadorDeComandos.Validar(comando);
            if (motivo is null)
            {
                aceitos++;
                Assert.InRange(termos.Count, 1, 12);
                Assert.All(termos, t =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(t));
                    Assert.True(t.Length <= 200);
                    Assert.DoesNotContain(t, ch => char.IsControl(ch));
                    _ = new UTF8Encoding(false, true).GetBytes(t); // lanca se sobrou substituto solto
                });
                var json = SerializadorDeComandos.Serializar(comando);
                Assert.Contains("definirOcorrencias", json);
                Assert.True(json.Length < LimitesDoProtocolo.TamanhoMaximoDaMensagemEmBytes);
            }
            else
            {
                Assert.Throws<ArgumentException>(() => SerializadorDeComandos.Serializar(comando));
            }
        }

        Assert.True(aceitos > 100);
    }
}
