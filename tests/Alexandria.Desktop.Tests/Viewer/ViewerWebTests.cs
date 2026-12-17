using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Arquivos do viewer web: vendor do PDF.js (manifesto, licencas, o que nao pode ir), CSP, contrato JS x C# e regras de seguranca.</summary>
public sealed partial class ViewerWebTests
{
    internal static string PastaWebNaFonte()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidato = Path.Combine(dir.FullName, "src", "Alexandria.Desktop", "Viewer", "Web");
            if (Directory.Exists(candidato))
            {
                return candidato;
            }
        }

        throw new DirectoryNotFoundException("src\\Alexandria.Desktop\\Viewer\\Web nao encontrado acima de " + AppContext.BaseDirectory);
    }

    private static readonly string[] ArquivosProprios = ["index.html", "viewer.js", "leitor.js", "protocolo.js", "teclado.js", "selecao.js", "geometria.js", "barra.js", "busca.js", "ocorrencias.js", "viewer.css"];

    private static string Sha(string arquivo)
    {
        using var s = File.OpenRead(arquivo);
        return Convert.ToHexStringLower(SHA256.HashData(s));
    }

    // ---------- vendor ----------

    [Fact]
    public void Manifesto_do_pdfjs_confere_com_os_arquivos_vendorizados_e_nao_falta_nem_sobra_arquivo()
    {
        var pdfjs = Path.Combine(PastaWebNaFonte(), "pdfjs");
        var manifesto = File.ReadAllLines(Path.Combine(pdfjs, "MANIFESTO.sha256"))
            .Where(l => l.Length > 0)
            .Select(l => (Hash: l[..64], Caminho: l[66..]))
            .ToList();

        var emDisco = Directory.EnumerateFiles(pdfjs, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(pdfjs, f).Replace('\\', '/'))
            .Where(f => f != "MANIFESTO.sha256")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(emDisco, manifesto.Select(m => m.Caminho).ToList());
        foreach (var (hash, caminho) in manifesto)
        {
            Assert.Equal(hash, Sha(Path.Combine(pdfjs, caminho)));
        }
    }

    [Fact]
    public void Pacote_vendorizado_e_o_pdfjs_dist_6_5_438_Apache_2_0()
    {
        var pacote = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "pdfjs", "PACKAGE.json"));

        Assert.Contains("\"name\": \"pdfjs-dist\"", pacote, StringComparison.Ordinal);
        Assert.Contains("\"version\": \"6.5.438\"", pacote, StringComparison.Ordinal);
        Assert.Contains("\"license\": \"Apache-2.0\"", pacote, StringComparison.Ordinal);
    }

    [Fact]
    public void Avisos_de_licenca_exigidos_acompanham_o_que_e_distribuido()
    {
        var pdfjs = Path.Combine(PastaWebNaFonte(), "pdfjs");
        string[] exigidos =
        [
            "LICENSE", "cmaps/LICENSE", "iccs/LICENSE",
            "wasm/LICENSE_JBIG2", "wasm/LICENSE_OPENJPEG", "wasm/LICENSE_QCMS", "wasm/LICENSE_QUICKJS",
            "wasm/LICENSE_PDFJS_JBIG2", "wasm/LICENSE_PDFJS_OPENJPEG", "wasm/LICENSE_PDFJS_QCMS", "wasm/LICENSE_PDFJS_QUICKJS",
        ];

        foreach (var arquivo in exigidos)
        {
            var caminho = Path.Combine(pdfjs, arquivo);
            Assert.True(File.Exists(caminho), "Falta o aviso: " + arquivo);
            Assert.True(new FileInfo(caminho).Length > 200, "Aviso vazio: " + arquivo);
        }

        Assert.Contains("Apache License", File.ReadAllText(Path.Combine(pdfjs, "LICENSE")), StringComparison.Ordinal);
        Assert.Contains("Adobe", File.ReadAllText(Path.Combine(pdfjs, "cmaps", "LICENSE")), StringComparison.Ordinal);
        Assert.Contains("CC0", File.ReadAllText(Path.Combine(pdfjs, "iccs", "LICENSE")), StringComparison.Ordinal);
    }

    [Fact]
    public void Nao_distribui_standard_fonts_nem_Foxit_nem_Liberation_nem_dependencias_do_Node()
    {
        var pdfjs = Path.Combine(PastaWebNaFonte(), "pdfjs");
        var todos = Directory.EnumerateFiles(pdfjs, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(pdfjs, f)).ToList();

        Assert.False(Directory.Exists(Path.Combine(pdfjs, "standard_fonts")), "DEC-026: standard_fonts/ nao e distribuida");
        Assert.DoesNotContain(todos, f => f.Contains("Liberation", StringComparison.OrdinalIgnoreCase) || f.Contains("Foxit", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(todos, f => f.EndsWith(".pfb", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".map", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(todos, f => f.Contains("napi", StringComparison.OrdinalIgnoreCase) || f.Contains("node_modules", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Mantem_cmaps_wasm_e_iccs_conforme_decisao_do_gestor()
    {
        var pdfjs = Path.Combine(PastaWebNaFonte(), "pdfjs");

        Assert.True(Directory.GetFiles(Path.Combine(pdfjs, "cmaps"), "*.bcmap").Length > 100);
        Assert.True(File.Exists(Path.Combine(pdfjs, "wasm", "qcms_bg.wasm")));
        Assert.True(File.Exists(Path.Combine(pdfjs, "wasm", "openjpeg.wasm")));
        Assert.True(File.Exists(Path.Combine(pdfjs, "wasm", "jbig2.wasm")));
        Assert.True(File.Exists(Path.Combine(pdfjs, "iccs", "CGATS001Compat-v2-micro.icc")));
    }

    [Fact]
    public void O_build_copia_o_viewer_para_Viewer_ao_lado_do_executavel_sem_alterar_nenhum_byte()
    {
        var fonte = PastaWebNaFonte();
        var saida = Path.Combine(AppContext.BaseDirectory, "Viewer");

        Assert.True(File.Exists(Path.Combine(saida, "index.html")), "Viewer\\index.html nao foi copiado para a saida");
        foreach (var arquivo in Directory.EnumerateFiles(fonte, "*", SearchOption.AllDirectories))
        {
            var relativo = Path.GetRelativePath(fonte, arquivo);
            var copia = Path.Combine(saida, relativo);
            Assert.True(File.Exists(copia), "Nao copiado: " + relativo);
            Assert.Equal(Sha(arquivo), Sha(copia));
        }
    }

    // ---------- seguranca do viewer ----------

    [Fact]
    public void Meta_CSP_do_viewer_e_a_restritiva_do_ARCHITECTURE_3_3()
    {
        var html = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "index.html"));
        var csp = CspDoHtml().Match(html).Groups[1].Value;

        Assert.StartsWith("default-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("script-src 'self' 'wasm-unsafe-eval'", csp, StringComparison.Ordinal);
        Assert.Contains("connect-src 'self' https://livros.alexandria.local", csp, StringComparison.Ordinal);
        Assert.Contains("object-src 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("base-uri 'none'", csp, StringComparison.Ordinal);
        Assert.Contains("form-action 'none'", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("'unsafe-eval'", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src 'self' 'unsafe-inline'", csp, StringComparison.Ordinal);
        Assert.DoesNotMatch("(?i)https?://(?!livros\\.alexandria\\.local)", csp);
    }

    [Fact]
    public void Codigo_proprio_do_viewer_nao_usa_eval_nem_carrega_conteudo_remoto_nem_exibe_caminho()
    {
        var pasta = PastaWebNaFonte();
        foreach (var nome in ArquivosProprios)
        {
            var texto = File.ReadAllText(Path.Combine(pasta, nome));
            var semComentarios = Regex.Replace(texto, "//.*|/\\*[\\s\\S]*?\\*/|<!--[\\s\\S]*?-->", string.Empty);

            Assert.DoesNotMatch("\\beval\\s*\\(", semComentarios);
            Assert.DoesNotMatch("new\\s+Function\\s*\\(", semComentarios);
            Assert.DoesNotMatch("\\bdocument\\.write\\b", semComentarios);
            Assert.DoesNotMatch("\\.innerHTML\\s*=", semComentarios);
            Assert.DoesNotMatch("(?i)(src|href)\\s*=\\s*[\"']https?:", semComentarios);
            Assert.DoesNotMatch("(?i)\\bfile:///", semComentarios);
            Assert.DoesNotMatch("(?i)\\b[a-z]:\\\\\\\\?", semComentarios);
            // URLs absolutas so para o proprio host virtual de livros (conferido no protocolo) e para a CSP.
            foreach (Match m in Regex.Matches(semComentarios, "https?://[^\\s\"'`)]+"))
            {
                Assert.True(m.Value.Contains("alexandria.local", StringComparison.Ordinal), nome + ": URL externa " + m.Value);
            }
        }
    }

    [Fact]
    public void Viewer_nao_tem_barra_de_ferramentas_html_nem_dependencia_externa_no_html()
    {
        var html = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "index.html"));

        Assert.DoesNotContain("<button", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch("(?i)<script(?![^>]*\\bsrc=)", html);   // nenhum script inline
    }

    [Fact]
    public void Viewer_define_as_variaveis_CSS_da_camada_de_texto_de_paginas_rotacionadas()
    {
        // Regressao do bug da PoC-1 (ARCHITECTURE 8.3): sem estas 4 variaveis o texto de /Rotate 90 e 270 sai deslocado.
        var leitor = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "leitor.js"));

        foreach (var variavel in new[] { "--total-scale-factor", "--scale-factor", "--scale-round-x", "--scale-round-y" })
        {
            Assert.Contains(variavel, leitor, StringComparison.Ordinal);
        }
    }

    // ---------- contrato JS x C# ----------

    [Fact]
    public void Constantes_do_protocolo_no_JS_repetem_as_do_C_sharp()
    {
        var js = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "protocolo.js"));

        Assert.Equal(LimitesDoProtocolo.Versao, Inteiro(js, "VERSAO"));
        Assert.Equal(LimitesDoProtocolo.PaginaMaxima, Inteiro(js, "PAGINA_MAX"));
        Assert.Equal(LimitesDoProtocolo.TamanhoMaximoDaMensagemEmBytes, 2 * 1024 * 1024);
        Assert.Contains("LIMITE_BYTES = 2 * 1024 * 1024", js, StringComparison.Ordinal);
        Assert.Equal(LimitesDoProtocolo.FatorDeZoomMinimo, Decimal(js, "ZOOM_MIN"));
        Assert.Equal(LimitesDoProtocolo.FatorDeZoomMaximo, Decimal(js, "ZOOM_MAX"));
        Assert.Equal(LimitesDoProtocolo.EscalaEfetivaMinima, Decimal(js, "ESCALA_EFETIVA_MIN"));
        Assert.Equal(LimitesDoProtocolo.EscalaEfetivaMaxima, Decimal(js, "ESCALA_EFETIVA_MAX"));
        Assert.Equal(LimitesDoProtocolo.TamanhoMaximoDaMensagemTecnica, Inteiro(js, "MENSAGEM_TECNICA_MAX"));
        Assert.Contains("[0, 90, 180, 270]", js, StringComparison.Ordinal);
        Assert.Equal(LimitesDoProtocolo.SelecaoPaginasMaximas, Inteiro(js, "SELECAO_PAGINAS_MAX"));
        Assert.Equal(LimitesDoProtocolo.SelecaoRetangulosMaximosPorPagina, Inteiro(js, "SELECAO_RETANGULOS_MAX"));
        Assert.Equal(LimitesDoProtocolo.CitacaoMaximaPorPagina, Inteiro(js, "SELECAO_CITACAO_MAX"));
        Assert.Equal(LimitesDoProtocolo.OcorrenciasTermosMaximos, Inteiro(js, "OCORRENCIAS_TERMOS_MAX"));
        Assert.Equal(LimitesDoProtocolo.OcorrenciaTermoMaximo, Inteiro(js, "OCORRENCIA_TERMO_MAX"));
        Assert.Equal(LimitesDoProtocolo.OrdemNaPaginaMaxima, Inteiro(js, "ORDEM_NA_PAGINA_MAX"));
        Assert.Equal(LimitesDoProtocolo.PontoDoMenuMaximo, Inteiro(js, "PONTO_DO_MENU_MAX"));
    }

    [Fact]
    public void Constantes_dos_destaques_no_JS_repetem_as_do_C_sharp_e_da_Application()
    {
        var js = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "protocolo.js"));

        Assert.Equal(LimitesDoProtocolo.DestaqueRetangulosMaximos, Inteiro(js, "DESTAQUE_RETANGULOS_MAX"));
        Assert.Equal(LimitesDoProtocolo.DestaquesPorDefinicao, Inteiro(js, "DESTAQUES_POR_DEFINICAO"));
        Assert.Equal(LimitesDoProtocolo.RetangulosPorDefinicao, Inteiro(js, "RETANGULOS_POR_DEFINICAO"));
        Assert.Equal(LimitesDoProtocolo.DestaquesMaximosNoViewer, Inteiro(js, "DESTAQUES_MAX"));
        Assert.Equal(Alexandria.Application.Leitura.LimitesDeDestaque.PorLivro, LimitesDoProtocolo.DestaquesMaximosNoViewer);
        Assert.Equal(Alexandria.Application.Leitura.LimitesDeDestaque.RetangulosPorDestaque, LimitesDoProtocolo.DestaqueRetangulosMaximos);
        Assert.Equal(Alexandria.Application.Leitura.LimitesDeDestaque.CaracteresDaCitacao, LimitesDoProtocolo.CitacaoMaximaPorPagina);
        Assert.Equal(Alexandria.Application.Leitura.LimitesDeDestaque.PaginasPorSelecao, LimitesDoProtocolo.SelecaoPaginasMaximas);
    }

    [Fact]
    public void Atalhos_permitidos_no_JS_sao_exatamente_os_do_C_sharp()
    {
        var js = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "protocolo.js"));
        var bloco = Regex.Match(js, "ATALHOS = new Set\\(\\[(.*?)\\]\\)").Groups[1].Value;
        var noJs = Regex.Matches(bloco, "'([^']+)'").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

        Assert.True(noJs.SetEquals(LimitesDoProtocolo.AtalhosPermitidos), "Atalhos divergem entre protocolo.js e LimitesDoProtocolo.cs");
    }

    [Fact]
    public void Acoes_da_selecao_no_JS_sao_as_do_C_sharp_e_o_pinoClicado_e_um_tipo_conhecido_dos_dois_lados()
    {
        var js = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "protocolo.js"));
        var bloco = Regex.Match(js, "ACOES_DA_SELECAO = \\[(.*?)\\]").Groups[1].Value;
        var noJs = Regex.Matches(bloco, "'([^']+)'").Select(m => m.Groups[1].Value).ToList();

        Assert.Equal(Enum.GetNames<Alexandria.Desktop.Viewer.Protocolo.AcaoDeSelecao>().Select(n => n.ToLowerInvariant()).Order(), noJs.Order());
        var viewer = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "viewer.js"));
        Assert.Contains("emitir('pinoClicado'", viewer, StringComparison.Ordinal);
        Assert.True(Alexandria.Desktop.Viewer.Protocolo.LeitorDeEventos.Ler("{\"v\":1,\"tipo\":\"pinoClicado\",\"dados\":{\"id\":\"0197a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\"}}").Valida);
    }

    [Fact]
    public void Ctrl_J_tem_um_dono_so_por_lado_na_lista_de_atalhos_e_nao_e_tratado_pelo_viewer_alem_de_repassar()
    {
        var js = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "teclado.js"));

        Assert.Contains("Ctrl+J", LimitesDoProtocolo.AtalhosPermitidos);
        Assert.DoesNotContain("acaoSelecao", js, StringComparison.Ordinal); // o teclado so repassa o atalho; o pedido de anotar e do host
    }

    [Fact]
    public void Regex_da_URL_de_livro_no_JS_e_a_mesma_do_C_sharp()
    {
        var js = File.ReadAllText(Path.Combine(PastaWebNaFonte(), "protocolo.js"));
        var noJs = Regex.Match(js, "URL_DE_LIVRO = /(.*)/;").Groups[1].Value.Replace("\\/", "/");

        Assert.Equal(HostsDoViewer.UrlDeLivro().ToString(), noJs);
    }

    private static int Inteiro(string js, string nome) => int.Parse(Regex.Match(js, "export const " + nome + " = (\\d+);").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

    private static double Decimal(string js, string nome) => double.Parse(Regex.Match(js, "export const " + nome + " = ([\\d.]+);").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

    [GeneratedRegex("http-equiv=\"Content-Security-Policy\"\\s+content=\"([^\"]*)\"")]
    private static partial Regex CspDoHtml();
}
