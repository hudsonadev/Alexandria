using System.Diagnostics;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Tests.Amostra;
using Alexandria.Infrastructure.Tests.Fixtures;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>
/// E2-4 com disco, SQLite e extrator de verdade: o lote dos 16 PDFs da amostra (somente leitura; so copiados para a raiz
/// temporaria) com 1 duplicata e 2 invalidos injetados. Em todos os testes a invariante e a de sempre: staging vazio,
/// PDFs em livros\ = linhas do banco, quick_check e foreign_key_check limpos.
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class ImportacaoEmLoteTests : IDisposable
{
    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly AmbienteDeImportacao _ambiente = new();

    public ImportacaoEmLoteTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _ambiente.Dispose();

    private string[] Amostra(int quantos = 16) =>
        _amostra.Manifesto.Arquivos.Take(quantos).Select(a => Path.Combine(_amostra.Pasta, a.Nome)).ToArray();

    /// <summary>Copia um PDF da amostra com outro nome (mesmo conteudo = duplicata).</summary>
    private string Repetido(string daAmostra, string nome) =>
        _ambiente.Disco.CriarOrigem(nome, File.ReadAllBytes(daAmostra));

    private string Invalido(string fixture, string nome) =>
        _ambiente.Disco.CriarOrigem(nome, PdfsSinteticos.Obter(fixture).Bytes);

    private async Task<(ResumoDoLote Resumo, TimeSpan Tempo)> Rodar(
        IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? resolvedor = null, Ganchos? ganchos = null,
        IProgress<ProgressoDoLote>? progresso = null, CancellationToken ct = default)
    {
        var relogio = Stopwatch.StartNew();
        var resultado = await _ambiente.Lote(ganchos).ExecutarAsync(caminhos, resolvedor, progresso, ct);
        relogio.Stop();
        Assert.True(resultado.Sucesso);
        return (resultado.Valor, relogio.Elapsed);
    }

    private sealed class Resolvedor(AcaoDeDuplicata acao, bool aplicarAosDemais = false) : IResolvedorDeDuplicata
    {
        public int Chamadas { get; private set; }

        public Task<DecisaoDeDuplicata> ResolverAsync(Livro existente, string novoCaminho, int restantesNoLote, CancellationToken ct)
        {
            Chamadas++;
            return Task.FromResult(new DecisaoDeDuplicata(acao, aplicarAosDemais));
        }
    }

    private sealed class Relatos : IProgress<ProgressoDoLote>
    {
        public List<ProgressoDoLote> Lista { get; } = [];

        public void Report(ProgressoDoLote value) => Lista.Add(value);
    }

    [FatoSeAmostra]
    public async Task Lote_dos_16_da_amostra_entra_inteiro_e_registra_o_tempo()
    {
        var relatos = new Relatos();

        var (resumo, tempo) = await Rodar(Amostra(), progresso: relatos);

        _saida.WriteLine($"LOTE 16: {resumo.Importados.Count} importados em {tempo.TotalMilliseconds:F0} ms ({tempo.TotalMilliseconds / 16:F0} ms por livro); {relatos.Lista.Count} relatos de progresso");
        Assert.Equal(16, resumo.Importados.Count);
        Assert.False(resumo.PrecisaAviso);
        Assert.Equal(
            _amostra.Manifesto.Arquivos.Select(a => a.Sha256).Order(StringComparer.Ordinal),
            resumo.Importados.Select(i => i.Livro.Hash.Hex).Order(StringComparer.Ordinal));
        Assert.Equal(Enumerable.Range(1, 16), relatos.Lista.Where(r => r.Fase == FaseDoItem.Concluido).Select(r => r.Indice));
        Assert.Contains(relatos.Lista, r => r.BytesCopiados > 0);
        _ambiente.AssertConsistente(16);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    /// <summary>Os 16 + uma copia do 5o com outro nome (posicao 10 da fila) + 2 invalidos, intercalados.</summary>
    private string[] LoteMisto()
    {
        var amostra = Amostra();
        var lista = amostra.ToList();
        lista.Insert(3, Invalido("nao-e-pdf.pdf", "texto-disfarcado.pdf"));
        lista.Insert(10, Repetido(amostra[4], "copia-do-quinto.pdf"));
        lista.Insert(15, Invalido("truncado.pdf", "truncado.pdf"));
        return [.. lista];
    }

    [FatoSeAmostra]
    public async Task Lote_misto_sem_resolvedor_pula_a_duplicata_e_conta_as_falhas()
    {
        var relatos = new Relatos();

        var (resumo, tempo) = await Rodar(LoteMisto(), progresso: relatos);

        _saida.WriteLine($"LOTE MISTO (16 + 1 duplicata + 2 invalidos): {tempo.TotalMilliseconds:F0} ms");
        Assert.Equal(19, resumo.Total);
        Assert.Equal(16, resumo.Importados.Count);
        Assert.Equal([new ItemPulado("copia-do-quinto.pdf", resumo.PuladosPorDuplicata[0].TituloDoExistente)], resumo.PuladosPorDuplicata);
        Assert.Equal(
            [("texto-disfarcado.pdf", CodigosDeErro.Importacao.NaoEPdf), ("truncado.pdf", CodigosDeErro.Importacao.PdfDanificado)],
            resumo.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        Assert.True(resumo.PrecisaAviso);
        Assert.Equal((16, 1, 2), (relatos.Lista[^1].Importados, relatos.Lista[^1].DuplicatasPuladas, relatos.Lista[^1].Falhas));
        _ambiente.AssertConsistente(16);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [FatoSeAmostra]
    public async Task Decisao_pular_nao_cria_livro_nem_arquivo()
    {
        var resolvedor = new Resolvedor(AcaoDeDuplicata.Pular);

        var (resumo, _) = await Rodar(LoteMisto(), resolvedor);

        Assert.Equal(1, resolvedor.Chamadas);
        Assert.Single(resumo.PuladosPorDuplicata);
        Assert.Equal(16, resumo.Importados.Count);
        Assert.Equal(16, _ambiente.PdfsGerenciados().Length);
        _ambiente.AssertConsistente(16);
    }

    [FatoSeAmostra]
    public async Task Decisao_importar_mesmo_assim_cria_segundo_livro_e_segundo_arquivo()
    {
        var resolvedor = new Resolvedor(AcaoDeDuplicata.ImportarOutraCopia);

        var (resumo, _) = await Rodar(LoteMisto(), resolvedor);

        Assert.Equal(17, resumo.Importados.Count);
        Assert.Empty(resumo.PuladosPorDuplicata);
        Assert.Equal(2, resumo.Falhas.Count);
        Assert.True(resumo.PrecisaAviso); // as falhas ainda pedem o aviso (DEC-014)
        var livros = await _ambiente.Consultas.ListarAsync(CancellationToken.None);
        Assert.Equal(17, livros.Count);
        Assert.Equal(2, livros.GroupBy(l => l.Hash).Single(g => g.Count() > 1).Select(l => l.ArquivoRelativo).Distinct().Count());
        Assert.Equal(17, _ambiente.PdfsGerenciados().Length);
        _ambiente.AssertConsistente(17);
    }

    [FatoSeAmostra]
    public async Task Aplicar_a_todos_pergunta_uma_vez_para_varios_repetidos()
    {
        var amostra = Amostra();
        var lista = amostra.ToList();
        lista.Add(Repetido(amostra[0], "copia-a.pdf"));
        lista.Add(Repetido(amostra[1], "copia-b.pdf"));
        lista.Add(Repetido(amostra[2], "copia-c.pdf"));
        var resolvedor = new Resolvedor(AcaoDeDuplicata.Pular, aplicarAosDemais: true);

        var (resumo, _) = await Rodar(lista, resolvedor);

        Assert.Equal(1, resolvedor.Chamadas);
        Assert.Equal(3, resumo.PuladosPorDuplicata.Count);
        _ambiente.AssertConsistente(16);
    }

    public static TheoryData<string> Passos() => new(Passo.Todos);

    [Theory]
    [MemberData(nameof(Passos))]
    public async Task Cancelar_no_meio_de_cada_fase_deixa_disco_e_banco_consistentes(string passo)
    {
        if (!LocalizadorDaAmostra.Disponivel)
        {
            return; // sem a amostra, o FatoSeAmostra equivalente de cima ja aparece como pulado
        }

        using var cts = new CancellationTokenSource();
        var ocorrencias = 0;
        var ganchos = new Ganchos { AoChegarEm = chegou =>
        {
            if (chegou == passo && ++ocorrencias == 3)
            {
                cts.Cancel();
            }

            return Task.CompletedTask;
        } };

        var (resumo, _) = await Rodar(Amostra(5), ganchos: ganchos, ct: cts.Token);

        Assert.Equal(2, resumo.Importados.Count);
        Assert.Equal(3, resumo.NaoImportadosPorCancelamento.Count);
        Assert.True(resumo.Cancelado);
        _ambiente.AssertConsistente(2);
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
    }

    [FatoSeAmostra]
    public async Task Cancelar_no_meio_da_copia_de_um_arquivo_real_limpa_o_staging()
    {
        using var cts = new CancellationTokenSource();
        var relatos = new Relatos();
        var gatilho = new Gatilho(relatos, r => r is { Indice: 3, Fase: FaseDoItem.Copiando, BytesCopiados: > 0 }, cts.Cancel);

        var (resumo, _) = await Rodar(Amostra(), progresso: gatilho, ct: cts.Token);

        Assert.Equal(2, resumo.Importados.Count);
        Assert.Equal(14, resumo.NaoImportadosPorCancelamento.Count);
        _ambiente.AssertConsistente(2);
    }

    private sealed class Gatilho(IProgress<ProgressoDoLote> interno, Func<ProgressoDoLote, bool> quando, Action acao) : IProgress<ProgressoDoLote>
    {
        private bool _disparou;

        public void Report(ProgressoDoLote value)
        {
            interno.Report(value);
            if (!_disparou && quando(value))
            {
                _disparou = true;
                acao();
            }
        }
    }

    [Fact]
    public async Task Pasta_real_importa_so_os_pdfs_dela_e_pasta_inexistente_e_falha_sem_abortar()
    {
        var pasta = Path.Combine(_ambiente.Disco.Origens, "colecao");
        Directory.CreateDirectory(Path.Combine(pasta, "sub"));
        File.WriteAllBytes(Path.Combine(pasta, "a.pdf"), PdfsSinteticos.Obter("texto-simples.pdf").Bytes);
        File.WriteAllBytes(Path.Combine(pasta, "b.pdf"), PdfsSinteticos.Obter("quarenta-paginas.pdf").Bytes);
        File.WriteAllBytes(Path.Combine(pasta, "nota.txt"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(pasta, "sub", "fundo.pdf"), PdfsSinteticos.Obter("texto-variado.pdf").Bytes);
        var inexistente = Path.Combine(_ambiente.Disco.Origens, "nao-existe");

        var (resumo, _) = await Rodar([inexistente, pasta]);

        Assert.Equal(["a.pdf", "b.pdf"], resumo.Importados.Select(i => i.NomeArquivo));
        Assert.Equal([("nao-existe", CodigosDeErro.Armazenamento.OrigemInexistente)], resumo.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        _ambiente.AssertConsistente(2);
    }

    [Fact]
    public async Task Arquivo_apagado_entre_listar_e_importar_falha_so_ele_com_arquivos_reais()
    {
        var a = _ambiente.Disco.CriarOrigem("a.pdf", PdfsSinteticos.Obter("texto-simples.pdf").Bytes);
        var b = _ambiente.Disco.CriarOrigem("b.pdf", PdfsSinteticos.Obter("quarenta-paginas.pdf").Bytes);
        var c = _ambiente.Disco.CriarOrigem("c.pdf", PdfsSinteticos.Obter("texto-variado.pdf").Bytes);
        var ganchos = new Ganchos { AoChegarEm = chegou =>
        {
            if (chegou == Passo.Validar && File.Exists(b))
            {
                File.Delete(b); // some enquanto o primeiro item e validado, antes da vez dele
            }

            return Task.CompletedTask;
        } };

        var (resumo, _) = await Rodar([a, b, c], ganchos: ganchos);

        Assert.Equal(["a.pdf", "c.pdf"], resumo.Importados.Select(i => i.NomeArquivo));
        Assert.Equal([("b.pdf", CodigosDeErro.Armazenamento.OrigemInexistente)], resumo.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        _ambiente.AssertConsistente(2);
    }

    [Fact]
    public async Task Lote_vazio_e_caminhos_repetidos_com_arquivos_reais()
    {
        var vazio = await Rodar([]);
        Assert.Equal(0, vazio.Resumo.Total);

        var a = _ambiente.Disco.CriarOrigem("a.pdf", PdfsSinteticos.Obter("texto-simples.pdf").Bytes);
        var (resumo, _) = await Rodar([a, a, a.ToUpperInvariant()]);

        Assert.Single(resumo.Importados);
        Assert.Equal(2, resumo.CaminhosRepetidosIgnorados);
        _ambiente.AssertConsistente(1);
    }
}
