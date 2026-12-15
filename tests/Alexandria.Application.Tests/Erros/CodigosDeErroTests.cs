using System.Reflection;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Erros;

public class CodigosDeErroTests
{
    private static IReadOnlyList<CodigoErro> Declarados() =>
        typeof(CodigosDeErro).GetNestedTypes(BindingFlags.Public)
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f.FieldType == typeof(CodigoErro))
            .Select(f => (CodigoErro)f.GetValue(null)!)
            .ToList();

    [Fact]
    public void Todo_codigo_declarado_esta_no_catalogo_e_o_catalogo_nao_tem_codigo_sem_declaracao()
    {
        var declarados = Declarados();

        Assert.NotEmpty(declarados);
        Assert.Equal(declarados.Order(Comparer<CodigoErro>.Create((a, b) => string.CompareOrdinal(a.Valor, b.Valor))),
            CodigosDeErro.Todos.Order(Comparer<CodigoErro>.Create((a, b) => string.CompareOrdinal(a.Valor, b.Valor))));
    }

    [Fact]
    public void Valores_sao_unicos_e_em_snake_case_sem_acento()
    {
        var valores = Declarados().Select(c => c.Valor).ToList();

        Assert.Equal(valores.Count, valores.Distinct().Count());
        Assert.All(valores, v => Assert.Matches("^[a-z]+(_[a-z]+)*$", v));
    }

    [Fact]
    public void Todo_codigo_tem_mensagem_padrao_sem_caminho()
    {
        foreach (var codigo in CodigosDeErro.Todos)
        {
            var mensagem = CodigosDeErro.MensagemPadrao(codigo);

            Assert.False(string.IsNullOrWhiteSpace(mensagem), codigo.Valor);
            Assert.DoesNotContain(@":\", mensagem);
            Assert.DoesNotContain("\\", mensagem);
            Assert.DoesNotContain("/", mensagem);
            Assert.EndsWith(".", mensagem);
        }
    }

    [Fact]
    public void ErroPadrao_junta_o_codigo_e_a_mensagem_do_catalogo()
    {
        var erro = CodigosDeErro.ErroPadrao(CodigosDeErro.Importacao.NaoEPdf);

        Assert.Equal(CodigosDeErro.Importacao.NaoEPdf, erro.Codigo);
        Assert.Equal(CodigosDeErro.MensagemPadrao(CodigosDeErro.Importacao.NaoEPdf), erro.Mensagem);
    }

    [Fact]
    public void Codigo_fora_do_catalogo_e_defeito()
    {
        Assert.Throws<ArgumentException>(() => CodigosDeErro.MensagemPadrao(new CodigoErro("inventado")));
    }

    [Fact]
    public void Codigos_conhecidos_mantem_o_texto_estavel()
    {
        // O texto do codigo e contrato (log, teste, UI): mudar e quebra.
        Assert.Equal("arquivo_ausente", CodigosDeErro.Armazenamento.ArquivoAusente.Valor);
        Assert.Equal("extrator_caiu", CodigosDeErro.Extracao.ExtratorCaiu.Valor);
        Assert.Equal("pdf_protegido_por_senha", CodigosDeErro.Importacao.PdfProtegidoPorSenha.Valor);
        Assert.Equal("falha_ao_gravar", CodigosDeErro.Persistencia.FalhaAoGravar.Valor);
    }
}
