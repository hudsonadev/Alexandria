using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Alexandria.Application.Busca;
using Alexandria.Application.Extracao;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// R-11 (E5-4): o viewer contorna o que o indice conta? Livros REAIS da amostra (COPIAS; livros/ nunca e aberto para escrita e os hashes sao conferidos
/// antes e depois contra tests/fixtures/amostra-manifesto.json). O texto vem do extrator PDFium REAL, e o indice FTS5 REAL numa pasta temporaria
/// (nada em %LocalAppData%). Para cada livro: termos de frequencias diferentes, paginas amostradas com ocorrencias, e a comparacao pagina a pagina
/// entre a contagem do PAINEL (BuscarNoLivro) e o que o viewer achou na camada de texto do PDF.js. O painel e a autoridade; aqui se mede a diferenca.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class OcorrenciasNosLivrosReaisTests : IClassFixture<AmbienteDoViewer>
{
    private static readonly string[] Livros = ["viagem_ao_centro_da_terra.pdf", "DomCasmurro.pdf", "os-tres-mosqueteiros.pdf", "a-republica.pdf"];
    private const int PaginasPorTermo = 10;
    private const int TermosPorLivro = 3;

    /// <summary>Linha de corte do TESTE (nao e requisito aprovado): fracao das ocorrencias do painel que o viewer tambem acha, nas paginas amostradas.</summary>
    private const double RecallMinimoDoTeste = 0.90;

    private readonly AmbienteDoViewer _amb;
    private readonly ITestOutputHelper _saida;

    public OcorrenciasNosLivrosReaisTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _saida = saida;
    }

    private static readonly Regex Palavra = new(@"\p{L}{5,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [FatoDoViewer]
    public async Task O_viewer_acha_quase_tudo_o_que_o_painel_conta_nas_paginas_amostradas_dos_livros_reais()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "alexandria-tests", "ocorrencias-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var exe = LocalizarExtrator();
        long totalPainel = 0, totalViewer = 0, totalAchadasNoPainel = 0;
        var paginasExatas = 0; var paginasComMenos = 0; var paginasComMais = 0; var paginasAmostradas = 0;
        var linhas = new List<string>();
        var fabrica = new FabricaDeConexaoSqlite(Path.Combine(pasta, "alexandria.db"));
        try
        {
            new MigradorDeBanco(fabrica, ScriptsEmbutidos.Carregar(), TimeProvider.System, "teste").Migrar();
            var escrita = new FabricaDeUnidadeDeTrabalho(fabrica);
            var normalizador = new NormalizadorDeTexto();
            var extrator = new ExtratorEmProcessoSeparado(new OpcoesDoExtrator(exe));
            var extrair = new ExtrairTextoDoPdf(extrator, new ClassificadorDeTexto(normalizador), normalizador, TimeProvider.System, NullLogger<ExtrairTextoDoPdf>.Instance);
            var busca = new BuscarNoLivro(new ConstrutorDeConsultaFts(), new ConsultasDoIndice(fabrica), NullLogger<BuscarNoLivro>.Instance);

            foreach (var nome in Livros)
            {
                var relativo = "livros/" + nome;
                Assert.Contains(relativo, _amb.Livros);
                var total = _amb.PaginasEsperadas[relativo];
                var texto = await extrair.ExecutarAsync(Path.Combine(_amb.PastaDasCopias, nome), total, null, CancellationToken.None);
                var instante = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
                var livro = new Livro(
                    LivroId.Novo(instante.AddSeconds(Array.IndexOf(Livros, nome))), nome, null, null, null, null, FonteDosMetadados.NomeDoArquivo, relativo, nome, 1000,
                    new HashSha256(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(nome)))), total, SituacaoTexto.NaoIndexado, 0, instante, null);
                await using (var trabalho = await escrita.CriarAsync(CancellationToken.None))
                {
                    await trabalho.Livros.AdicionarAsync(livro, CancellationToken.None);
                    await trabalho.Indice.SubstituirLivroAsync(livro.Id, texto.Paginas, texto.Resumo, CancellationToken.None);
                    await trabalho.ConfirmarAsync(CancellationToken.None);
                }

                // Termos: o mais frequente com 5+ letras, um de frequencia media e um mais raro (>= 8 ocorrencias), sempre no texto JA normalizado do indice.
                var frequencias = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var p in texto.Paginas)
                {
                    foreach (Match m in Palavra.Matches(p.TextoNormalizado))
                    {
                        var chave = m.Value.ToLowerInvariant();
                        frequencias[chave] = frequencias.GetValueOrDefault(chave) + 1;
                    }
                }

                var ordenadas = frequencias.Where(f => f.Value >= 8).OrderByDescending(f => f.Value).ThenBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Key).ToList();
                Assert.True(ordenadas.Count >= TermosPorLivro, "o livro tem palavras suficientes para amostrar: " + nome);
                // Mais 7 palavras LONGAS (9+ letras, 5+ ocorrencias): sao as que mais caem partidas por hifen no fim da linha, o pior caso do melhor esforco.
                var longas = frequencias.Where(f => f.Value >= 5 && f.Key.Length >= 9).OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Key).ToList();
                var termos = new[] { ordenadas[0], ordenadas[ordenadas.Count / 2], ordenadas[^1] }
                    .Concat(longas.Count <= 7 ? longas : Enumerable.Range(0, 7).Select(i => longas[i * (longas.Count - 1) / 6])).Distinct().ToArray();

                var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, 1, 0, ZoomDoViewer.ComFator(1.0))));
                Assert.True(r.Sucesso);
                await ProntaAsync(1);

                foreach (var termo in termos)
                {
                    var painel = await busca.ExecutarAsync(livro.Id, termo, IBuscarNoLivro.LimiteMaximo, CancellationToken.None);
                    Assert.Equal(EstadoDaBusca.Concluida, painel.Estado);
                    var porPagina = painel.OcorrenciasPorPagina.ToDictionary(c => c.Pagina, c => c.Ocorrencias);
                    var amostra = Amostrar([.. porPagina.Keys.Order()], PaginasPorTermo);

                    Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirOcorrenciasAsync(painel.Termos, painel.PrefixoNoUltimoTermo))).Sucesso);
                    await _amb.JsAsync("window.__alexDiag.ocorrenciasDaPagina(1)");
                    var viuNoLivro = 0; var painelNoLivro = 0; var exatas = 0;
                    foreach (var pagina in amostra)
                    {
                        await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(pagina));
                        await ProntaAsync(pagina);
                        Assert.True(await _amb.EsperarAsync(
                            async () => (await _amb.JsAsync($"window.__alexDiag.ocorrencias().paginas.some((p) => p.pagina === {pagina})")).GetBoolean(), TimeSpan.FromSeconds(10)),
                            $"{nome} p{pagina}: a pagina nao foi processada pelo viewer");
                        var achadas = (await _amb.JsAsync($"window.__alexDiag.ocorrencias().paginas.find((p) => p.pagina === {pagina}).achadas")).GetInt32();
                        var noPainel = porPagina[pagina];
                        paginasAmostradas++;
                        painelNoLivro += noPainel; viuNoLivro += Math.Min(achadas, noPainel);
                        totalPainel += noPainel; totalViewer += achadas; totalAchadasNoPainel += Math.Min(achadas, noPainel);
                        if (achadas == noPainel) { paginasExatas++; exatas++; }
                        else if (achadas < noPainel) paginasComMenos++;
                        else paginasComMais++;
                        if (achadas != noPainel) linhas.Add($"  {nome} '{termo}' p{pagina}: painel={noPainel} viewer={achadas}");
                    }

                    linhas.Add($"{nome} termo='{termo}' paginasComOcorrencia={porPagina.Count} amostradas={amostra.Count} painel={painelNoLivro} viewerAcha={viuNoLivro} paginasExatas={exatas}/{amostra.Count}");
                }

                await _amb.Executar(() => _amb.Controlador.LimparOcorrenciasAsync());
                Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(pasta, true); } catch (IOException) { /* o ambiente apaga a raiz temporaria no fim */ }
        }

        foreach (var l in linhas)
        {
            _saida.WriteLine(l);
        }

        var recall = totalPainel == 0 ? 1.0 : (double)totalAchadasNoPainel / totalPainel;
        _saida.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"R-11: paginas amostradas={paginasAmostradas} exatas={paginasExatas} viewerAchaMenos={paginasComMenos} viewerAchaMais={paginasComMais}; ocorrencias painel={totalPainel} viewer={totalViewer} recall={recall:P2}"));

        _amb.VerificarOriginaisIntactos();                                               // hashes de livros/ depois do teste: 0 divergentes
        Assert.True(paginasAmostradas >= 200, "amostra pequena demais para dizer algo: " + paginasAmostradas);
        Assert.True(recall >= RecallMinimoDoTeste, $"o viewer so achou {recall:P1} do que o painel conta (linha de corte do teste {RecallMinimoDoTeste:P0})");
    }

    private async Task ProntaAsync(int n) =>
        Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{n}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)), "pagina " + n + " nao ficou pronta");

    /// <summary>Ate <paramref name="quantas"/> paginas espalhadas por igual entre as que tem ocorrencia (determinista).</summary>
    private static List<int> Amostrar(List<int> paginas, int quantas)
    {
        if (paginas.Count <= quantas)
        {
            return paginas;
        }

        return [.. Enumerable.Range(0, quantas).Select(i => paginas[(int)((long)i * (paginas.Count - 1) / (quantas - 1))]).Distinct()];
    }

    private static string LocalizarExtrator()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var bin = Path.Combine(dir.FullName, "src", "Alexandria.Desktop", "bin");
            if (Directory.Exists(bin))
            {
                var achado = Directory.EnumerateFiles(bin, "Alexandria.Extractor.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if (achado is not null)
                {
                    return achado;
                }
            }
        }

        throw new FileNotFoundException("Alexandria.Extractor.exe nao encontrado: compile o Desktop antes (dotnet build).");
    }
}
