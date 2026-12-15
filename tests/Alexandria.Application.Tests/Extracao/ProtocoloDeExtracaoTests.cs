using System.Text;
using System.Text.Json;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;

namespace Alexandria.Application.Tests.Extracao;

/// <summary>Contrato do comando <c>extrair</c> (E5-1) no nivel do fio: serializacao, limites e recusa de pagina invalida.</summary>
public class ProtocoloDeExtracaoTests
{
    private static PaginaExtraida Pagina(int n = 12, string texto = "ol\u00E1 mundo", int imagens = 0, bool truncada = false, int ms = 3) =>
        new(n, SituacaoDaLeituraDaPagina.Ok, texto, new IndicadoresDaPagina(texto.Length, imagens, truncada, ms));

    private static MensagemDoExtrator Ler(string json) => SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void Comando_extrair_vai_e_volta_com_de_e_ignorar()
    {
        var comando = new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Extrair, "C:/p/livro.pdf", 7, [9, 11]);

        var linha = SerializadorDoProtocolo.Serializar(comando);
        var lido = SerializadorDoProtocolo.LerComando(Encoding.UTF8.GetBytes(linha));

        Assert.Equal("{\"v\":1,\"cmd\":\"extrair\",\"pdf\":\"C:/p/livro.pdf\",\"de\":7,\"ignorar\":[9,11]}", linha);
        Assert.Equal(comando.PrimeiraPagina, lido.PrimeiraPagina);
        Assert.Equal(comando.PaginasAIgnorar, lido.PaginasAIgnorar);
        Assert.Equal("extrair", lido.Comando);
    }

    [Fact]
    public void Comando_inspecionar_nao_ganhou_campos_no_fio()
    {
        var linha = SerializadorDoProtocolo.Serializar(new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Inspecionar, "C:/x.pdf"));

        Assert.Equal("{\"v\":1,\"cmd\":\"inspecionar\",\"pdf\":\"C:/x.pdf\"}", linha);
    }

    [Theory]
    [InlineData("{\"v\":1,\"cmd\":\"extrair\",\"de\":\"um\"}")]
    [InlineData("{\"v\":1,\"cmd\":\"extrair\",\"de\":1.5}")]
    [InlineData("{\"v\":1,\"cmd\":\"extrair\",\"ignorar\":\"3\"}")]
    [InlineData("{\"v\":1,\"cmd\":\"extrair\",\"ignorar\":[\"a\"]}")]
    [InlineData("{\"v\":1,\"cmd\":\"extrair\",\"de\":99999999999}")]
    public void Parametro_com_tipo_errado_e_JsonException_e_nunca_outra_coisa(string linha)
    {
        Assert.Throws<JsonException>(() => SerializadorDoProtocolo.LerComando(Encoding.UTF8.GetBytes(linha)));
    }

    [Fact]
    public void Pagina_vai_e_volta_pelo_fio_sem_perder_nada_inclusive_controle_e_acentos()
    {
        var original = Pagina(12, "li\u00E7\u00E3o\r\n\"aspas\" \\ \u0001 \uFFFE fim", imagens: 2, truncada: true, ms: 41);

        var linha = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DePagina(original));
        var lida = Ler(linha);

        Assert.DoesNotContain('\n', linha);
        Assert.DoesNotContain('\r', linha);
        Assert.True(lida.TentarObterPagina(out var recuperada));
        Assert.Equal(original, recuperada);
    }

    [Fact]
    public void Pagina_que_falhou_vai_sem_texto_e_com_detalhe()
    {
        var falha = new PaginaExtraida(5, SituacaoDaLeituraDaPagina.Falhou, string.Empty, new IndicadoresDaPagina(0, 0, false, 1), "pdfium_pagina");

        var lida = Ler(SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DePagina(falha)));

        Assert.True(lida.TentarObterPagina(out var recuperada));
        Assert.Equal(falha, recuperada);
        Assert.Equal("falhou", lida.SituacaoDaPagina);
    }

    [Fact]
    public void Inspecao_de_extrair_leva_o_motor_e_a_de_inspecionar_continua_igual()
    {
        var inspecao = new InspecaoPdf(ClasseDoPdf.Ok, 3, null, true, null);

        var comMotor = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DeInspecao(inspecao, MotoresDeExtracao.Pdfium));
        var semMotor = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DeInspecao(inspecao));

        Assert.Contains("\"motor\":\"pdfium-157.0.8100\"", comMotor, StringComparison.Ordinal);
        Assert.DoesNotContain("motor", semMotor, StringComparison.Ordinal);
        Assert.True(Ler(comMotor).TentarObterInspecao(out var lida));
        Assert.Equal(inspecao, lida);
    }

    [Fact]
    public void Fim_de_extrair_leva_a_contagem_e_o_fim_de_inspecionar_nao()
    {
        Assert.Equal("{\"v\":1,\"t\":\"fim\",\"paginas\":40}", SerializadorDoProtocolo.Serializar(MensagemDoExtrator.Fim(40)));
        Assert.Equal("{\"v\":1,\"t\":\"fim\"}", SerializadorDoProtocolo.Serializar(MensagemDoExtrator.Fim()));
    }

    [Theory]
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":0,\"s\":\"ok\",\"txt\":\"\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")] // numero < 1
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":-3,\"s\":\"ok\",\"txt\":\"\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")]
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"s\":\"ok\",\"txt\":\"\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")] // sem numero
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"txt\":\"\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")] // sem situacao
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"talvez\",\"txt\":\"\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")] // situacao desconhecida
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"ok\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")] // sem texto
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"ok\",\"txt\":\"\",\"imgs\":0,\"trunc\":false,\"ms\":0}")] // sem chars
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"ok\",\"txt\":\"\",\"chars\":-1,\"imgs\":0,\"trunc\":false,\"ms\":0}")]
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"ok\",\"txt\":\"\",\"chars\":0,\"imgs\":-1,\"trunc\":false,\"ms\":0}")]
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"ok\",\"txt\":\"\",\"chars\":0,\"imgs\":0,\"ms\":0}")] // sem trunc
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"ok\",\"txt\":\"\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":-1}")]
    [InlineData("{\"v\":1,\"t\":\"pagina\",\"n\":1,\"s\":\"falhou\",\"txt\":\"tem texto\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")] // falha com texto
    [InlineData("{\"v\":1,\"t\":\"inspecao\",\"n\":1,\"s\":\"ok\",\"txt\":\"\",\"chars\":0,\"imgs\":0,\"trunc\":false,\"ms\":0}")] // tipo errado
    public void Pagina_incompleta_ou_fora_da_faixa_nao_e_aceita(string linha)
    {
        Assert.False(Ler(linha).TentarObterPagina(out _));
    }

    [Fact]
    public void Pagina_com_texto_acima_do_limite_de_caracteres_nao_e_aceita_e_no_limite_e()
    {
        var noLimite = new string('a', ProtocoloDoExtrator.LimiteDeCaracteresPorPagina);
        var acima = new string('a', ProtocoloDoExtrator.LimiteDeCaracteresPorPagina + 1);

        Assert.True(Ler(SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DePagina(Pagina(texto: noLimite)))).TentarObterPagina(out _));
        Assert.False(Ler(SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DePagina(Pagina(texto: acima)))).TentarObterPagina(out _));
    }

    [Fact]
    public void Detalhe_de_pagina_grande_demais_nao_e_aceito()
    {
        var pagina = new PaginaExtraida(1, SituacaoDaLeituraDaPagina.Falhou, string.Empty, new IndicadoresDaPagina(0, 0, false, 0), new string('x', 65));

        Assert.False(Ler(SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DePagina(pagina))).TentarObterPagina(out _));
    }

    [Fact]
    public void Pior_pagina_possivel_cabe_no_limite_de_linha_de_saida_e_nao_cabe_no_de_entrada()
    {
        // 100.000 caracteres, todos de controle (escapados em 6 bytes cada): o pior caso do JSON.
        var pior = new string('\u0001', ProtocoloDoExtrator.LimiteDeCaracteresPorPagina);
        var linha = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DePagina(Pagina(int.MaxValue, pior, int.MaxValue, true, int.MaxValue)));
        var bytes = Encoding.UTF8.GetByteCount(linha);

        Assert.True(bytes < ProtocoloDoExtrator.LimiteDeLinhaDaPaginaEmBytes, $"{bytes} bytes");
        Assert.True(bytes > ProtocoloDoExtrator.LimiteDeLinhaEmBytes, "o limite de 64 KiB nao serviria para paginas: por isso existe o de 1 MiB");
    }

    [Fact]
    public void Pior_pagina_de_caracteres_fora_do_plano_basico_tambem_cabe()
    {
        // Cada emoji ocupa 2 unidades UTF-16 e 4 bytes em UTF-8 (nao e escapado): 2 bytes por unidade.
        var pior = string.Concat(Enumerable.Repeat("\uD83D\uDE00", ProtocoloDoExtrator.LimiteDeCaracteresPorPagina / 2));

        var linha = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DePagina(Pagina(1, pior)));

        Assert.True(Encoding.UTF8.GetByteCount(linha) < ProtocoloDoExtrator.LimiteDeLinhaDaPaginaEmBytes);
    }

    [Fact]
    public void Codigos_de_saida_incluem_o_limite_excedido_e_continuam_distintos()
    {
        int[] saidas =
        [
            ProtocoloDoExtrator.CodigosDeSaida.Sucesso,
            ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida,
            ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido,
            ProtocoloDoExtrator.CodigosDeSaida.ErroInterno,
            ProtocoloDoExtrator.CodigosDeSaida.Cancelado,
            ProtocoloDoExtrator.CodigosDeSaida.LimiteExcedido,
        ];

        Assert.Equal(saidas.Length, saidas.Distinct().Count());
        Assert.Equal(6, ProtocoloDoExtrator.CodigosDeSaida.LimiteExcedido);
    }

    [Fact]
    public void Limites_do_protocolo_sao_os_documentados()
    {
        Assert.Equal(1, ProtocoloDoExtrator.Versao);
        Assert.Equal(64 * 1024, ProtocoloDoExtrator.LimiteDeLinhaEmBytes);
        Assert.Equal(1024 * 1024, ProtocoloDoExtrator.LimiteDeLinhaDaPaginaEmBytes);
        Assert.Equal(100_000, ProtocoloDoExtrator.LimiteDeCaracteresPorPagina);
        Assert.Equal(20_000, ProtocoloDoExtrator.LimiteDePaginas);
        Assert.Equal(64, ProtocoloDoExtrator.LimiteDePaginasAIgnorar);
    }

    [Fact]
    public void Comando_com_ignorar_no_limite_cabe_na_linha_de_comando()
    {
        var ignorar = Enumerable.Range(int.MaxValue - ProtocoloDoExtrator.LimiteDePaginasAIgnorar, ProtocoloDoExtrator.LimiteDePaginasAIgnorar).ToArray();
        var comando = new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Extrair, "C:\\" + new string('a', 4000), int.MaxValue, ignorar);

        Assert.True(Encoding.UTF8.GetByteCount(SerializadorDoProtocolo.Serializar(comando)) < ProtocoloDoExtrator.LimiteDeLinhaEmBytes);
    }
}
