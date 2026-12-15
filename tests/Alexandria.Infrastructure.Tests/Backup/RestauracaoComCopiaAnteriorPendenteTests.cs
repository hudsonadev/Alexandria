using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Infrastructure.Backup;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// E6-5: se ficou uma <c>dados.anterior</c> de uma troca que nao terminou, a recuperacao da partida cancelaria qualquer restauracao nova.
/// Por isso a INSPECAO (logo ao escolher o arquivo) ja recusa com <c>restauracao_anterior_pendente</c> e o detalhe tipado para "Mostrar na pasta";
/// o PREPARO repete a recusa (defesa em profundidade). Nada e escrito nem apagado.
/// </summary>
public sealed class RestauracaoComCopiaAnteriorPendenteTests : IDisposable
{
    private readonly AmbienteDeBackup _a = new();

    public void Dispose() => _a.Dispose();

    private InspetorDeBackup InspetorComPastas() => new(_a.Banco, RestauracaoDeTeste.Scripts.Count, _a.Pastas);

    private string CriarAnterior()
    {
        var anterior = Path.Combine(_a.Pastas.Raiz, DiarioDaRestauracao.PastaAnterior);
        Directory.CreateDirectory(Path.Combine(anterior, "livros"));
        File.WriteAllText(Path.Combine(anterior, "marca.txt"), "copia que nao pode ser perdida");
        return anterior;
    }

    [Fact]
    public async Task Inspecao_recusa_logo_com_o_codigo_mensagem_sem_caminho_e_detalhe_para_mostrar_na_pasta()
    {
        var pacote = await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 1);
        var anterior = CriarAnterior();
        var arvoreAntes = RestauracaoDeTeste.Arvore(_a.Pastas.Raiz);

        var r = await InspetorComPastas().ExecutarAsync(pacote, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.AnteriorPendente, r.Erro.Codigo);
        Assert.Equal(CodigosDeErro.MensagemPadrao(CodigosDeErro.Restauracao.AnteriorPendente), r.Erro.Mensagem);
        Assert.DoesNotContain(@":\", r.Erro.Mensagem);
        Assert.DoesNotContain(_a.Raiz, r.Erro.Mensagem);
        var detalhe = r.Erro.ObterDetalhe();
        Assert.Equal(SubcausaDoErro.CopiaAnteriorPendente, detalhe!.Subcausa);
        Assert.True(detalhe.PodeMostrarNaPasta);
        RestauracaoDeTeste.AssertIgual(arvoreAntes, RestauracaoDeTeste.Arvore(_a.Pastas.Raiz), "a raiz do app");
        Assert.True(File.Exists(Path.Combine(anterior, "marca.txt")));
    }

    [Fact]
    public async Task A_recusa_vale_mesmo_para_um_arquivo_que_nem_e_backup()
    {
        CriarAnterior();
        var lixo = Path.Combine(_a.Raiz, "lixo.alexandria-backup");
        await File.WriteAllTextAsync(lixo, "nao e zip");

        var r = await InspetorComPastas().ExecutarAsync(lixo, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Restauracao.AnteriorPendente, r.Erro.Codigo); // a causa que a pessoa resolve vem antes
    }

    [Fact]
    public async Task Sem_copia_anterior_a_inspecao_segue_normal_e_apos_apagar_ela_volta_a_funcionar()
    {
        var pacote = await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 1);
        var anterior = CriarAnterior();
        var inspetor = InspetorComPastas();
        Assert.True((await inspetor.ExecutarAsync(pacote, CancellationToken.None)).Falhou);

        Directory.Delete(anterior, recursive: true); // a pessoa resolveu

        Assert.True((await inspetor.ExecutarAsync(pacote, CancellationToken.None)).Sucesso);
    }

    [Fact]
    public async Task Preparo_tambem_recusa_e_nao_cria_area_nem_toca_nos_dados()
    {
        var pacote = await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 1);
        CriarAnterior();
        var dadosAntes = RestauracaoDeTeste.Arvore(_a.Pastas.Dados);

        var r = await RestauracaoDeTeste.Preparar(_a).ExecutarAsync(pacote, null, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Restauracao.AnteriorPendente, r.Erro.Codigo);
        Assert.True(r.Erro.ObterDetalhe()!.PodeMostrarNaPasta);
        Assert.Empty(RestauracaoDeTeste.AreasDeRestauracao(_a));
        RestauracaoDeTeste.AssertIgual(dadosAntes, RestauracaoDeTeste.Arvore(_a.Pastas.Dados), "dados\\");
    }

    [Fact]
    public async Task Inspetor_sem_pastas_nao_faz_a_checagem_compatibilidade_com_o_E6_3()
    {
        var pacote = await RestauracaoDeTeste.CriarBackupBomAsync(_a, livros: 1);
        CriarAnterior();

        Assert.True((await RestauracaoDeTeste.Inspetor(_a).ExecutarAsync(pacote, CancellationToken.None)).Sucesso);
    }
}
