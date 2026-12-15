using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Backup;

public class RestauracaoAgendadaTests
{
    [Fact]
    public void Codigos_da_restauracao_mantem_o_texto_estavel_e_a_mensagem_sem_caminho()
    {
        var esperados = new Dictionary<CodigoErro, string>
        {
            [CodigosDeErro.Restauracao.NaoAgendada] = "restauracao_nao_agendada",
            [CodigosDeErro.Restauracao.AreaAlterada] = "restauracao_area_alterada",
            [CodigosDeErro.Restauracao.DiarioInvalido] = "restauracao_diario_invalido",
            [CodigosDeErro.Restauracao.AnteriorPendente] = "restauracao_anterior_pendente",
            [CodigosDeErro.Restauracao.TrocaFalhou] = "restauracao_troca_falhou",
            [CodigosDeErro.Restauracao.DadosIrrecuperaveis] = "restauracao_dados_irrecuperaveis",
            [CodigosDeErro.Restauracao.EstadoAmbiguo] = "restauracao_estado_ambiguo",
        };

        foreach (var (codigo, texto) in esperados)
        {
            Assert.Equal(texto, codigo.Valor);
            Assert.Contains(codigo, CodigosDeErro.Todos);
            var mensagem = CodigosDeErro.MensagemPadrao(codigo);
            Assert.EndsWith(".", mensagem);
            Assert.DoesNotContain(@"\", mensagem);
            Assert.DoesNotContain(@":\", mensagem);
        }
    }

    [Fact]
    public void Sem_restauracao_pendente_o_resultado_nao_tem_livros_e_a_partida_pode_abrir()
    {
        var r = ResultadoDaRecuperacao.NadaAFazer;

        Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, r.Desfecho);
        Assert.Equal(0, r.LivrosRestaurados);
        Assert.True(r.PodeAbrir);
        Assert.Empty(r.EventosOuVazio);
    }

    [Theory]
    [InlineData(DesfechoDaRecuperacao.NadaAFazer, true)]
    [InlineData(DesfechoDaRecuperacao.Restaurado, true)]
    [InlineData(DesfechoDaRecuperacao.NaoRestaurado, true)]
    [InlineData(DesfechoDaRecuperacao.OutraInstanciaViva, true)]
    [InlineData(DesfechoDaRecuperacao.DadosIrrecuperaveis, false)]
    public void So_dados_irrecuperaveis_impede_a_abertura(DesfechoDaRecuperacao desfecho, bool podeAbrir)
    {
        Assert.Equal(podeAbrir, new ResultadoDaRecuperacao(desfecho).PodeAbrir);
    }

    [Fact]
    public void Livros_restaurados_so_contam_quando_restaurou()
    {
        var contagens = new ContagensDoBackup(16, 3, 4, 5);

        Assert.Equal(16, new ResultadoDaRecuperacao(DesfechoDaRecuperacao.Restaurado, Guid.NewGuid(), "x", contagens).LivrosRestaurados);
        Assert.Equal(0, new ResultadoDaRecuperacao(DesfechoDaRecuperacao.NaoRestaurado, Guid.NewGuid(), "x", contagens).LivrosRestaurados);
    }

    [Fact]
    public void Restauracao_agendada_sempre_exige_reinicio()
    {
        var a = new RestauracaoAgendada(Guid.NewGuid(), "ALEXANDRIA.alexandria-backup", new ContagensDoBackup(1, 0, 0, 0), null, false, [], DateTimeOffset.UtcNow);

        Assert.True(a.ExigeReinicio);
    }
}
