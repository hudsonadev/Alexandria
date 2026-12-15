using Alexandria.Application.Backup;
using Alexandria.Application.Erros;

namespace Alexandria.Application.Tests.Backup;

public class ProgressoEErrosDoBackupTests
{
    [Fact]
    public void Os_codigos_do_E6_5_mantem_o_texto_estavel_estao_no_catalogo_e_tem_mensagem_sem_caminho()
    {
        var esperados = new Dictionary<string, Alexandria.Domain.CodigoErro>
        {
            ["operacao_bloqueada_pelo_backup"] = CodigosDeErro.Backup.OperacaoBloqueada,
            ["backup_ocupado"] = CodigosDeErro.Backup.Ocupado,
            ["restauracao_reinicio_falhou"] = CodigosDeErro.Restauracao.ReinicioFalhou,
        };

        foreach (var (texto, codigo) in esperados)
        {
            Assert.Equal(texto, codigo.Valor);
            Assert.Contains(codigo, CodigosDeErro.Todos);
            var mensagem = CodigosDeErro.MensagemPadrao(codigo);
            Assert.EndsWith(".", mensagem);
            Assert.DoesNotContain(@"\", mensagem);
        }
    }

    [Fact]
    public void Todas_as_etapas_do_backup_e_da_restauracao_viram_uma_etapa_unificada_distinta_com_numero_de_1_a_4()
    {
        var unificadas = new List<EtapaDaOperacao>();
        foreach (var etapa in Enum.GetValues<EtapaDoBackup>())
        {
            var p = ProgressoDaOperacao.De(new ProgressoBackup(etapa, 1, 2, 3, 4));
            Assert.Equal(TipoDeOperacaoDeBackup.Backup, p.Tipo);
            Assert.Equal(etapa.ToString(), p.Etapa.ToString()); // mesmo nome
            unificadas.Add(p.Etapa);
        }

        foreach (var etapa in Enum.GetValues<EtapaDaRestauracao>())
        {
            var p = ProgressoDaOperacao.De(new ProgressoDaRestauracao(etapa, 1, 2, 3, 4));
            Assert.Equal(TipoDeOperacaoDeBackup.Restauracao, p.Tipo);
            Assert.Equal(etapa.ToString(), p.Etapa.ToString());
            unificadas.Add(p.Etapa);
        }

        Assert.Equal(Enum.GetValues<EtapaDaOperacao>().Length, unificadas.Distinct().Count());
        Assert.All(unificadas, e => Assert.InRange(new ProgressoDaOperacao(TipoDeOperacaoDeBackup.Backup, e, 0, 1, 0, 0).NumeroDaEtapa, 1, 4));
    }

    [Theory]
    [InlineData(50, 100, 0, 0, 0.5)]
    [InlineData(0, 0, 3, 4, 0.75)]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(200, 100, 0, 0, 1)]
    public void A_fracao_da_etapa_usa_bytes_quando_ha_total_e_senao_arquivos(long bytes, long totais, int atual, int total, double esperado)
    {
        var p = new ProgressoDaOperacao(TipoDeOperacaoDeBackup.Backup, EtapaDaOperacao.Empacotando, atual, total, bytes, totais);

        Assert.Equal(esperado, p.FracaoDaEtapa);
        Assert.Equal(4, p.TotalDeEtapas);
    }
}
