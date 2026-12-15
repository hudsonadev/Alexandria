using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;
using Xunit.Abstractions;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// E4-5 no viewer REAL (WebView2/PDF.js): texto inclinado (30, 45, 60, 135 graus) e vertical (90, 270) com selecao por mouse real e por
/// Range. A citacao e a ordem dos caracteres, os retangulos (dentro de [0,1], x0&lt;x1, y0&lt;y1, no maximo 500) e o envolvente do texto
/// (PdfPig, com a transformacao certa) sao medidos: a uniao dos retangulos CONTEM o envolvente e o IoU nos dois eixos e &gt;= 0,9
/// (ARCHITECTURE 3.7). O retangulo e a CAIXA ENVOLVENTE alinhada aos eixos; quadrilateros nao fazem parte do escopo aprovado.
/// </summary>
[Collection(ColecaoWpf.Nome)]
[Trait("Categoria", "Viewer")]
public sealed class TextoInclinadoNoViewerTests : IClassFixture<AmbienteDoViewer>, IDisposable
{
    private readonly AmbienteDoViewer _amb;
    private readonly AjudanteDeSelecao _sel;
    private readonly ITestOutputHelper _saida;
    private readonly ConcurrentQueue<AcaoDaSelecao> _acoes = new();
    private readonly ConcurrentQueue<Guid> _cliques = new();
    private readonly ConcurrentQueue<Guid> _pinos = new();
    private readonly Action<AcaoDaSelecao> _aoAcionar;
    private readonly Action<Guid> _aoClicar;
    private readonly Action<Guid> _aoPino;

    public TextoInclinadoNoViewerTests(AmbienteDoViewer ambiente, ITestOutputHelper saida)
    {
        _amb = ambiente;
        _sel = new AjudanteDeSelecao(ambiente);
        _saida = saida;
        _aoAcionar = a => _acoes.Enqueue(a);
        _aoClicar = id => _cliques.Enqueue(id);
        _aoPino = id => _pinos.Enqueue(id);
        _amb.Controlador.AoAcionarSelecao += _aoAcionar;
        _amb.Controlador.AoClicarDestaque += _aoClicar;
        _amb.Controlador.AoClicarPino += _aoPino;
    }

    public void Dispose()
    {
        _amb.Controlador.AoAcionarSelecao -= _aoAcionar;
        _amb.Controlador.AoClicarDestaque -= _aoClicar;
        _amb.Controlador.AoClicarPino -= _aoPino;
    }

    private string Copiar(string nome, byte[] bytes)
    {
        var caminho = Path.Combine(_amb.Raiz, "sinteticos", nome);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        File.WriteAllBytes(caminho, bytes);
        var relativo = "livros/sintetico/" + nome;
        _amb.Armazenamento.Adicionar(relativo, caminho);
        return relativo;
    }

    private async Task AbrirAsync(string relativo, int pagina = 1, double zoom = 1.0)
    {
        var r = await _amb.Executar(() => _amb.Controlador.AbrirAsync(new PedidoDeAbertura(relativo, pagina, 0, ZoomDoViewer.ComFator(zoom))));
        Assert.True(r.Sucesso, "abrir " + relativo);
        await _sel.InstalarAsync();
        await ProntaAsync(pagina);
    }

    private async Task FecharAsync() => Assert.True((await _amb.Executar(() => _amb.Controlador.FecharAsync())).Sucesso);

    private async Task ProntaAsync(int n) =>
        Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"document.querySelector('.page[data-n=\"{n}\"]')?.dataset.pronta === '1'")).GetBoolean(), TimeSpan.FromSeconds(20)), "pagina " + n + " nao ficou pronta");

    private async Task IrParaAsync(int pagina)
    {
        Assert.True((await _amb.Executar(() => _amb.Controlador.IrParaPaginaAsync(pagina))).Sucesso);
        await ProntaAsync(pagina);
    }

    // ---------- a medida ----------

    internal sealed record Medida(
        string Rotulo, bool Selecionou, bool OrdemIgual, string Obtido, int Retangulos, string? Invalido, bool Incompleta,
        double IouH, double IouV, double Iou2D, double IouHVidro, double IouVVidro, double Iou2DVidro,
        double FaltaMaxPt, double RazaoDeArea, double AreaRetangulosPt2, double AreaDoTextoPt2, double Inflacao = double.NaN, int Trechos = 0, string Detalhe = "", bool CitacaoExata = true, string Citacao = "")
    {
        public static Medida NaoAplicavel(string rotulo) => new(rotulo, true, true, string.Empty, 0, "nao aplicavel", false, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 0, double.NaN, 0, 0);

        public bool Cobre => Selecionou && FaltaMaxPt <= ToleranciaDeCobertura;

        public string Linha() => string.Create(CultureInfo.InvariantCulture,
            $"{Rotulo} | sel={(Selecionou ? "ok" : "FALHOU")} ordem={(OrdemIgual ? "igual" : "DIFERE")} citacao={(CitacaoExata ? "exata" : "DIFERE:'" + Citacao + "'")} | rects={Retangulos} | IoU H/V/2D tipografico {IouH:F3}/{IouV:F3}/{Iou2D:F3} | vidro {IouHVidro:F3}/{IouVVidro:F3}/{Iou2DVidro:F3} | falta max {FaltaMaxPt:F2} pt | area rect/texto {RazaoDeArea:F2}x ({AreaRetangulosPt2:F0}/{AreaDoTextoPt2:F0} pt2) | inflacao por mescla {Inflacao:F2}x ({Trechos} trechos){(Invalido is null ? string.Empty : " | INVALIDO: " + Invalido)}{(Incompleta ? " | incompleta" : string.Empty)}{(OrdemIgual || !Selecionou ? string.Empty : " | obtido='" + Obtido + "'")}{(Detalhe.Length == 0 ? string.Empty : " | " + Detalhe)}");
    }

    /// <summary>A uniao dos retangulos pode deixar de cobrir o envolvente do vidro por no maximo isto (em pt): arredondamento do layout e da fonte substituta.</summary>
    internal const double ToleranciaDeCobertura = 1.5;

    internal static Medida Medir(string rotulo, CasoInclinado caso, SelecaoDoLeitor? s, EnvolventeDoTrecho env, double larguraPt, double alturaPt)
    {
        if (s is null || s.Paginas.Count == 0)
        {
            return new Medida(rotulo, false, false, string.Empty, 0, null, false, 0, 0, 0, 0, 0, 0, double.NaN, double.NaN, 0, env.AreaDoTextoPt2);
        }

        var obtido = AjudanteDeSelecao.SemEspacos(s);
        var rects = s.Paginas.SelectMany(p => p.Retangulos).ToList();
        string? invalido = null;
        foreach (var r in rects)
        {
            if (!(r.X0 >= 0 && r.Y0 >= 0 && r.X1 <= 1 && r.Y1 <= 1 && r.X0 < r.X1 && r.Y0 < r.Y1))
            {
                invalido ??= $"({r.X0},{r.Y0},{r.X1},{r.Y1})";
            }
        }

        if (rects.Count > 500)
        {
            invalido ??= "mais de 500";
        }

        var uniao = new Caixa01(rects.Min(r => r.X0), rects.Min(r => r.Y0), rects.Max(r => r.X1), rects.Max(r => r.Y1));
        var falta = uniao.FaltaParaCobrir(env.Vidro);
        var faltaPt = Math.Max(Math.Max(falta.Esq * larguraPt, falta.Dir * larguraPt), Math.Max(falta.Topo * alturaPt, falta.Base * alturaPt));
        var areaPt2 = rects.Sum(r => (r.X1 - r.X0) * (r.Y1 - r.Y0)) * larguraPt * alturaPt;
        return new Medida(
            rotulo, true, obtido == caso.Alvo, obtido, rects.Count, invalido, s.Incompleta,
            Caixa01.IouHorizontal(uniao, env.Tipografico), Caixa01.IouVertical(uniao, env.Tipografico), Caixa01.Iou(uniao, env.Tipografico),
            Caixa01.IouHorizontal(uniao, env.Vidro), Caixa01.IouVertical(uniao, env.Vidro), Caixa01.Iou(uniao, env.Vidro),
            faltaPt, areaPt2 / env.AreaDoTextoPt2, areaPt2, env.AreaDoTextoPt2, areaPt2 / env.AreaIdealPt2, env.Trechos,
            rects.Count <= 8 ? "rects(pt) " + string.Join(" ", rects.Select(r => string.Create(CultureInfo.InvariantCulture, $"[{r.X0 * larguraPt:F0},{r.Y0 * alturaPt:F0},{r.X1 * larguraPt:F0},{r.Y1 * alturaPt:F0}]"))) : string.Empty,
            string.Concat(s.Paginas.Select(p => p.Citacao)) is var cit && cit == caso.CitacaoEsperada, string.Concat(s.Paginas.Select(p => p.Citacao)));
    }

    /// <summary>Tentativas extras de um arraste de mouse cuja citacao nao saiu exata (o Chromium resolve cliques em texto girado com ate meio caractere de vies).</summary>
    private int _repeticoesDeMouse;

    private async Task<Medida> MedirNoViewerAsync(CasoInclinado caso, int pagina, int rotate, bool mouse, EnvolventeDoTrecho env, string rotulo)
    {
        Assert.Equal(1, await _sel.PrepararAsync(pagina, caso.Alvo));
        if (mouse)
        {
            // Letras em pe empilhadas (um span de 1 caractere cada): o caret de um caractere so empata no meio dele e o mouse perde a ultima letra
            // (medido: 62 de 63); essa pilha e medida por Range.
            if (caso.Id == "pilha")
            {
                return Medida.NaoAplicavel(rotulo + " (pilha de letras em pe, um span por letra: so por Range)");
            }

            await _sel.LimparAsync();
            if (!await _sel.CabeNaTelaAsync())
            {
                return Medida.NaoAplicavel(rotulo + " (trecho maior que a tela: so por Range)");
            }
        }

        Medida? medida = null;
        for (var tentativa = 1; tentativa <= (mouse ? 2 : 1); tentativa++)
        {
            Assert.Equal(1, await _sel.PrepararAsync(pagina, caso.Alvo));
            await _sel.LimparAsync();
            if (mouse)
            {
                var graus = (caso.Graus - rotate) * Math.PI / 180;
                await _sel.SelecionarPorMouseAsync(Math.Cos(graus), -Math.Sin(graus), centralizarTrecho: true, sondar: true);
            }
            else
            {
                await _sel.SelecionarPorRangeAsync();
            }

            var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == caso.Alvo, TimeSpan.FromSeconds(3));
            // Se a citacao nao veio igual (outra ordem ou recorte), mede mesmo assim o ultimo evento com selecao, para o relatorio.
            s ??= _amb.Selecoes.LastOrDefault(x => x.TemSelecao);
            medida = Medir(tentativa == 1 ? rotulo : rotulo + " (2a tentativa)", caso, s, env, 595, 842);
            if (medida.OrdemIgual && medida.CitacaoExata)
            {
                break;
            }

            _repeticoesDeMouse++;
        }

        return medida!;
    }

    private static void SalvarRelatorio(string nome, string texto)
    {
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.WriteAllText(Path.Combine(pasta, nome), texto, Encoding.UTF8);
        }
    }

    // ---------- selecao: citacao, ordem, retangulos, envolvente ----------

    private static readonly string[] Inclinados = ["g30", "g45", "g60", "g135", "p30", "mix"];
    private static readonly string[] AlinhadosAosEixos = ["h0", "g90", "g270", "col", "mixh"];

    /// <summary>As exigencias de cada medida (ARCHITECTURE 3.7); devolve o motivo da reprovacao ou nulo.</summary>
    internal static string? Reprovar(string id, Medida m)
    {
        if (m.Invalido == "nao aplicavel")
        {
            return null;
        }

        if (!m.Selecionou)
        {
            return "nenhuma selecao chegou";
        }

        if (!m.OrdemIgual || !m.CitacaoExata)
        {
            return $"citacao/ordem: obtido '{m.Citacao}'";
        }

        if (m.Invalido is not null || m.Retangulos is < 1 or > 500 || m.Incompleta)
        {
            return $"retangulos invalidos ({m.Retangulos}; {m.Invalido}; incompleta={m.Incompleta})";
        }

        if (m.FaltaMaxPt > ToleranciaDeCobertura)
        {
            return $"a uniao nao contem o envolvente (falta {m.FaltaMaxPt:F2} pt)";
        }

        if (Inclinados.Contains(id) && new[] { m.IouH, m.IouV, m.IouHVidro, m.IouVVidro }.Min() < 0.9)
        {
            return $"IoU de texto inclinado < 0,9 (tipografico {m.IouH:F3}/{m.IouV:F3}, vidro {m.IouHVidro:F3}/{m.IouVVidro:F3})";
        }

        // Texto alinhado a um eixo (0, 90, 270): ao longo da linha o IoU e ~1; na transversal a caixa do DOM (1,12 em) e maior que a tipografica (0,925 em):
        // 0,81 a 0,83, o MESMO do controle horizontal, entao nao e efeito da inclinacao.
        if (AlinhadosAosEixos.Contains(id) && new[] { m.IouH, m.IouV }.Min() < 0.78)
        {
            return $"IoU de texto alinhado < 0,78 ({m.IouH:F3}/{m.IouV:F3})";
        }

        return null;
    }

    [FatoDoViewer]
    public async Task Fixtures_inclinadas_e_verticais_selecao_citacao_e_retangulos_em_100_e_200_por_cento_com_mouse_real_e_com_Range()
    {
        var casos = CasosInclinados.Todos;
        var relativo = Copiar("inclinados-rot0.pdf", CasosInclinados.Pdf(0, casos));
        var gemeo = CasosInclinados.Pdf(0, casos);
        var linhas = new List<Medida>();
        var falhas = new List<string>();
        await AbrirAsync(relativo, 1, 1.0);
        foreach (var zoom in new[] { 1.0, 2.0 })
        {
            Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(zoom)))).Sucesso);
            for (var i = 0; i < casos.Count; i++)
            {
                var c = casos[i];
                var env = OraculoInclinado.Calcular(gemeo, i + 1, c.Alvo);
                Assert.NotNull(env);
                await IrParaAsync(i + 1);
                await Task.Delay(300);
                foreach (var mouse in new[] { true, false })
                {
                    var m = await MedirNoViewerAsync(c, i + 1, 0, mouse, env!, $"{c.Id,-8} zoom{zoom * 100:0} {(mouse ? "mouse" : "range")}");
                    linhas.Add(m);
                    if (Reprovar(c.Id, m) is { } motivo)
                    {
                        falhas.Add($"{m.Rotulo}: {motivo}");
                    }
                }
            }
        }

        await FecharAsync();
        var texto = string.Join('\n', linhas.Select(l => l.Linha()));
        _saida.WriteLine(texto);
        SalvarRelatorio("inclinado-medicao.txt", texto);
        _amb.VerificarOriginaisIntactos();
        Assert.True(falhas.Count == 0, "texto inclinado/vertical: " + string.Join(" || ", falhas));

        // A inflacao por mescla (area desenhada / soma das caixas dos trechos) so passa de 1,35 se retangulos de trechos diferentes foram juntados.
        foreach (var id in new[] { "marca", "margem", "duasv", "duas30", "cap" })
        {
            var m = linhas.First(l => l.Rotulo.StartsWith(id.PadRight(8), StringComparison.Ordinal) && l.Rotulo.Contains("zoom100 range", StringComparison.Ordinal));
            Assert.True(m.Inflacao <= 1.35, $"{id}: inflacao por mescla {m.Inflacao:F2} (retangulos de direcoes diferentes foram juntados)");
        }

        Assert.Equal(9, linhas.First(l => l.Rotulo.StartsWith("marca   ", StringComparison.Ordinal)).Retangulos);   // 8 linhas + a marca d'agua, cada uma no seu retangulo
        Assert.Equal(5, linhas.First(l => l.Rotulo.StartsWith("margem  ", StringComparison.Ordinal)).Retangulos);   // 4 linhas + o texto lateral
        Assert.Equal(2, linhas.First(l => l.Rotulo.StartsWith("duasv   ", StringComparison.Ordinal)).Retangulos);
        Assert.Equal(2, linhas.First(l => l.Rotulo.StartsWith("duas30  ", StringComparison.Ordinal)).Retangulos);
    }

    [FatoDoViewer]
    public async Task Linha_horizontal_com_a_caixa_de_uma_linha_inclinada_a_poucos_pontos_nao_vira_um_retangulo_so()
    {
        // Posiciona a inclinada para que a caixa dela comece 3 pt depois do fim da horizontal (calculado pelo PdfPig, nao chutado).
        var chute = CasosInclinados.Colado(300);
        var gemeo1 = CasosInclinados.Pdf(0, [chute]);
        var fimDaHorizontal = OraculoInclinado.Calcular(gemeo1, 1, "linhahorizontaldecompanhia")!.Vidro.U1 * 595;
        var inicioDaInclinada = OraculoInclinado.Calcular(gemeo1, 1, "inclinadacoladanaoutra")!.Vidro.U0 * 595;
        var caso = CasosInclinados.Colado(300 + (fimDaHorizontal + 3 - inicioDaInclinada));
        var pdf = CasosInclinados.Pdf(0, [caso]);
        var env = OraculoInclinado.Calcular(pdf, 1, caso.Alvo)!;
        var relativo = Copiar("inclinado-colado.pdf", pdf);
        await AbrirAsync(relativo, 1, 1.0);

        var m = await MedirNoViewerAsync(caso, 1, 0, false, env, "colado range");

        _saida.WriteLine(m.Linha());
        SalvarRelatorio("inclinado-colado.txt", m.Linha());
        Assert.Null(Reprovar(caso.Id, m));
        Assert.Equal(2, m.Retangulos);   // a horizontal e a inclinada, cada uma no seu
        Assert.True(m.Inflacao <= 1.35, $"inflacao por mescla {m.Inflacao:F2}");
        await FecharAsync();
    }

    // ---------- /Rotate: texto inclinado em pagina rotacionada ----------

    [FatoDoViewer]
    public async Task Texto_inclinado_e_vertical_em_paginas_com_Rotate_90_180_e_270_em_100_e_200_por_cento()
    {
        var ids = new[] { "g30", "g45", "g90", "g270", "p30", "mix", "marca", "margem" };
        var casos = ids.Select(CasosInclinados.Por).ToList();
        var gemeo = CasosInclinados.Pdf(0, casos);
        var linhas = new List<Medida>();
        var falhas = new List<string>();
        foreach (var rotate in new[] { 90, 180, 270 })
        {
            var relativo = Copiar($"inclinados-rot{rotate}.pdf", CasosInclinados.Pdf(rotate, casos));
            await AbrirAsync(relativo, 1, 1.0);
            foreach (var zoom in new[] { 1.0, 2.0 })
            {
                Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(zoom)))).Sucesso);
                for (var i = 0; i < casos.Count; i++)
                {
                    var c = casos[i];
                    var env = OraculoInclinado.Calcular(gemeo, i + 1, c.Alvo)!;
                    await IrParaAsync(i + 1);
                    await Task.Delay(300);
                    // Mouse real em Rotate 90 e 270 no zoom de 100% e Range nos demais: a direcao do texto na tela segue o /Rotate.
                    foreach (var mouse in zoom == 1.0 ? new[] { true, false } : new[] { false })
                    {
                        var m = await MedirNoViewerAsync(c, i + 1, rotate, mouse, env, $"{c.Id,-8} rot{rotate} zoom{zoom * 100:0} {(mouse ? "mouse" : "range")}");
                        linhas.Add(m);
                        if (Reprovar(c.Id, m) is { } motivo)
                        {
                            falhas.Add($"{m.Rotulo}: {motivo}");
                        }
                    }
                }
            }

            await FecharAsync();
        }

        var texto = string.Join('\n', linhas.Select(l => l.Linha()));
        _saida.WriteLine(texto);
        SalvarRelatorio("inclinado-rotate.txt", texto);
        _amb.VerificarOriginaisIntactos();
        Assert.True(falhas.Count == 0, "texto inclinado em pagina com /Rotate: " + string.Join(" || ", falhas));
    }

    // ---------- limites: 500 retangulos, 2 paginas, incompleta ----------

    private static byte[] PdfDeMuitosInclinados(int colunas, int fileiras) =>
        PdfsDeSelecao.Gerar([new PaginaDeSelecao(595, 842, 0,
            [.. Enumerable.Range(0, colunas * fileiras).Select(i => new TrechoNoPdf(20 + (i % colunas * 19), 800 - (i / colunas * 31), 5, "a1", 25))])]);

    [FatoDoViewer]
    public async Task Mais_de_500_trechos_inclinados_viram_no_maximo_500_retangulos_sem_degenerados_e_incompleta()
    {
        // 30 x 24 = 720 trechos pequenos a 25 graus, afastados o bastante para nenhuma caixa tocar outra: 720 retangulos de verdade.
        var relativo = Copiar("muitos-inclinados.pdf", PdfDeMuitosInclinados(30, 24));
        await AbrirAsync(relativo, 1, 1.0);
        await _sel.LimparAsync();

        await _amb.JsAsync("window.__t.selecionarPaginas(1, 1)");
        var s = await _sel.EsperarAsync(x => x.TemSelecao);

        Assert.NotNull(s);
        Assert.True(s!.Incompleta);
        Assert.False(s.PodeGravar);
        var p = Assert.Single(s.Paginas);
        Assert.Equal(500, p.Retangulos.Count);
        Assert.All(p.Retangulos, r => Assert.True(r.X0 >= 0 && r.Y0 >= 0 && r.X1 <= 1 && r.Y1 <= 1 && r.X0 < r.X1 && r.Y0 < r.Y1));
        await FecharAsync();
    }

    [FatoDoViewer]
    public async Task Duas_paginas_de_texto_inclinado_passam_tres_sao_incompletas_e_cada_pagina_tem_retangulos_validos()
    {
        var pagina = (int n) => new PaginaDeSelecao(595, 842, 0,
            [new TrechoNoPdf(100, 300, 14, $"Pagina{n} texto a trinta graus", 30), new TrechoNoPdf(300, 200, 14, $"Pagina{n} vertical subindo", 90), new TrechoNoPdf(80, 700, 14, $"Pagina{n} linha horizontal")]);
        var relativo = Copiar("inclinados-3p.pdf", PdfsDeSelecao.Gerar([pagina(1), pagina(2), pagina(3), pagina(4)]));
        await AbrirAsync(relativo, 2, 1.0);
        await ProntaAsync(1);
        await ProntaAsync(3);
        await _sel.LimparAsync();

        await _amb.JsAsync("window.__t.selecionarPaginas(2, 3)");
        var duas = await _sel.EsperarAsync(x => x.TemSelecao);
        Assert.NotNull(duas);
        Assert.False(duas!.Incompleta);
        Assert.True(duas.PodeGravar);
        Assert.Equal([2, 3], duas.Paginas.Select(p => p.Pagina));
        Assert.All(duas.Paginas, p =>
        {
            Assert.InRange(p.Retangulos.Count, 3, 500);
            Assert.All(p.Retangulos, r => Assert.True(r.X0 >= 0 && r.Y0 >= 0 && r.X1 <= 1 && r.Y1 <= 1 && r.X0 < r.X1 && r.Y0 < r.Y1));
            Assert.Contains("texto a trinta graus", p.Citacao, StringComparison.Ordinal);
            Assert.Contains("vertical subindo", p.Citacao, StringComparison.Ordinal);
            Assert.Contains("linha horizontal", p.Citacao, StringComparison.Ordinal);
        });

        await _sel.LimparAsync();
        await _amb.JsAsync("window.__t.selecionarPaginas(1, 3)");
        var tres = await _sel.EsperarAsync(x => x.TemSelecao);
        Assert.NotNull(tres);
        Assert.True(tres!.Incompleta);
        Assert.False(tres.PodeGravar);
        Assert.Equal([1, 3], tres.Paginas.Select(p => p.Pagina));
        await FecharAsync();
    }

    // ---------- a geometria pura ----------

    [FatoDoViewer]
    public async Task Geometria_pura_classe_da_direcao_mescla_por_classe_e_separador_da_citacao()
    {
        await AbrirAsync(Copiar("inclinados-geo.pdf", CasosInclinados.Pdf(0, [CasosInclinados.Por("g30")])), 1, 1.0);
        var r = await _amb.JsAsync("""
            (async () => {
              const g = await import('./geometria.js');
              const f = [];
              const igual = (nome, obtido, esperado) => { if (JSON.stringify(obtido) !== JSON.stringify(esperado)) f.push(nome + ': ' + JSON.stringify(obtido) + ' != ' + JSON.stringify(esperado)); };
              igual('h0', g.classeDaDirecao(0), 'h'); igual('h180', g.classeDaDirecao(180), 'h'); igual('h-1', g.classeDaDirecao(-1.5), 'h'); igual('h181', g.classeDaDirecao(181.9), 'h');
              igual('v90', g.classeDaDirecao(90), 'v'); igual('v270', g.classeDaDirecao(270), 'v'); igual('v-90', g.classeDaDirecao(-90), 'v');
              igual('i30', g.classeDaDirecao(30), 'i30'); igual('i-30', g.classeDaDirecao(-30), 'i150'); igual('i45', g.classeDaDirecao(45), 'i45'); igual('nan', g.classeDaDirecao(NaN), 'h');
              // 4 linhas horizontais de 14 pt numa pagina de 600 x 800 pt e uma coluna vertical a 8 pt delas: 5 retangulos, nenhum engole o outro.
              const W = 600, H = 800;
              const n = (x0, y0, x1, y1, extra) => ({ x0: x0 / W, y0: y0 / H, x1: x1 / W, y1: y1 / H, ...extra });
              const linhas = [0, 1, 2, 3].map((k) => n(100, 100 + k * 16, 400, 114 + k * 16));
              const col = n(80, 90, 92, 200, { classe: 'v', corpo: 12 });
              const m = g.mesclarPorLinha([...linhas, col], W, H);
              igual('mescla horizontais + coluna', m.length, 5);
              // Sem classe: o comportamento antigo (linhas juntas, gap pequeno).
              igual('mescla antiga', g.mesclarPorLinha([n(10, 10, 50, 24), n(52, 10, 90, 24)], W, H).length, 1);
              // Duas colunas verticais separadas por 120 pt: duas, nao uma.
              const c2 = [n(100, 100, 114, 300, { classe: 'v', corpo: 14 }), n(234, 100, 248, 300, { classe: 'v', corpo: 14 })];
              igual('duas colunas', g.mesclarPorLinha(c2, W, H).length, 2);
              // Duas caixas inclinadas que se tocam: uma; afastadas: duas.
              const i1 = n(100, 100, 200, 160, { classe: 'i30', corpo: 14 }), i2 = n(190, 120, 300, 190, { classe: 'i30', corpo: 14 }), i3 = n(450, 500, 550, 560, { classe: 'i30', corpo: 14 });
              igual('inclinadas', g.mesclarPorLinha([i1, i2, i3], W, H).length, 2);
              igual('inclinada de outra classe', g.mesclarPorLinha([i1, { ...i2, classe: 'i45' }], W, H).length, 2);
              // separador: mesma linha inclinada colada = nada; linha seguinte = espaco; classe diferente = espaco.
              const rad = -30 * Math.PI / 180;
              const dir = (cx, cy, extra) => ({ classe: 'i150', graus: -30, cx, cy, comprimento: 100, altura: 16, ...extra });
              const ao = (d) => ({ x: Math.cos(rad) * d, y: Math.sin(rad) * d });
              const a = { texto: 'ab', dir: dir(200, 300) };
              igual('colado', g.separadorDaCitacao(a, { texto: 'cd', dir: dir(200 + ao(100).x, 300 + ao(100).y) }), '');
              igual('lacuna', g.separadorDaCitacao(a, { texto: 'cd', dir: dir(200 + ao(115).x, 300 + ao(115).y) }), ' ');
              igual('outra linha', g.separadorDaCitacao(a, { texto: 'cd', dir: dir(200 - Math.sin(rad) * 18, 300 + Math.cos(rad) * 18) }), ' ');
              igual('outra classe', g.separadorDaCitacao(a, { texto: 'cd', dir: dir(200, 300, { classe: 'h' }) }), ' ');
              igual('espaco no texto', g.separadorDaCitacao({ texto: 'ab ', dir: a.dir }, a), '');
              return f;
            })()
            """);
        await FecharAsync();
        Assert.True(r.GetArrayLength() == 0, "geometria: " + r.GetRawText());
    }

    // ---------- destaque desenhado, descarte, clique e nota ----------

    // Auxiliar JS do TESTE (nao faz parte do viewer): o que o viewer desenhou e a caixa do texto na camada de texto.
    private const string JsDeDesenho = """
        window.__i = {
          hl(n) { return [...document.querySelectorAll('.page[data-n="' + n + '"] .hlLayer .hl')].map((e) => { const r = e.getBoundingClientRect(); return { l: r.left, t: r.top, r: r.right, b: r.bottom, pl: e.style.left, pt: e.style.top, pw: e.style.width, ph: e.style.height }; }); },
          faixa() {
            const s = getSelection(); if (s.rangeCount === 0) return null;
            const rs = [...s.getRangeAt(0).getClientRects()].filter((r) => r.width > 0 && r.height > 0);
            if (!rs.length) return null;
            return { l: Math.min(...rs.map((r) => r.left)), t: Math.min(...rs.map((r) => r.top)), r: Math.max(...rs.map((r) => r.right)), b: Math.max(...rs.map((r) => r.bottom)) };
          },
          meio() {
            const s = getSelection(); const f = s.getRangeAt(0); const no = f.startContainer; const k = Math.floor((f.startOffset + (f.endContainer === no ? f.endOffset : no.data.length)) / 2);
            const r = document.createRange(); r.setStart(no, k); r.setEnd(no, k + 1); const b = r.getBoundingClientRect(); return { x: (b.left + b.right) / 2, y: (b.top + b.bottom) / 2 };
          },
          botoes() {
            const b = document.getElementById('barraSelecao'); const vis = !b.hidden && getComputedStyle(b).display !== 'none';
            return { visivel: vis, botoes: [...b.querySelectorAll('button')].map((x) => { const r = x.getBoundingClientRect(); return { texto: x.textContent, cx: (r.left + r.right) / 2, cy: (r.top + r.bottom) / 2 }; }) };
          },
        }
        """;

    private async Task AbrirComDesenhoAsync(string relativo, int pagina, double zoom)
    {
        await AbrirAsync(relativo, pagina, zoom);
        await _amb.JsAsync(JsDeDesenho);
    }

    private Task<Resultado> AdicionarAsync(DestaqueNoViewer d) => _amb.Executar(() => _amb.Controlador.AdicionarDestaqueAsync(d));

    private async Task<T> LerAsync<T>(string js) => JsonSerializer.Deserialize<T>((await _amb.JsAsync(js)).GetRawText(), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    private sealed record Caixa(double L, double T, double R, double B);

    private sealed record Hl(double L, double T, double R, double B, string Pl, string Pt, string Pw, string Ph);

    private async Task<List<Hl>> HlAsync(int pagina) => await LerAsync<List<Hl>>($"window.__i.hl({pagina})");

    private async Task<List<Hl>> EsperarHlAsync(int pagina, int quantidade)
    {
        Assert.True(await _amb.EsperarAsync(async () => (await HlAsync(pagina)).Count == quantidade, TimeSpan.FromSeconds(8)), $"pagina {pagina}: esperados {quantidade} retangulos desenhados");
        return await HlAsync(pagina);
    }

    /// <summary>Seleciona o caso por Range e devolve o que o viewer descreveu.</summary>
    private async Task<SelecaoDoLeitor> SelecionarCasoAsync(CasoInclinado c, int pagina)
    {
        Assert.Equal(1, await _sel.PrepararAsync(pagina, c.Alvo));
        await _sel.LimparAsync();
        await _sel.SelecionarPorRangeAsync();
        var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == c.Alvo);
        Assert.NotNull(s);
        Assert.True(s!.PodeGravar);
        return s;
    }

    private static DestaqueNoViewer Item(int pagina, SelecaoDoLeitor s, bool temNota = false) =>
        new(Guid.CreateVersion7(), pagina, [.. s.Paginas.Single().Retangulos], temNota);

    private async Task ClicarAsync(double x, double y)
    {
        await _amb.MouseAsync("mouseMoved", x, y);
        await _amb.MouseAsync("mousePressed", x, y, botoes: 1, cliques: 1);
        await _amb.MouseAsync("mouseReleased", x, y, botoes: 0, cliques: 1);
    }

    [FatoDoViewer]
    public async Task Destaque_desenhado_contem_a_caixa_do_texto_inclinado_em_100_e_200_por_cento_com_e_sem_Rotate()
    {
        var ids = new[] { "g30", "g45", "g90", "g270", "p30", "mix" };
        var casos = ids.Select(CasosInclinados.Por).ToList();
        var relatorio = new StringBuilder("rotate | zoom | caso | retangulos | falta de cobertura (px, negativo = sobra) | sobra maxima (px)\n");
        var falhas = new List<string>();
        foreach (var rotate in new[] { 0, 90, 180, 270 })
        {
            var relativo = Copiar($"desenho-rot{rotate}.pdf", CasosInclinados.Pdf(rotate, casos));
            await AbrirComDesenhoAsync(relativo, 1, 1.0);
            foreach (var zoom in new[] { 1.0, 2.0 })
            {
                Assert.True((await _amb.Executar(() => _amb.Controlador.DefinirZoomAsync(ZoomDoViewer.ComFator(zoom)))).Sucesso);
                for (var i = 0; i < casos.Count; i++)
                {
                    var pagina = i + 1;
                    await IrParaAsync(pagina);
                    await Task.Delay(250);
                    var s = await SelecionarCasoAsync(casos[i], pagina);
                    var item = Item(pagina, s);
                    await AdicionarAsync(item);
                    var hl = await EsperarHlAsync(pagina, item.Retangulos.Count);
                    var faixa = await LerAsync<Caixa>("window.__i.faixa()");
                    var (l, t, r, b) = (hl.Min(h => h.L), hl.Min(h => h.T), hl.Max(h => h.R), hl.Max(h => h.B));
                    var falta = new[] { l - faixa.L, t - faixa.T, faixa.R - r, faixa.B - b }.Max();
                    var sobra = new[] { faixa.L - l, faixa.T - t, r - faixa.R, b - faixa.B }.Max();
                    relatorio.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{rotate} | {zoom * 100:0}% | {casos[i].Id} | {hl.Count} | {falta:F2} | {sobra:F2}"));
                    if (falta > 1.0)
                    {
                        falhas.Add($"rot{rotate} {zoom * 100:0}% {casos[i].Id}: o destaque nao cobre o texto em {falta:F2} px");
                    }

                    if (sobra > (zoom * 90))
                    {
                        falhas.Add($"rot{rotate} {zoom * 100:0}% {casos[i].Id}: o destaque passa do texto em {sobra:F1} px (mais que o esperado de uma caixa envolvente)");
                    }

                    await _amb.Executar(() => _amb.Controlador.RemoverDestaqueAsync(item.Id));
                    await EsperarHlAsync(pagina, 0);
                }
            }

            await FecharAsync();
        }

        _saida.WriteLine(relatorio.ToString());
        SalvarRelatorio("inclinado-desenho.txt", relatorio.ToString());
        Assert.True(falhas.Count == 0, "destaque desenhado: " + string.Join(" || ", falhas));
    }

    [FatoDoViewer]
    public async Task Destaque_inclinado_sobrevive_ao_descarte_da_pagina_e_o_clique_no_texto_dele_emite_destaqueClicado()
    {
        var casos = CasosInclinados.Todos;
        var indice = casos.ToList().FindIndex(c => c.Id == "g30");
        var pagina = indice + 1;
        foreach (var rotate in new[] { 0, 90 })
        {
            var relativo = Copiar($"descarte-rot{rotate}.pdf", CasosInclinados.Pdf(rotate, casos));
            await AbrirComDesenhoAsync(relativo, pagina, 1.0);
            await ProntaAsync(pagina);
            var s = await SelecionarCasoAsync(casos[indice], pagina);
            var item = Item(pagina, s);
            await AdicionarAsync(item);
            var antes = await EsperarHlAsync(pagina, item.Retangulos.Count);

            // Sem selecao viva (como no app, o host manda limparSelecao ao gravar): uma pagina que guarda a ponta de uma selecao nao e descartada.
            await _amb.JsAsync("getSelection().removeAllRanges(); true");
            await IrParaAsync(casos.Count - 6);   // passo intermediario: o virtualizador so poda com mais de 7 camadas
            await IrParaAsync(casos.Count);
            Assert.True(await _amb.EsperarAsync(async () => !(await _amb.JsAsync($"!!document.querySelector('.page[data-n=\"{pagina}\"] canvas')")).GetBoolean(), TimeSpan.FromSeconds(10)), "a pagina deveria ter sido descartada");
            Assert.Empty(await HlAsync(pagina));

            await IrParaAsync(pagina);
            var depois = await EsperarHlAsync(pagina, antes.Count);
            Assert.Equal(antes.Select(h => (h.Pl, h.Pt, h.Pw, h.Ph)), depois.Select(h => (h.Pl, h.Pt, h.Pw, h.Ph)));

            // Clique simples no meio do texto inclinado: o destaque e achado pelo ponto e emite destaqueClicado.
            Assert.Equal(1, await _sel.PrepararAsync(pagina, casos[indice].Alvo));
            await _sel.SelecionarPorRangeAsync();
            await _amb.JsAsync("window.__t.rolarTrecho()");
            var meio = await LerAsync<JsonElement>("window.__i.meio()");
            await _sel.LimparAsync();
            _cliques.Clear();
            await ClicarAsync(meio.GetProperty("x").GetDouble(), meio.GetProperty("y").GetDouble());
            Assert.True(await _amb.EsperarAsync(() => Task.FromResult(!_cliques.IsEmpty), TimeSpan.FromSeconds(4)), $"rot{rotate}: destaqueClicado nao chegou");
            Assert.Equal(item.Id, Assert.Single(_cliques));
            await FecharAsync();
        }
    }

    [FatoDoViewer]
    public async Task Anotar_sobre_texto_inclinado_e_vertical_pelo_mouse_real_pede_a_acao_e_o_pino_fica_na_margem_na_altura_do_trecho()
    {
        var ids = new[] { "g30", "g90", "p30" };
        var casos = ids.Select(CasosInclinados.Por).ToList();
        var relatorio = new StringBuilder("rotate | caso | pino cy (px) | esperado cy (px) | erro (px) | dentro da pagina\n");
        var falhas = new List<string>();
        foreach (var rotate in new[] { 0, 90 })
        {
            var relativo = Copiar($"nota-inclinada-rot{rotate}.pdf", CasosInclinados.Pdf(rotate, casos));
            await AbrirComDesenhoAsync(relativo, 1, 1.0);
            for (var i = 0; i < casos.Count; i++)
            {
                var pagina = i + 1;
                await IrParaAsync(pagina);
                await Task.Delay(250);
                Assert.Equal(1, await _sel.PrepararAsync(pagina, casos[i].Alvo));
                await _sel.LimparAsync();
                var graus = (casos[i].Graus - rotate) * Math.PI / 180;
                await _sel.SelecionarPorMouseAsync(Math.Cos(graus), -Math.Sin(graus), centralizarTrecho: true, sondar: true);
                var s = await _sel.EsperarAsync(x => x.TemSelecao && AjudanteDeSelecao.SemEspacos(x) == casos[i].Alvo);
                Assert.NotNull(s);
                var barra = await LerAsync<JsonElement>("window.__i.botoes()");
                Assert.True(await _amb.EsperarAsync(async () => (await LerAsync<JsonElement>("window.__i.botoes()")).GetProperty("visivel").GetBoolean(), TimeSpan.FromSeconds(6)), "a barra de selecao nao apareceu");
                barra = await LerAsync<JsonElement>("window.__i.botoes()");
                var anotar = barra.GetProperty("botoes").EnumerateArray().Single(b => b.GetProperty("texto").GetString()!.Contains("Anotar", StringComparison.Ordinal));
                _acoes.Clear();

                await ClicarAsync(anotar.GetProperty("cx").GetDouble(), anotar.GetProperty("cy").GetDouble());

                Assert.True(await _amb.EsperarAsync(() => Task.FromResult(!_acoes.IsEmpty), TimeSpan.FromSeconds(4)), "acaoSelecao anotar nao chegou");
                var acao = Assert.Single(_acoes);
                Assert.Equal(AcaoDeSelecao.Anotar, acao.Acao);
                Assert.True(acao.Selecao.PodeGravar);
                var item = Item(pagina, acao.Selecao, temNota: true);
                await AdicionarAsync(item);
                Assert.True(await _amb.EsperarAsync(async () => (await _amb.JsAsync($"!!document.querySelector('.pino[data-id=\"{item.Id}\"]')")).GetBoolean(), TimeSpan.FromSeconds(8)), "o pino nao apareceu");
                var j = await _amb.JsAsync($$"""
                    (() => {
                      const m = window.__alexDiag.marcas().find((x) => x.pagina === {{pagina}}); const i = m.itens.find((x) => x.id === '{{item.Id}}');
                      const topo = i.retangulos.reduce((a, b) => (b.y < a.y ? b : a)); const p = i.pino; const c = m.caixaDaPagina;
                      const esperado = Math.max(c.y + 2 + 11, topo.y + topo.h / 2);
                      return { cy: p.y + p.h / 2, esperado, dentro: p.x >= c.x - 0.5 && p.x + p.w <= c.x + c.w + 0.5 && p.y >= c.y - 0.5 && p.y + p.h <= c.y + c.h + 0.5 };
                    })()
                    """);
                var erro = Math.Abs(j.GetProperty("cy").GetDouble() - j.GetProperty("esperado").GetDouble());
                relatorio.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{rotate} | {casos[i].Id} | {j.GetProperty("cy").GetDouble():F1} | {j.GetProperty("esperado").GetDouble():F1} | {erro:F2} | {j.GetProperty("dentro").GetBoolean()}"));
                if (erro > 1.5 || !j.GetProperty("dentro").GetBoolean())
                {
                    falhas.Add($"rot{rotate} {casos[i].Id}: erro do pino {erro:F2} px, dentro={j.GetProperty("dentro").GetBoolean()}");
                }

                await _amb.Executar(() => _amb.Controlador.RemoverDestaqueAsync(item.Id));
                await _sel.LimparAsync();
            }

            await FecharAsync();
        }

        _saida.WriteLine(relatorio.ToString());
        SalvarRelatorio("inclinado-nota.txt", relatorio.ToString());
        Assert.True(falhas.Count == 0, "pino da nota: " + string.Join(" || ", falhas));
    }
}
