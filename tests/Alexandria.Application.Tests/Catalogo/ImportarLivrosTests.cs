using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao;
using Alexandria.Domain;

namespace Alexandria.Application.Tests.Catalogo;

internal sealed class ListadorDePastasFalso : IListadorDePastas
{
    private readonly ArmazenamentoFalso _disco;

    public ListadorDePastasFalso(ArmazenamentoFalso disco) => _disco = disco;

    public Dictionary<string, string[]> Pastas { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Ilegiveis { get; } = new(StringComparer.OrdinalIgnoreCase);

    public TipoDeOrigem Classificar(string caminho) =>
        Pastas.ContainsKey(caminho) || Ilegiveis.Contains(caminho) ? TipoDeOrigem.Pasta
        : _disco.Origens.ContainsKey(caminho) ? TipoDeOrigem.Arquivo
        : TipoDeOrigem.Inexistente;

    public IReadOnlyList<string> ListarPdfs(string pasta) =>
        Ilegiveis.Contains(pasta) ? throw new UnauthorizedAccessException(@"sem acesso a C:\segredo") : Pastas[pasta];
}

internal sealed class ResolvedorFalso : IResolvedorDeDuplicata
{
    private readonly Func<Livro, string, int, CancellationToken, Task<DecisaoDeDuplicata>> _decidir;

    public ResolvedorFalso(Func<Livro, string, int, CancellationToken, Task<DecisaoDeDuplicata>> decidir) => _decidir = decidir;

    public static ResolvedorFalso Sempre(AcaoDeDuplicata acao, bool aplicarAosDemais = false) =>
        new((_, _, _, _) => Task.FromResult(new DecisaoDeDuplicata(acao, aplicarAosDemais)));

    public List<(string Titulo, string Caminho, int Restantes)> Chamadas { get; } = [];

    public Task<DecisaoDeDuplicata> ResolverAsync(Livro existente, string novoCaminho, int restantesNoLote, CancellationToken ct)
    {
        Chamadas.Add((existente.Titulo, novoCaminho, restantesNoLote));
        return _decidir(existente, novoCaminho, restantesNoLote, ct);
    }
}

internal sealed class ProgressoEmLista : IProgress<ProgressoDoLote>
{
    public List<ProgressoDoLote> Relatos { get; } = [];

    public void Report(ProgressoDoLote value) => Relatos.Add(value);
}

public class ImportarLivrosTests
{
    private readonly Trilha _trilha = new();
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly ExtratorDeMentira _extrator;
    private readonly BancoFalso _banco;
    private readonly ListadorDePastasFalso _pastas;
    private readonly LogEmLista<ImportarLivros> _log = new();
    private readonly ImportarLivros _lote;
    private readonly ProgressoEmLista _progresso = new();

    public ImportarLivrosTests()
    {
        _armazenamento = new ArmazenamentoFalso(_trilha);
        _pastas = new ListadorDePastasFalso(_armazenamento);
        _extrator = new ExtratorDeMentira(_trilha);
        _banco = new BancoFalso(_trilha);
        var um = new ImportarUmLivro(_armazenamento, _extrator, _banco, _banco, TimeProvider.System, new LogEmLista<ImportarUmLivro>());
        _lote = new ImportarLivros(um, _pastas, _log);
    }

    private static string Caminho(string nome) => $@"C:\origem\{nome}.pdf";

    private string Arquivo(string nome, string? conteudo = null)
    {
        var caminho = Caminho(nome);
        _armazenamento.Origens[caminho] = System.Text.Encoding.UTF8.GetBytes("%PDF-1.7 " + (conteudo ?? nome));
        return caminho;
    }

    private string[] Arquivos(int quantos) => Enumerable.Range(1, quantos).Select(i => Arquivo($"livro{i}")).ToArray();

    private Task<Resultado<ResumoDoLote>> Executar(IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? resolvedor = null, CancellationToken ct = default) =>
        _lote.ExecutarAsync(caminhos, resolvedor, _progresso, ct);

    private void AssertDiscoEBancoConsistentes()
    {
        Assert.Empty(_armazenamento.Staging);
        Assert.Equal(
            _banco.Livros.Select(l => l.ArquivoRelativo).Order(StringComparer.Ordinal),
            _armazenamento.Biblioteca.Keys.Order(StringComparer.Ordinal));
    }

    private void AssertProgressoMonotonicoECompleto(int total, bool cancelado = false)
    {
        var relatos = _progresso.Relatos;
        Assert.NotEmpty(relatos);
        for (var i = 1; i < relatos.Count; i++)
        {
            var a = relatos[i - 1];
            var b = relatos[i];
            Assert.True(b.Indice >= a.Indice, $"indice recuou no relato {i}");
            Assert.True(b.Importados >= a.Importados && b.DuplicatasPuladas >= a.DuplicatasPuladas && b.Falhas >= a.Falhas, $"contagem recuou no relato {i}");
            if (b.Indice == a.Indice)
            {
                Assert.True(b.BytesCopiados >= a.BytesCopiados, $"bytes recuaram no relato {i}");
            }
        }

        Assert.All(relatos, r => Assert.Equal(total, r.Total));
        Assert.All(relatos, r => Assert.InRange(r.Indice, 1, total));
        if (!cancelado)
        {
            // Todo item chega ao relato "Concluido" e o ultimo traz as contagens finais.
            Assert.Equal(Enumerable.Range(1, total), relatos.Where(r => r.Fase == FaseDoItem.Concluido).Select(r => r.Indice));
        }
    }

    [Fact]
    public async Task Lote_vazio_termina_bem_sem_relatos_e_sem_aviso()
    {
        var resultado = await Executar([]);

        Assert.True(resultado.Sucesso);
        Assert.Equal(0, resultado.Valor.Total);
        Assert.False(resultado.Valor.PrecisaAviso);
        Assert.False(resultado.Valor.Cancelado);
        Assert.Empty(_progresso.Relatos);
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
    }

    [Fact]
    public async Task Importa_todos_em_fila_com_progresso_monotonico_completo_e_sem_aviso()
    {
        var caminhos = Arquivos(4);

        var resultado = await Executar(caminhos);

        Assert.True(resultado.Sucesso);
        var resumo = resultado.Valor;
        Assert.Equal(4, resumo.Importados.Count);
        Assert.Equal(["livro1.pdf", "livro2.pdf", "livro3.pdf", "livro4.pdf"], resumo.Importados.Select(i => i.NomeArquivo));
        Assert.False(resumo.PrecisaAviso);
        Assert.Equal(4, _banco.Livros.Count);
        AssertDiscoEBancoConsistentes();
        AssertProgressoMonotonicoECompleto(4);
        var fases = _progresso.Relatos.Where(r => r.Indice == 2).Select(r => r.Fase).Distinct().ToArray();
        Assert.Equal([FaseDoItem.Copiando, FaseDoItem.Inspecionando, FaseDoItem.Gravando, FaseDoItem.Concluido], fases);
        Assert.Contains(_progresso.Relatos, r => r.Indice == 2 && r.BytesCopiados > 0);
        var ultimo = _progresso.Relatos[^1];
        Assert.Equal((4, 0, 0), (ultimo.Importados, ultimo.DuplicatasPuladas, ultimo.Falhas));
        Assert.All(_progresso.Relatos, r => Assert.Equal(EstadoDoLote.EmAndamento, r.Estado));
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
    }

    [Fact]
    public async Task Processa_um_de_cada_vez_na_ordem_da_lista()
    {
        var caminhos = Arquivos(3);
        var copias = new List<string>();
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.Copiar)
            {
                copias.Add(passo);
            }

            // Nunca ha dois itens ao mesmo tempo: nada em staging alem do corrente.
            Assert.True(_armazenamento.Staging.Count <= 1);
        };

        await Executar(caminhos);

        Assert.Equal(["livro1.pdf", "livro2.pdf", "livro3.pdf"], _banco.Livros.Select(l => l.NomeOriginal));
    }

    [Fact]
    public async Task Falhas_nao_abortam_o_lote_e_ficam_no_resumo_com_codigo_e_nome()
    {
        var bom1 = Arquivo("bom1");
        var vazio = Arquivo("vazio", conteudo: "");
        _armazenamento.Origens[vazio] = [];
        var naoPdf = @"C:\origem\texto.txt";
        _armazenamento.Origens[naoPdf] = [1, 2, 3];
        var bom2 = Arquivo("bom2");

        var resultado = await Executar([bom1, vazio, naoPdf, bom2]);

        var resumo = resultado.Valor;
        Assert.Equal(2, resumo.Importados.Count);
        Assert.Equal(
            [("vazio.pdf", CodigosDeErro.Importacao.ArquivoVazio), ("texto.txt", CodigosDeErro.Importacao.ExtensaoInvalida)],
            resumo.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        Assert.True(resumo.PrecisaAviso);
        Assert.Equal(2, _progresso.Relatos.Count(r => r.UltimaFalha is not null));
        Assert.Equal(2, _progresso.Relatos[^1].Falhas);
        AssertDiscoEBancoConsistentes();
        AssertProgressoMonotonicoECompleto(4);
    }

    [Fact]
    public async Task Inspecao_recusada_vira_falha_do_item_e_nada_sobra()
    {
        _extrator.Resposta = Resultado<InspecaoPdf>.Ok(new InspecaoPdf(ClasseDoPdf.ProtegidoPorSenha, 0, null, false, null));

        var resultado = await Executar(Arquivos(2));

        Assert.Equal([CodigosDeErro.Importacao.PdfProtegidoPorSenha, CodigosDeErro.Importacao.PdfProtegidoPorSenha], resultado.Valor.Falhas.Select(f => f.Codigo));
        Assert.Empty(_banco.Livros);
        AssertDiscoEBancoConsistentes();
    }

    [Fact]
    public async Task Excecao_inesperada_em_um_item_vira_falha_do_item_e_o_lote_segue()
    {
        var caminhos = Arquivos(3);
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.Inspecionar && _banco.Livros.Count == 1 && _trilha.Passados.Count(p => p == Passo.Inspecionar) == 2)
            {
                throw new InvalidOperationException(@"defeito em C:\origem\livro2.pdf");
            }
        };

        var resultado = await Executar(caminhos);

        Assert.Equal([("livro2.pdf", CodigosDeErro.Lote.ErroInesperado)], resultado.Valor.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        Assert.Equal(2, resultado.Valor.Importados.Count);
        AssertDiscoEBancoConsistentes();
    }

    // --- duplicata ---------------------------------------------------------------------------------------------

    private async Task<string> ImportarPrimeiroEPrepararRepetido(string nomeDoRepetido = "copia")
    {
        var original = Arquivo("original");
        await Executar([original]);
        _progresso.Relatos.Clear();
        return Arquivo(nomeDoRepetido, conteudo: "original"); // mesmo conteudo, outro nome
    }

    [Fact]
    public async Task Sem_resolvedor_a_politica_segura_e_pular()
    {
        var repetido = await ImportarPrimeiroEPrepararRepetido();

        var resultado = await Executar([repetido], resolvedor: null);

        var resumo = resultado.Valor;
        Assert.Equal([new ItemPulado("copia.pdf", "Original")], resumo.PuladosPorDuplicata);
        Assert.Empty(resumo.Importados);
        Assert.True(resumo.PrecisaAviso);
        Assert.Single(_banco.Livros);
        AssertDiscoEBancoConsistentes();
    }

    [Fact]
    public async Task Pular_nao_cria_livro_nem_arquivo()
    {
        var repetido = await ImportarPrimeiroEPrepararRepetido();
        var resolvedor = ResolvedorFalso.Sempre(AcaoDeDuplicata.Pular);

        var resultado = await Executar([repetido], resolvedor);

        Assert.Single(resultado.Valor.PuladosPorDuplicata);
        Assert.Single(_banco.Livros);
        Assert.Single(_armazenamento.Biblioteca);
        Assert.Equal([("Original", repetido, 0)], resolvedor.Chamadas);
        AssertDiscoEBancoConsistentes();
        AssertProgressoMonotonicoECompleto(1);
    }

    [Fact]
    public async Task Importar_outra_copia_cria_segundo_livro_e_segundo_arquivo()
    {
        var repetido = await ImportarPrimeiroEPrepararRepetido();

        var resultado = await Executar([repetido], ResolvedorFalso.Sempre(AcaoDeDuplicata.ImportarOutraCopia));

        Assert.Equal(["copia.pdf"], resultado.Valor.Importados.Select(i => i.NomeArquivo));
        Assert.Empty(resultado.Valor.PuladosPorDuplicata);
        Assert.False(resultado.Valor.PrecisaAviso); // DEC-014: nada pulado, nada falhou
        Assert.Equal(2, _banco.Livros.Count);
        Assert.Equal(2, _armazenamento.Biblioteca.Count);
        Assert.Equal(_banco.Livros[0].Hash, _banco.Livros[1].Hash);
        Assert.NotEqual(_banco.Livros[0].ArquivoRelativo, _banco.Livros[1].ArquivoRelativo);
        AssertDiscoEBancoConsistentes();
        AssertProgressoMonotonicoECompleto(1);
    }

    [Fact]
    public async Task Aplicar_a_todos_pergunta_uma_vez_e_vale_para_os_outros_repetidos()
    {
        var original = Arquivo("original");
        await Executar([original]);
        var r1 = Arquivo("r1", "original");
        var novo = Arquivo("novo");
        var r2 = Arquivo("r2", "original");
        var r3 = Arquivo("r3", "original");
        var resolvedor = ResolvedorFalso.Sempre(AcaoDeDuplicata.ImportarOutraCopia, aplicarAosDemais: true);

        var resultado = await Executar([r1, novo, r2, r3], resolvedor);

        Assert.Single(resolvedor.Chamadas);
        Assert.Equal(3, resolvedor.Chamadas[0].Restantes);
        Assert.Equal(4, resultado.Valor.Importados.Count);
        Assert.Equal(5, _banco.Livros.Count);
        AssertDiscoEBancoConsistentes();
    }

    [Fact]
    public async Task Aplicar_a_todos_com_pular_pula_os_outros_sem_perguntar()
    {
        var original = Arquivo("original");
        await Executar([original]);
        var resolvedor = ResolvedorFalso.Sempre(AcaoDeDuplicata.Pular, aplicarAosDemais: true);

        var resultado = await Executar([Arquivo("r1", "original"), Arquivo("r2", "original"), Arquivo("r3", "original")], resolvedor);

        Assert.Single(resolvedor.Chamadas);
        Assert.Equal(3, resultado.Valor.PuladosPorDuplicata.Count);
        Assert.Single(_banco.Livros);
    }

    [Fact]
    public async Task Sem_aplicar_a_todos_pergunta_a_cada_repetido()
    {
        await Executar([Arquivo("original")]);
        var resolvedor = ResolvedorFalso.Sempre(AcaoDeDuplicata.Pular);

        await Executar([Arquivo("r1", "original"), Arquivo("r2", "original")], resolvedor);

        Assert.Equal(2, resolvedor.Chamadas.Count);
        Assert.Equal([1, 0], resolvedor.Chamadas.Select(c => c.Restantes));
    }

    [Fact]
    public async Task Repetido_dentro_do_proprio_lote_e_duplicata_do_primeiro_a_entrar()
    {
        var a = Arquivo("a", "mesmo");
        var b = Arquivo("b", "mesmo");

        var resultado = await Executar([a, b]);

        Assert.Equal(["a.pdf"], resultado.Valor.Importados.Select(i => i.NomeArquivo));
        Assert.Equal([new ItemPulado("b.pdf", "A")], resultado.Valor.PuladosPorDuplicata);
    }

    [Fact]
    public async Task Resolvedor_que_lanca_excecao_vira_falha_do_item_e_o_lote_segue()
    {
        await Executar([Arquivo("original")]);
        var chamadas = 0;
        var resolvedor = new ResolvedorFalso((_, _, _, _) =>
            ++chamadas == 1 ? throw new InvalidOperationException("dialogo quebrou") : Task.FromResult(new DecisaoDeDuplicata(AcaoDeDuplicata.ImportarOutraCopia)));

        var resultado = await Executar([Arquivo("r1", "original"), Arquivo("r2", "original"), Arquivo("novo")], resolvedor);

        Assert.Equal([("r1.pdf", CodigosDeErro.Lote.DecisaoDeDuplicataFalhou)], resultado.Valor.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        Assert.Equal(["r2.pdf", "novo.pdf"], resultado.Valor.Importados.Select(i => i.NomeArquivo));
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
        AssertDiscoEBancoConsistentes();
    }

    [Fact]
    public async Task Resposta_invalida_do_resolvedor_vira_falha_do_item()
    {
        await Executar([Arquivo("original")]);
        var resolvedor = ResolvedorFalso.Sempre((AcaoDeDuplicata)99);

        var resultado = await Executar([Arquivo("r1", "original")], resolvedor);

        Assert.Equal([CodigosDeErro.Lote.DecisaoDeDuplicataFalhou], resultado.Valor.Falhas.Select(f => f.Codigo));
        Assert.Single(_banco.Livros);
    }

    [Fact]
    public async Task Resolvedor_que_cancela_encerra_o_lote_com_resumo_parcial_e_disco_consistente()
    {
        await Executar([Arquivo("original")]);
        _progresso.Relatos.Clear();
        using var cts = new CancellationTokenSource();
        var resolvedor = new ResolvedorFalso((_, _, _, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(default(DecisaoDeDuplicata));
        });
        var caminhos = new[] { Arquivo("antes"), Arquivo("r1", "original"), Arquivo("depois1"), Arquivo("depois2") };

        var resultado = await Executar(caminhos, resolvedor, cts.Token);

        Assert.True(resultado.Sucesso);
        Assert.Equal(["antes.pdf"], resultado.Valor.Importados.Select(i => i.NomeArquivo));
        Assert.Equal(["r1.pdf", "depois1.pdf", "depois2.pdf"], resultado.Valor.NaoImportadosPorCancelamento);
        Assert.True(resultado.Valor.Cancelado);
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
        Assert.Equal(2, _banco.Livros.Count);
        AssertDiscoEBancoConsistentes();
        AssertProgressoMonotonicoECompleto(4, cancelado: true);
    }

    [Fact]
    public async Task Durante_a_espera_da_decisao_o_progresso_informa_aguardando_decisao()
    {
        await Executar([Arquivo("original")]);
        _progresso.Relatos.Clear();

        await Executar([Arquivo("r1", "original")], ResolvedorFalso.Sempre(AcaoDeDuplicata.Pular));

        var espera = Assert.Single(_progresso.Relatos, r => r.Fase == FaseDoItem.AguardandoDecisao);
        Assert.Equal(EstadoDoLote.AguardandoDecisao, espera.Estado);
        Assert.Equal("r1.pdf", espera.NomeArquivo);
    }

    // --- cancelamento ------------------------------------------------------------------------------------------

    public static TheoryData<string> PassosDoFluxo => new(Passo.Todos);

    [Theory]
    [MemberData(nameof(PassosDoFluxo))]
    public async Task Cancelar_no_meio_de_cada_fase_do_terceiro_de_cinco_deixa_disco_e_banco_consistentes(string passo)
    {
        var caminhos = Arquivos(5);
        using var cts = new CancellationTokenSource();
        var ocorrencias = 0;
        _trilha.AoChegarEm = chegou =>
        {
            if (chegou == passo && ++ocorrencias == 3)
            {
                cts.Cancel();
            }
        };

        var resultado = await Executar(caminhos, ct: cts.Token);

        Assert.True(resultado.Sucesso);
        var resumo = resultado.Valor;
        Assert.Equal(["livro1.pdf", "livro2.pdf"], resumo.Importados.Select(i => i.NomeArquivo));
        Assert.Equal(["livro3.pdf", "livro4.pdf", "livro5.pdf"], resumo.NaoImportadosPorCancelamento);
        Assert.Empty(resumo.Falhas);
        Assert.False(resumo.PrecisaAviso); // DEC-014: cancelar sozinho nao gera aviso
        Assert.Equal(2, _banco.Livros.Count);
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
        AssertDiscoEBancoConsistentes();
        AssertProgressoMonotonicoECompleto(5, cancelado: true);
    }

    [Fact]
    public async Task Cancelar_no_meio_da_copia_descarta_o_item_corrente()
    {
        var caminhos = Arquivos(3);
        using var cts = new CancellationTokenSource();
        var progresso = new ProgressoEmLista();
        var gatilho = new GatilhoDeProgresso(progresso, r => r is { Indice: 2, Fase: FaseDoItem.Copiando, BytesCopiados: > 0 }, cts.Cancel);

        var resultado = await _lote.ExecutarAsync(caminhos, null, gatilho, cts.Token);

        Assert.Equal(["livro1.pdf"], resultado.Valor.Importados.Select(i => i.NomeArquivo));
        Assert.Equal(["livro2.pdf", "livro3.pdf"], resultado.Valor.NaoImportadosPorCancelamento);
        AssertDiscoEBancoConsistentes();
    }

    [Fact]
    public async Task Token_ja_cancelado_nao_inicia_nada()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var resultado = await Executar(Arquivos(3), ct: cts.Token);

        Assert.Equal(3, resultado.Valor.NaoImportadosPorCancelamento.Count);
        Assert.Empty(_banco.Livros);
        Assert.Empty(_trilha.Passados);
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
    }

    private sealed class GatilhoDeProgresso(IProgress<ProgressoDoLote> interno, Func<ProgressoDoLote, bool> quando, Action acao) : IProgress<ProgressoDoLote>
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

    // --- lista de caminhos -------------------------------------------------------------------------------------

    [Fact]
    public async Task Caminhos_repetidos_na_propria_lista_entram_uma_vez()
    {
        var a = Arquivo("a");
        var b = Arquivo("b");

        var resultado = await Executar([a, b, a.ToUpperInvariant().Replace(".PDF", ".pdf"), a]);

        Assert.Equal(2, resultado.Valor.Total);
        Assert.Equal(2, resultado.Valor.Importados.Count);
        Assert.Equal(2, resultado.Valor.CaminhosRepetidosIgnorados);
        Assert.Equal(2, _banco.Livros.Count);
        Assert.False(resultado.Valor.PrecisaAviso);
    }

    [Fact]
    public async Task Pasta_importa_os_pdfs_diretamente_nela_sem_recursao_e_mistura_com_arquivos()
    {
        var a = Arquivo("a");
        var b = Arquivo("b");
        var solto = Arquivo("solto");
        _pastas.Pastas[@"C:\origem\colecao"] = [a, b]; // o listador so devolve o nivel da pasta
        Arquivo("sub-nao-listado"); // existe em disco, mas fora da lista do listador

        var resultado = await Executar([@"C:\origem\colecao", solto]);

        Assert.Equal(["a.pdf", "b.pdf", "solto.pdf"], resultado.Valor.Importados.Select(i => i.NomeArquivo));
        Assert.Equal(3, resultado.Valor.Total);
        AssertProgressoMonotonicoECompleto(3);
    }

    [Fact]
    public async Task Pasta_vazia_nao_gera_itens()
    {
        _pastas.Pastas[@"C:\origem\vazia"] = [];

        var resultado = await Executar([@"C:\origem\vazia"]);

        Assert.Equal(0, resultado.Valor.Total);
        Assert.False(resultado.Valor.PrecisaAviso);
    }

    [Fact]
    public async Task Pasta_ilegivel_vira_uma_falha_com_o_nome_da_pasta_e_o_lote_segue()
    {
        _pastas.Ilegiveis.Add(@"C:\origem\trancada");

        var resultado = await Executar([@"C:\origem\trancada", Arquivo("ok")]);

        Assert.Equal([("trancada", CodigosDeErro.Lote.PastaIlegivel)], resultado.Valor.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        Assert.Single(resultado.Valor.Importados);
        Assert.DoesNotContain(_log.Registros, r => r.Mensagem.Contains(@"C:\"));
    }

    [Fact]
    public async Task Pasta_ou_arquivo_inexistente_vira_falha_origem_inexistente()
    {
        var resultado = await Executar([@"C:\origem\nao-existe", Arquivo("ok")]);

        Assert.Equal([("nao-existe", CodigosDeErro.Armazenamento.OrigemInexistente)], resultado.Valor.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        Assert.Single(resultado.Valor.Importados);
    }

    [Fact]
    public async Task Caminho_vazio_ou_nulo_vira_falha_origem_invalida()
    {
        var resultado = await Executar(["", "   "]);

        Assert.Equal(2, resultado.Valor.Falhas.Count);
        Assert.All(resultado.Valor.Falhas, f => Assert.Equal(CodigosDeErro.Armazenamento.OrigemInvalida, f.Codigo));
    }

    [Fact]
    public async Task Arquivo_que_sumiu_entre_listar_e_importar_vira_falha_so_desse_item()
    {
        var a = Arquivo("a");
        var b = Arquivo("b");
        var c = Arquivo("c");
        _pastas.Pastas[@"C:\origem\colecao"] = [a, b, c];
        _trilha.AoChegarEm = passo =>
        {
            if (passo == Passo.Copiar && _banco.Livros.Count == 0)
            {
                _armazenamento.Origens.Remove(b); // some depois da listagem, antes de a vez dele
            }
        };

        var resultado = await Executar([@"C:\origem\colecao"]);

        Assert.Equal(["a.pdf", "c.pdf"], resultado.Valor.Importados.Select(i => i.NomeArquivo));
        Assert.Equal([("b.pdf", CodigosDeErro.Armazenamento.OrigemInexistente)], resultado.Valor.Falhas.Select(f => (f.NomeArquivo, f.Codigo)));
        AssertDiscoEBancoConsistentes();
    }

    [Fact]
    public async Task Relatos_e_log_nunca_trazem_caminho_absoluto()
    {
        var repetido = await ImportarPrimeiroEPrepararRepetido();
        var caminhos = new[] { repetido, Arquivo("x"), @"C:\origem\nao-existe.pdf" };

        await Executar(caminhos, ResolvedorFalso.Sempre(AcaoDeDuplicata.Pular));

        Assert.All(_progresso.Relatos, r =>
        {
            Assert.DoesNotContain("\\", r.NomeArquivo);
            Assert.DoesNotContain("\\", r.UltimaFalha?.NomeArquivo ?? "");
        });
        Assert.NotEmpty(_log.Registros);
        Assert.DoesNotContain(_log.Registros, r => r.Mensagem.Contains(@"C:\") || r.Mensagem.Contains("origem\\"));
    }

    // --- maquina de estados e concorrencia ----------------------------------------------------------------------

    [Fact]
    public async Task Segundo_lote_com_o_primeiro_em_andamento_e_recusado_sem_efeito_e_o_primeiro_segue()
    {
        await Executar([Arquivo("original")]);
        var repetido = Arquivo("r1", "original");
        var chegou = new TaskCompletionSource();
        var liberar = new TaskCompletionSource<DecisaoDeDuplicata>();
        var resolvedor = new ResolvedorFalso((_, _, _, _) =>
        {
            chegou.SetResult();
            return liberar.Task;
        });

        var primeiro = Executar([repetido, Arquivo("depois")], resolvedor);
        await chegou.Task;
        Assert.Equal(EstadoDoLote.AguardandoDecisao, _lote.Estado);
        var livrosAntes = _banco.Livros.Count;
        var passosAntes = _trilha.Passados.Count;

        var segundo = await _lote.ExecutarAsync([Arquivo("intruso")], null, null, CancellationToken.None);

        Assert.True(segundo.Falhou);
        Assert.Equal(CodigosDeErro.Lote.LoteEmAndamento, segundo.Erro.Codigo);
        Assert.Equal(livrosAntes, _banco.Livros.Count);
        Assert.Equal(passosAntes, _trilha.Passados.Count);
        Assert.Equal(EstadoDoLote.AguardandoDecisao, _lote.Estado); // a recusa nao mexeu no lote em curso

        liberar.SetResult(new DecisaoDeDuplicata(AcaoDeDuplicata.Pular));
        var resumo = (await primeiro).Valor;
        Assert.Equal(["depois.pdf"], resumo.Importados.Select(i => i.NomeArquivo));
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
    }

    [Fact]
    public async Task Cancelar_enquanto_espera_a_decisao_passa_por_cancelando_e_conclui()
    {
        await Executar([Arquivo("original")]);
        using var cts = new CancellationTokenSource();
        var chegou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        EstadoDoLote? estadoAoSerCancelado = null;
        var resolvedor = new ResolvedorFalso(async (_, _, _, ct) =>
        {
            chegou.SetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, ct);
            }
            catch (OperationCanceledException)
            {
                // Observado no instante em que o cancelamento chega ao resolvedor, antes de o laco desfazer o item. Olhar o estado
                // depois de CancelAsync seria uma corrida: o cancelamento pode desfazer o lote inteiro, ate Concluida, de forma
                // sincrona dentro da propria chamada (causa do intermitente que falhou sob carga).
                estadoAoSerCancelado = _lote.Estado;
                throw;
            }

            return default;
        });

        var lote = Executar([Arquivo("r1", "original"), Arquivo("depois")], resolvedor, cts.Token);
        await chegou.Task;
        Assert.Equal(EstadoDoLote.AguardandoDecisao, _lote.Estado);

        await cts.CancelAsync();

        var resumo = (await lote).Valor;
        Assert.Equal(EstadoDoLote.Cancelando, estadoAoSerCancelado); // a mudanca e imediata e vem antes de qualquer reacao ao cancelamento
        Assert.Equal(["r1.pdf", "depois.pdf"], resumo.NaoImportadosPorCancelamento);
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
        AssertDiscoEBancoConsistentes();
    }

    [Fact]
    public async Task Quem_observa_o_cancelamento_no_resolvedor_ja_encontra_o_estado_Cancelando()
    {
        // Regressao deterministica da causa do intermitente: os callbacks de um CancellationToken rodam em LIFO (por particao),
        // entao um callback registrado pelo resolvedor depois do registro do lote rodava ANTES da transicao para Cancelando.
        await Executar([Arquivo("original")]);
        using var cts = new CancellationTokenSource();
        var chegou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observados = new List<EstadoDoLote>();
        var resolvedor = new ResolvedorFalso(async (_, _, _, ct) =>
        {
            for (var i = 0; i < 64; i++)
            {
                ct.Register(() => { lock (observados) { observados.Add(_lote.Estado); } });
            }

            chegou.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return default;
        });

        var lote = Executar([Arquivo("r1", "original"), Arquivo("depois")], resolvedor, cts.Token);
        await chegou.Task;
        await cts.CancelAsync();
        await lote;

        Assert.Equal(64, observados.Count);
        Assert.All(observados, e => Assert.Equal(EstadoDoLote.Cancelando, e));
    }

    [Fact]
    public async Task Depois_de_concluido_um_novo_lote_pode_comecar()
    {
        await Executar([Arquivo("a")]);
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);

        var segundo = await Executar([Arquivo("b")]);

        Assert.True(segundo.Sucesso);
        Assert.Equal(2, _banco.Livros.Count);
    }

    [Fact]
    public async Task Lote_comeca_ocioso_e_passa_por_em_andamento_ate_concluida()
    {
        Assert.Equal(EstadoDoLote.Ociosa, _lote.Estado);
        var vistos = new List<EstadoDoLote>();
        _trilha.AoChegarEm = _ => vistos.Add(_lote.Estado);

        await Executar([Arquivo("a")]);

        Assert.All(vistos, e => Assert.Equal(EstadoDoLote.EmAndamento, e));
        Assert.Equal(EstadoDoLote.Concluida, _lote.Estado);
    }

    [Fact]
    public async Task Excecao_de_defeito_fora_do_item_ainda_libera_o_lote()
    {
        // Uma lista nula e defeito do chamador: lanca, e nao deixa o lote preso (nem chega a iniciar).
        await Assert.ThrowsAsync<ArgumentNullException>(() => _lote.ExecutarAsync(null!, null, null, CancellationToken.None));
        Assert.Equal(EstadoDoLote.Ociosa, _lote.Estado);
    }
}
