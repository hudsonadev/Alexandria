using Alexandria.Application.Catalogo;
using Alexandria.Application.Extracao;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Extracao;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Armazenamento;
using Alexandria.Infrastructure.Tests.Extracao;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Catalogo;

/// <summary>
/// Biblioteca de verdade numa raiz temporaria: pastas, banco migrado, armazenamento, extrator real e o caso de uso.
/// Nunca toca o LocalAppData nem a Lixeira real, e a amostra so e lida (copiada para a raiz temporaria).
/// </summary>
internal sealed class AmbienteDeImportacao : IDisposable
{
    public AmbienteDeImportacao()
    {
        Disco = new AmbienteDeArmazenamento();
        Fabrica = new FabricaDeConexaoSqlite(Disco.Pastas.ArquivoDoBanco);
        BancoTemporario.NovoMigrador(Fabrica).Migrar();
        Consultas = new ConsultasDeLivros(Fabrica);
        Escrita = new FabricaDeUnidadeDeTrabalho(Fabrica);
    }

    public AmbienteDeArmazenamento Disco { get; }

    public FabricaDeConexaoSqlite Fabrica { get; }

    public ConsultasDeLivros Consultas { get; }

    public FabricaDeUnidadeDeTrabalho Escrita { get; }

    public ArmazenamentoDeArquivos Armazenamento => Disco.Armazenamento;

    public ImportarUmLivro Importar(Ganchos? ganchos = null, IExtratorTexto? extrator = null)
    {
        ganchos ??= new Ganchos();
        return new ImportarUmLivro(
            new ArmazenamentoComGancho(Armazenamento, ganchos),
            new ExtratorComGancho(extrator ?? ExecutaveisDeTeste.ClienteReal(), ganchos),
            new ConsultasComGancho(Consultas, ganchos),
            new FabricaComGancho(Escrita, ganchos),
            TimeProvider.System,
            NullLogger<ImportarUmLivro>.Instance);
    }

    /// <summary>
    /// O mesmo fluxo com a extracao do texto ligada (E5-2): <paramref name="paginas"/> e o extrator de paginas (o worker real por padrao; a Sonda nos
    /// testes de queda) e <paramref name="extrator"/> e o que inspeciona o PDF. O normalizador e o classificador sao os reais.
    /// </summary>
    public ImportarUmLivro ImportarComTexto(
        Ganchos? ganchos = null, IExtratorTexto? extrator = null, IExtratorDePaginas? paginas = null, OpcoesDeIndexacao? opcoes = null)
    {
        ganchos ??= new Ganchos();
        var real = ExecutaveisDeTeste.ClienteReal();
        var normalizador = new NormalizadorDeTexto();
        var texto = new ExtrairTextoDoPdf(
            paginas ?? real, new ClassificadorDeTexto(normalizador), normalizador, TimeProvider.System, NullLogger<ExtrairTextoDoPdf>.Instance, opcoes);
        return new ImportarUmLivro(
            new ArmazenamentoComGancho(Armazenamento, ganchos),
            new ExtratorComGancho(extrator ?? real, ganchos),
            new ConsultasComGancho(Consultas, ganchos),
            new FabricaComGancho(Escrita, ganchos),
            TimeProvider.System,
            NullLogger<ImportarUmLivro>.Instance,
            texto);
    }

    /// <summary>A reindexacao (E5-2; a tela e do E5-5) sobre o banco e o disco de verdade.</summary>
    public ExtrairEIndexarLivro Reindexar(IExtratorDePaginas? paginas = null, OpcoesDeIndexacao? opcoes = null)
    {
        var normalizador = new NormalizadorDeTexto();
        var texto = new ExtrairTextoDoPdf(
            paginas ?? ExecutaveisDeTeste.ClienteReal(), new ClassificadorDeTexto(normalizador), normalizador, TimeProvider.System,
            NullLogger<ExtrairTextoDoPdf>.Instance, opcoes);
        return new ExtrairEIndexarLivro(Consultas, Armazenamento, texto, Escrita, NullLogger<ExtrairEIndexarLivro>.Instance);
    }

    /// <summary>O lote (E2-4) sobre o mesmo fluxo real de um livro, com listador de pastas de verdade.</summary>
    public ImportarLivros Lote(Ganchos? ganchos = null) =>
        new(Importar(ganchos), new ListadorDePastas(), NullLogger<ImportarLivros>.Instance);

    /// <summary>A remocao (E2-6a) sobre o banco e o disco de verdade; a Lixeira e a falsa da raiz temporaria.</summary>
    public RemoverLivro Remover(Ganchos? ganchos = null)
    {
        ganchos ??= new Ganchos();
        return new RemoverLivro(
            new FabricaComGancho(Escrita, ganchos), new ArmazenamentoComGancho(Armazenamento, ganchos), NullLogger<RemoverLivro>.Instance);
    }

    public PrevisaoRemocao Previsao() => new(Consultas, Armazenamento, NullLogger<PrevisaoRemocao>.Instance);

    public ConsultarEstante Estante() => new(Consultas, NullLogger<ConsultarEstante>.Instance);

    public string[] PdfsGerenciados() =>
        Directory.Exists(Disco.Pastas.Livros) ? Directory.GetFiles(Disco.Pastas.Livros, "*", SearchOption.AllDirectories) : [];

    /// <summary>
    /// A invariante da importacao: nada em staging, e os arquivos em livros\ sao exatamente os do banco (nunca livro sem arquivo,
    /// nunca arquivo sem livro), com PRAGMA quick_check e foreign_key_check limpos.
    /// </summary>
    public void AssertConsistente(int livrosEsperados)
    {
        Assert.Empty(Disco.ArquivosDeStaging());

        using var conexao = Fabrica.Abrir();
        Assert.Equal(livrosEsperados, conexao.Escalar<int>("SELECT count(*) FROM book"));
        Assert.Equal(livrosEsperados, conexao.Escalar<int>("SELECT count(*) FROM book_file"));
        Assert.Empty(VerificadorDeBanco.QuickCheck(conexao));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(conexao));

        var noBanco = conexao.Colunas("SELECT rel_path FROM book_file")
            .Select(rel => Armazenamento.ResolverCaminho(rel).Valor)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var emDisco = PdfsGerenciados().Order(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(noBanco, emDisco);
        Assert.Empty(Directory.Exists(Disco.Pastas.Livros)
            ? Directory.GetDirectories(Disco.Pastas.Livros).Where(p => !Directory.EnumerateFileSystemEntries(p).Any())
            : []); // nem pasta vazia sobra
    }

    public SqliteConnection AbrirBanco() => Fabrica.Abrir();

    public void Dispose() => Disco.Dispose();
}
