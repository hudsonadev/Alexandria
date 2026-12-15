using System.Reflection;
using System.Text;
using System.Text.Json;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Extracao;

public class ProtocoloDoExtratorTests
{
    public static TheoryData<ClasseDoPdf> TodasAsClasses() => new(Enum.GetValues<ClasseDoPdf>());

    [Theory]
    [MemberData(nameof(TodasAsClasses))]
    public void Toda_classe_tem_nome_no_fio_que_volta_para_a_mesma_classe(ClasseDoPdf classe)
    {
        var nome = ProtocoloDoExtrator.NomeNoFio(classe);

        Assert.True(ProtocoloDoExtrator.TentarLerClasse(nome, out var lida));
        Assert.Equal(classe, lida);
    }

    [Fact]
    public void Nomes_no_fio_sao_unicos_e_em_snake_case()
    {
        var nomes = Enum.GetValues<ClasseDoPdf>().Select(ProtocoloDoExtrator.NomeNoFio).ToList();

        Assert.Equal(nomes.Count, nomes.Distinct().Count());
        Assert.All(nomes, n => Assert.Matches("^[a-z]+(_[a-z]+)*$", n));
        Assert.Equal("protegido_com_senha_para_abrir", ProtocoloDoExtrator.NomeNoFio(ClasseDoPdf.ProtegidoPorSenha));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("OK")]
    [InlineData("corrompido")]
    public void Nome_desconhecido_nao_vira_classe(string? nome)
    {
        Assert.False(ProtocoloDoExtrator.TentarLerClasse(nome, out _));
    }

    [Fact]
    public void Nome_no_fio_de_valor_fora_do_enum_e_defeito()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ProtocoloDoExtrator.NomeNoFio((ClasseDoPdf)999));
    }

    [Fact]
    public void Inspecao_completa_vai_e_volta_pelo_fio_sem_perder_nada()
    {
        var original = new InspecaoPdf(
            ClasseDoPdf.Ok,
            346,
            new MetadadosPdf("Titulo \u00E7\u00E3o \u2603", "Autor", "Assunto", "a; b", "Criador", "Produtor", "D:20260102030405Z"),
            true,
            "detalhe");

        var linha = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DeInspecao(original));
        var lida = SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(linha));

        Assert.DoesNotContain('\n', linha);
        Assert.True(lida.TentarObterInspecao(out var recuperada));
        Assert.Equal(original, recuperada);
    }

    [Fact]
    public void Campos_nulos_nao_vao_ao_fio_e_metadados_vazios_somem()
    {
        var linha = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DeInspecao(
            new InspecaoPdf(ClasseDoPdf.Vazio, 0, new MetadadosPdf(null, null, null, null, null, null, null), false, null)));

        Assert.Equal("{\"v\":1,\"t\":\"inspecao\",\"classe\":\"vazio\",\"paginas\":0,\"temTexto\":false}", linha);
    }

    [Fact]
    public void Mensagem_mais_pesada_possivel_cabe_no_limite_de_linha()
    {
        var pesado = new string('\u00E7', 500);
        var meta = new MetadadosPdf(pesado, pesado, pesado, pesado, pesado, pesado, pesado);

        var linha = SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DeInspecao(new InspecaoPdf(ClasseDoPdf.Ok, int.MaxValue, meta, true, "x")));

        Assert.True(Encoding.UTF8.GetByteCount(linha) < ProtocoloDoExtrator.LimiteDeLinhaEmBytes);
    }

    [Fact]
    public void Comando_vai_e_volta()
    {
        var comando = new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Inspecionar, "C:/pasta/livro.pdf");

        var lido = SerializadorDoProtocolo.LerComando(Encoding.UTF8.GetBytes(SerializadorDoProtocolo.Serializar(comando)));

        Assert.Equal(comando, lido);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("42")]
    [InlineData("{\"v\":\"1\"}")]
    [InlineData("{")]
    public void Linha_que_nao_e_objeto_do_protocolo_lanca_JsonException_e_nunca_outra_coisa(string linha)
    {
        var bytes = Encoding.UTF8.GetBytes(linha);

        Assert.Throws<JsonException>(() => SerializadorDoProtocolo.LerComando(bytes));
        Assert.Throws<JsonException>(() => SerializadorDoProtocolo.LerMensagem(bytes));
    }

    [Theory]
    [InlineData("{\"v\":1,\"t\":\"inspecao\",\"classe\":\"ok\",\"paginas\":-1,\"temTexto\":true}")]
    [InlineData("{\"v\":1,\"t\":\"inspecao\",\"classe\":\"ok\",\"temTexto\":true}")]
    [InlineData("{\"v\":1,\"t\":\"inspecao\",\"classe\":\"ok\",\"paginas\":3}")]
    [InlineData("{\"v\":1,\"t\":\"inspecao\",\"classe\":\"corrompido\",\"paginas\":3,\"temTexto\":true}")]
    [InlineData("{\"v\":1,\"t\":\"fim\"}")]
    public void Inspecao_incompleta_ou_invalida_nao_e_aceita(string linha)
    {
        var mensagem = SerializadorDoProtocolo.LerMensagem(Encoding.UTF8.GetBytes(linha));

        Assert.False(mensagem.TentarObterInspecao(out _));
    }

    [Fact]
    public void Codigos_de_saida_sao_distintos_e_zero_e_so_sucesso()
    {
        int[] saidas =
        [
            ProtocoloDoExtrator.CodigosDeSaida.Sucesso,
            ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida,
            ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido,
            ProtocoloDoExtrator.CodigosDeSaida.ErroInterno,
            ProtocoloDoExtrator.CodigosDeSaida.Cancelado,
        ];

        Assert.Equal(saidas.Length, saidas.Distinct().Count());
        Assert.Equal(0, ProtocoloDoExtrator.CodigosDeSaida.Sucesso);
        Assert.All(saidas.Skip(1), s => Assert.NotEqual(0, s));
    }
}
