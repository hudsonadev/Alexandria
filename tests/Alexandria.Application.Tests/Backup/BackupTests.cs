using Alexandria.Application.Backup;
using Alexandria.Application.Erros;

namespace Alexandria.Application.Tests.Backup;

public class BackupTests
{
    [Fact]
    public void Codigos_do_backup_mantem_o_texto_estavel_e_tem_mensagem_sem_caminho()
    {
        // O texto do codigo e contrato (log, teste e UI).
        Assert.Equal("backup_destino_invalido", CodigosDeErro.Backup.DestinoInvalido.Valor);
        Assert.Equal("backup_sem_espaco", CodigosDeErro.Backup.SemEspaco.Valor);
        Assert.Equal("backup_falha_snapshot", CodigosDeErro.Backup.FalhaNoSnapshot.Valor);
        Assert.Equal("backup_falha_empacotar", CodigosDeErro.Backup.FalhaAoEmpacotar.Valor);
        Assert.Equal("backup_verificacao_falhou", CodigosDeErro.Backup.VerificacaoFalhou.Valor);
        foreach (var codigo in new[]
        {
            CodigosDeErro.Backup.DestinoInvalido, CodigosDeErro.Backup.SemEspaco,
            CodigosDeErro.Backup.FalhaNoSnapshot, CodigosDeErro.Backup.FalhaAoEmpacotar, CodigosDeErro.Backup.VerificacaoFalhou,
        })
        {
            Assert.Contains(codigo, CodigosDeErro.Todos);
            Assert.DoesNotContain(@"\", CodigosDeErro.MensagemPadrao(codigo));
        }
    }

    [Fact]
    public void InfoBackup_tem_aviso_quando_ha_ausentes_ou_divergentes()
    {
        var contagens = new ContagensDoBackup(1, 2, 3, 4);

        var limpo = new InfoBackup(@"C:\b\x.alexandria-backup", 10, DateTimeOffset.UnixEpoch, 1, "1.0", 1, contagens, 1, [], []);
        var ausente = limpo with { Ausentes = ["livros/a/b.pdf"] };
        var divergente = limpo with { Divergentes = ["livros/a/b.pdf"] };

        Assert.False(limpo.TemAviso);
        Assert.True(ausente.TemAviso);
        Assert.True(divergente.TemAviso);
        Assert.Equal("x.alexandria-backup", limpo.NomeDoArquivo);
    }

    [Fact]
    public void As_etapas_do_progresso_estao_na_ordem_do_fluxo()
    {
        Assert.True(EtapaDoBackup.Snapshot < EtapaDoBackup.Empacotando);
        Assert.True(EtapaDoBackup.Empacotando < EtapaDoBackup.Verificando);
        Assert.True(EtapaDoBackup.Verificando < EtapaDoBackup.Concluindo);
    }
}
