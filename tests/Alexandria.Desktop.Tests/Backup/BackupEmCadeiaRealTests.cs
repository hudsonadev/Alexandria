using System.Security.Cryptography;
using System.Text.Json;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Backup;
using Alexandria.Application.Persistencia;
using Alexandria.Desktop.Backup;
using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Estante.Dialogos;
using Alexandria.Desktop.Tests.Composicao;
using Alexandria.Desktop.Tests.Estante;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Desktop.Tests.Backup;

/// <summary>
/// Um teste de integracao por fluxo (E6-5 parte 2): a TELA (ViewModel + dialogos) sobre a logica REAL (ServicoDeBackup e Infrastructure) numa raiz
/// temporaria, com os 16 livros da amostra COPIADOS (livros/ so e lida; os hashes da origem sao conferidos antes e depois contra o manifesto).
/// Seletores, reinicio, encerramento e Explorer sao falsos; nada toca %LocalAppData%.
/// </summary>
[Collection(ColecaoWpf.Nome)]
public sealed class BackupEmCadeiaRealTests
{
    private const string Versao = "teste-e6-5";

    private sealed record ItemDoManifesto(string Nome, long Tamanho, string Sha256);

    private static string? PastaDaAmostra()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_AMOSTRA") is { Length: > 0 } env && Directory.Exists(env))
        {
            return env;
        }

        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidata = Path.Combine(d.FullName, "livros");
            if (File.Exists(Path.Combine(d.FullName, "Alexandria.sln")) && Directory.Exists(candidata))
            {
                return candidata;
            }
        }

        return null;
    }

    private static List<ItemDoManifesto> Manifesto()
    {
        // O manifesto mora em tests/fixtures (o projeto do Desktop nao o copia para a saida): sobe ate a raiz do repositorio.
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "tests", "fixtures", "amostra-manifesto.json")))
        {
            d = d.Parent;
        }

        var json = File.ReadAllText(Path.Combine(d!.FullName, "tests", "fixtures", "amostra-manifesto.json"));
        using var doc = JsonDocument.Parse(json);
        return [.. doc.RootElement.GetProperty("arquivos").EnumerateArray().Select(a =>
            new ItemDoManifesto(a.GetProperty("nome").GetString()!, a.GetProperty("tamanho").GetInt64(), a.GetProperty("sha256").GetString()!))];
    }

    private static string Hash(string caminho)
    {
        using var f = File.OpenRead(caminho);
        return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
    }

    /// <summary>Copia os PDFs da amostra para uma pasta temporaria e confere os hashes da origem contra o manifesto. Sem amostra, o teste nao tem o que provar.</summary>
    private static (string Pasta, List<ItemDoManifesto> Itens)? CopiarAmostra(string destino)
    {
        var origem = PastaDaAmostra();
        if (origem is null)
        {
            return null;
        }

        var itens = Manifesto();
        Directory.CreateDirectory(destino);
        foreach (var item in itens)
        {
            var arquivo = Path.Combine(origem, item.Nome);
            Assert.Equal(item.Sha256, Hash(arquivo)); // a amostra esta intacta ANTES
            File.Copy(arquivo, Path.Combine(destino, item.Nome));
        }

        return (destino, itens);
    }

    private static void ConferirAmostraIntacta(List<ItemDoManifesto> itens)
    {
        var origem = PastaDaAmostra()!;
        foreach (var item in itens)
        {
            Assert.Equal(item.Sha256, Hash(Path.Combine(origem, item.Nome))); // ...e DEPOIS
        }
    }

    private static async Task ImportarAsync(Partida partida, string pdf, string titulo)
    {
        var armazenamento = partida.Servicos.GetRequiredService<IArmazenamentoArquivos>();
        var instante = DateTimeOffset.UtcNow;
        var staging = (await armazenamento.CopiarParaStagingAsync(pdf, null, CancellationToken.None)).Valor;
        var id = LivroId.Novo(instante);
        var relativo = (await armazenamento.ConfirmarAsync(staging, id, Path.GetFileName(pdf), CancellationToken.None)).Valor;
        var livro = new Livro(
            id, titulo, null, null, null, null, FonteDosMetadados.Pdf, relativo, Path.GetFileName(pdf), staging.TamanhoBytes, staging.Hash, 10,
            SituacaoTexto.NaoIndexado, 0, instante, null);
        await using var trabalho = await partida.Servicos.GetRequiredService<IFabricaDeUnidadeDeTrabalho>().CriarAsync(CancellationToken.None);
        await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
        await trabalho.ConfirmarAsync(CancellationToken.None);
    }

    private static int LivrosNoBanco(string banco)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        c.Open();
        using var comando = c.CreateCommand();
        comando.CommandText = "SELECT count(*) FROM book";
        return Convert.ToInt32(comando.ExecuteScalar());
    }

    private static string[] PdfsDosDados(string raiz) => Directory.GetFiles(Path.Combine(raiz, "dados", "livros"), "*.pdf", SearchOption.AllDirectories);

    private static (Cenario Cenario, BackupDaEstanteViewModel Backup) Montar(Partida partida, EscolhedorFalso escolhedor, ReiniciadorFalso reiniciador, EncerradorFalso encerrador, FechadorFalso fechador)
    {
        var cenario = new Cenario();
        var backup = new BackupDaEstanteViewModel(
            partida.Servicos.GetRequiredService<IServicoDeBackup>(), cenario.Estante, escolhedor, cenario.Explorador, reiniciador, fechador, encerrador,
            new LocaisFalsos(), new DespachanteImediato(), cenario.Relogio, NullLogger<BackupDaEstanteViewModel>.Instance, Versao);
        return (cenario, backup);
    }

    private static async Task<T> Esperar<T>(Cenario c) where T : class
    {
        await Cenario.AguardarAsync(() => c.Estante.Dialogos.Atual is T, "dialogo " + typeof(T).Name);
        return (T)(object)c.Estante.Dialogos.Atual!;
    }

    [Fact]
    public async Task Fluxo_de_backup_pela_tela_grava_o_arquivo_real_avisa_Backup_salvo_e_nao_toca_na_amostra()
    {
        using var raiz = new RaizTemporaria();
        var amostra = CopiarAmostra(raiz.Caminho + "-amostra");
        if (amostra is null)
        {
            return; // sem livros/ nesta maquina
        }

        var destino = raiz.Caminho + "-destino";
        Directory.CreateDirectory(destino);
        try
        {
            using var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));
            Assert.Equal(DesfechoDaPartida.Aberto, partida.Desfecho);
            foreach (var item in amostra.Value.Itens)
            {
                await ImportarAsync(partida, Path.Combine(amostra.Value.Pasta, item.Nome), Path.GetFileNameWithoutExtension(item.Nome));
            }

            var escolhedor = new EscolhedorFalso { Pasta = destino };
            var (cenario, backup) = Montar(partida, escolhedor, new ReiniciadorFalso(new RegistroDeOrdem()), new EncerradorFalso(new RegistroDeOrdem()), new FechadorFalso(new RegistroDeOrdem()));
            using var _ = cenario;
            using var __ = backup;

            await backup.FazerBackupEmOutraPastaCommand.ExecuteAsync(null);

            var aviso = Assert.Single(cenario.Estante.Avisos.Ativos);
            Assert.Equal("Backup salvo", aviso.Titulo);
            var arquivo = Assert.Single(Directory.GetFiles(destino, "*.alexandria-backup"));
            Assert.Contains(arquivo, aviso.Rodape);
            Assert.Equal(EstadoDoBackup.Ocioso, partida.Servicos.GetRequiredService<IServicoDeBackup>().Estado);
            Assert.False(backup.MostrarBackupNaBarra);
            Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(raiz.Caminho, "temp")));
            Assert.Equal(16, PdfsDosDados(raiz.Caminho).Length);
            foreach (var pdf in PdfsDosDados(raiz.Caminho))
            {
                Assert.Contains(amostra.Value.Itens, i => i.Sha256 == Hash(pdf)); // o app guarda bytes identicos aos da amostra
            }

            ConferirAmostraIntacta(amostra.Value.Itens);
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            Directory.Delete(destino, recursive: true);
            Directory.Delete(amostra.Value.Pasta, recursive: true);
        }
    }

    [Fact]
    public async Task Fluxo_de_restauracao_pela_tela_confere_pergunta_prepara_reinicia_e_a_proxima_partida_volta_aos_16_livros()
    {
        using var raiz = new RaizTemporaria();
        var amostra = CopiarAmostra(raiz.Caminho + "-amostra");
        if (amostra is null)
        {
            return;
        }

        var destino = raiz.Caminho + "-destino";
        Directory.CreateDirectory(destino);
        try
        {
            var banco = Path.Combine(raiz.Caminho, "dados", "alexandria.db");
            var ordem = new RegistroDeOrdem();
            var reiniciador = new ReiniciadorFalso(ordem);
            var encerrador = new EncerradorFalso(ordem);
            var escolhedor = new EscolhedorFalso { Pasta = destino };
            using (var partida = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1")))
            {
                foreach (var item in amostra.Value.Itens)
                {
                    await ImportarAsync(partida, Path.Combine(amostra.Value.Pasta, item.Nome), Path.GetFileNameWithoutExtension(item.Nome));
                }

                var (cenario, backup) = Montar(partida, escolhedor, reiniciador, encerrador, new FechadorFalso(ordem));
                using var _ = cenario;
                using var __ = backup;
                await backup.FazerBackupEmOutraPastaCommand.ExecuteAsync(null);
                var arquivo = Assert.Single(Directory.GetFiles(destino, "*.alexandria-backup"));

                // Depois do backup entra um livro extra (sintetico): a restauracao precisa tira-lo.
                var extra = Path.Combine(raiz.Caminho + "-amostra", "extra.pdf");
                var bytes = new byte[8_000];
                new Random(7).NextBytes(bytes);
                "%PDF-1.4\n"u8.CopyTo(bytes);
                await File.WriteAllBytesAsync(extra, bytes);
                await ImportarAsync(partida, extra, "Extra");
                File.Delete(extra);
                Assert.Equal(17, PdfsDosDados(raiz.Caminho).Length);

                escolhedor.Arquivo = arquivo;
                var fluxo = backup.RestaurarCommand.ExecuteAsync(null);
                var pergunta = await Esperar<RestaurarViewModel>(cenario);
                Assert.Equal("Livros", pergunta.Tabela[0].Rotulo);
                Assert.Equal("17", pergunta.Tabela[0].Agora);
                Assert.Equal("16", pergunta.Tabela[0].NoBackup);
                pergunta.RestaurarCommand.Execute(null);
                var reiniciando = await Esperar<ReiniciandoViewModel>(cenario);
                Assert.Contains("16 livros", reiniciando.Conferido);
                cenario.Relogio.Avancar(TextosDeBackup.TempoMinimoDoReiniciando);
                await fluxo;
                await Cenario.AguardarAsync(() => encerrador.Chamadas == 1, "encerrar");

                Assert.Equal(["fechar-leitor", "reiniciar", "encerrar"], ordem.Passos);
                Assert.Equal(1, reiniciador.Chamadas);
                Assert.Equal(17, LivrosNoBanco(banco)); // so muda na PROXIMA partida
            }

            SqliteConnection.ClearAllPools();

            using var proxima = SequenciaDePartida.Executar(raiz.Opcoes(), new AvisoGravador(), new WebView2Falso("1"));
            Assert.Equal(DesfechoDaPartida.Aberto, proxima.Desfecho);
            Assert.Equal(DesfechoDaRecuperacao.Restaurado, proxima.Recuperacao.Desfecho);
            Assert.Equal(16, proxima.Recuperacao.LivrosRestaurados);
            Assert.Equal(16, LivrosNoBanco(banco));
            var pdfs = PdfsDosDados(raiz.Caminho);
            Assert.Equal(16, pdfs.Length);
            Assert.All(pdfs, pdf => Assert.Contains(amostra.Value.Itens, i => i.Sha256 == Hash(pdf)));
            ConferirAmostraIntacta(amostra.Value.Itens);
            SqliteConnection.ClearAllPools();
        }
        finally
        {
            Directory.Delete(destino, recursive: true);
            Directory.Delete(amostra.Value.Pasta, recursive: true);
        }
    }
}
