using Alexandria.Infrastructure.Logs;
using Serilog;

namespace Alexandria.Infrastructure.Tests.Logs;

public sealed class FabricaDeLogTests
{
    private const string TituloUnico = "Tit-Unico-Memorias-Postumas-7f3a";
    private const string TermoUnico = "termo-buscado-unico-9c1d";
    private const string AutorUnico = "Autor-Unico-Machado-5b2e";
    private const string TrechoUnico = "trecho-de-livro-unico-3e8f";

    private static string LerLog(string pastaDeLogs)
    {
        var arquivos = Directory.GetFiles(pastaDeLogs, "alexandria-*.log");
        return string.Concat(arquivos.Select(File.ReadAllText));
    }

    [Fact]
    public void Excecao_com_caminho_unico_nao_vaza_no_arquivo_de_log()
    {
        using var raiz = new RaizTemporaria();
        var pastaDeLogs = Path.Combine(raiz.Caminho, "logs");
        var caminhoUnico = Path.Combine(raiz.Caminho, "dados", "livros", "pasta-unica-8d4c", "Nome Unico Do Livro.pdf");

        using (var log = FabricaDeLog.Criar(pastaDeLogs))
        {
            try
            {
                File.ReadAllBytes(caminhoUnico);
            }
            catch (IOException ex)
            {
                log.Error(ex, "Falha ao abrir o livro {LivroId}", "0192e1f4");
            }
        }

        var texto = LerLog(pastaDeLogs);
        Assert.Contains("0192e1f4", texto, StringComparison.Ordinal);
        Assert.Contains("DirectoryNotFoundException", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("pasta-unica-8d4c", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Nome Unico Do Livro", texto, StringComparison.Ordinal);
        Assert.DoesNotContain(raiz.Caminho, texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\'), texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"[A-Za-z]:[\\/]", texto);
    }

    [Fact]
    public void Excecao_interna_e_pilha_tambem_sao_saneadas()
    {
        using var raiz = new RaizTemporaria();
        var pastaDeLogs = Path.Combine(raiz.Caminho, "logs");
        var interna = new FileNotFoundException("nao achei", Path.Combine(raiz.Caminho, "interna-unica-1a2b.pdf"));
        var externa = new InvalidOperationException("envolveu " + interna.FileName, interna);

        using (var log = FabricaDeLog.Criar(pastaDeLogs))
        {
            log.Error(externa, "Falha");
        }

        var texto = LerLog(pastaDeLogs);
        Assert.Contains("InvalidOperationException", texto, StringComparison.Ordinal);
        Assert.Contains("FileNotFoundException", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("interna-unica-1a2b", texto, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"[A-Za-z]:[\\/]", texto);
    }

    [Fact]
    public void Dados_de_livro_em_propriedades_nao_chegam_ao_arquivo()
    {
        using var raiz = new RaizTemporaria();
        var pastaDeLogs = Path.Combine(raiz.Caminho, "logs");

        using (var log = FabricaDeLog.Criar(pastaDeLogs))
        {
            log.Information("Importado {LivroId} {Titulo} {Autor} {Paginas}", "0192e1f4", TituloUnico, AutorUnico, 320);
            log.Information("Busca {LivroId} {Termo} {Resultados}", "0192e1f4", TermoUnico, 7);
            log.Information("Citacao {Trecho} {Nota} {Texto}", TrechoUnico, TrechoUnico, TrechoUnico);
            log.Information("Anotado {@Destaque}", new { LivroId = "0192e1f4", Titulo = TituloUnico, Conteudo = TrechoUnico, Pagina = 12 });
            log.Information("Lote {Itens}", new[] { new { NomeArquivo = TituloUnico + ".pdf" } });
        }

        var texto = LerLog(pastaDeLogs);
        Assert.Contains("0192e1f4", texto, StringComparison.Ordinal);
        Assert.Contains("320", texto, StringComparison.Ordinal);
        Assert.Contains("12", texto, StringComparison.Ordinal);
        foreach (var segredo in new[] { TituloUnico, AutorUnico, TermoUnico, TrechoUnico })
        {
            Assert.DoesNotContain(segredo, texto, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Caminho_dentro_de_valor_de_propriedade_qualquer_e_saneado()
    {
        using var raiz = new RaizTemporaria();
        var pastaDeLogs = Path.Combine(raiz.Caminho, "logs");

        using (var log = FabricaDeLog.Criar(pastaDeLogs))
        {
            log.Warning("Mover falhou {Destino}", Path.Combine(raiz.Caminho, "destino-unico-6f6f"));
        }

        var texto = LerLog(pastaDeLogs);
        Assert.Contains("Mover falhou", texto, StringComparison.Ordinal);
        Assert.DoesNotContain("destino-unico-6f6f", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Arquivo_segue_o_nome_diario_do_ARCHITECTURE_6_6()
    {
        using var raiz = new RaizTemporaria();
        var pastaDeLogs = Path.Combine(raiz.Caminho, "logs");

        using (var log = FabricaDeLog.Criar(pastaDeLogs))
        {
            log.Information("ola");
        }

        var arquivo = Path.GetFileName(Assert.Single(Directory.GetFiles(pastaDeLogs)));
        Assert.Matches(@"^alexandria-\d{8}\.log$", arquivo);
    }

    [Fact]
    public void Nivel_padrao_e_Information_e_Debug_so_com_o_parametro()
    {
        using var raiz = new RaizTemporaria();
        var padrao = Path.Combine(raiz.Caminho, "padrao");
        var depuracao = Path.Combine(raiz.Caminho, "depuracao");

        using (var log = FabricaDeLog.Criar(padrao))
        {
            log.Debug("mensagem-debug");
            log.Information("mensagem-info");
        }

        using (var log = FabricaDeLog.Criar(depuracao, depuracao: true))
        {
            log.Debug("mensagem-debug");
        }

        var textoPadrao = LerLog(padrao);
        Assert.DoesNotContain("mensagem-debug", textoPadrao, StringComparison.Ordinal);
        Assert.Contains("mensagem-info", textoPadrao, StringComparison.Ordinal);
        Assert.Contains("mensagem-debug", LerLog(depuracao), StringComparison.Ordinal);
    }

    [Fact]
    public void Depuracao_tambem_passa_pelo_saneador()
    {
        using var raiz = new RaizTemporaria();
        var pasta = Path.Combine(raiz.Caminho, "logs");

        using (var log = FabricaDeLog.Criar(pasta, depuracao: true))
        {
            log.Debug("Lendo {Titulo} de {Origem}", TituloUnico, Path.Combine(raiz.Caminho, "origem-unica-2c2c"));
        }

        var texto = LerLog(pasta);
        Assert.DoesNotContain(TituloUnico, texto, StringComparison.Ordinal);
        Assert.DoesNotContain("origem-unica-2c2c", texto, StringComparison.Ordinal);
    }

    [Fact]
    public void Limite_de_tamanho_e_retencao_seguem_o_ARCHITECTURE()
    {
        Assert.Equal(14, FabricaDeLog.RetencaoEmArquivos);
        Assert.Equal(10L * 1024 * 1024, FabricaDeLog.LimiteDeBytesPorArquivo);
    }
}
