using System.Globalization;
using System.Text.Json;
using Alexandria.Desktop.Viewer;
using Alexandria.Desktop.Viewer.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Uma linha esperada pelo oraculo (PdfPig), em pontos do PDF, y para cima.</summary>
internal sealed record LinhaEsperada(double X0, double X1, double Base, double Fonte, double Topo, double Fundo)
{
    public double CentroY => (Topo + Fundo) / 2;
}

/// <summary>O que o teste quer selecionar: o texto (sem espacos), as linhas esperadas e uma descricao curta.</summary>
internal sealed record AlvoDeSelecao(string Texto, IReadOnlyList<LinhaEsperada> Linhas, string Descricao);

/// <summary>
/// Como o teste cria a selecao e le o resultado, usando so o que um usuario faria: um Range pelo DOM (o mesmo que o navegador cria ao
/// selecionar) ou o mouse real (Input.dispatchMouseEvent com arrastar). O que o viewer entendeu chega pelo evento do host.
/// </summary>
internal sealed class AjudanteDeSelecao(AmbienteDoViewer amb)
{
    // Auxiliar JS do TESTE (injetado pelo CDP, nao faz parte do viewer): acha um texto (sem espacos) na camada de texto de uma pagina.
    private const string Js = """
        window.__t = (() => {
          let faixa = null;
          const mapa = (n) => {
            const camada = document.querySelector('.page[data-n="' + n + '"] .textLayer');
            if (!camada) return null;
            const w = document.createTreeWalker(camada, NodeFilter.SHOW_TEXT);
            let s = ''; const idx = [];
            for (let no = w.nextNode(); no; no = w.nextNode())
              for (let k = 0; k < no.data.length; k++) if (!/\s/.test(no.data[k])) { s += no.data[k]; idx.push([no, k]); }
            return { s, idx };
          };
          const um = (no, k) => { const r = document.createRange(); r.setStart(no, k); r.setEnd(no, k + 1); const c = r.getBoundingClientRect(); return { l: c.left, t: c.top, r: c.right, b: c.bottom }; };
          return {
            preparar(n, alvo) {
              const m = mapa(n); if (!m) return -1;
              let cont = 0, pos = -1, i = -1;
              while ((i = m.s.indexOf(alvo, i + 1)) >= 0) { cont++; pos = i; }
              if (cont !== 1) { faixa = null; return cont; }
              const a = m.idx[pos], b = m.idx[pos + alvo.length - 1];
              faixa = document.createRange(); faixa.setStart(a[0], a[1]); faixa.setEnd(b[0], b[1] + 1);
              return 1;
            },
            aplicar() { const s = getSelection(); s.removeAllRanges(); s.addRange(faixa); return true; },
            limpar() { getSelection().removeAllRanges(); return true; },
            async rolar() {
              faixa.startContainer.parentElement.scrollIntoView({ block: 'center', inline: 'nearest' });
              await new Promise((ok) => requestAnimationFrame(() => requestAnimationFrame(ok)));
              return true;
            },
            // Centraliza o trecho INTEIRO (nao so o primeiro caractere) na area de leitura: um trecho inclinado ou vertical e alto e o fim cairia fora da tela.
            async rolarTrecho() {
              const c = document.getElementById('leitor'); const cr = c.getBoundingClientRect(); const r = faixa.getBoundingClientRect();
              c.scrollTop += (r.top + r.bottom) / 2 - (cr.top + cr.bottom) / 2; c.scrollLeft += (r.left + r.right) / 2 - (cr.left + cr.right) / 2;
              await new Promise((ok) => requestAnimationFrame(() => requestAnimationFrame(ok)));
              return true;
            },
            // Onde um usuario poderia apertar (inicio) e soltar (fim) para o Chromium resolver o caractere certo: varre a linha de base e escolhe o meio do
            // trecho em que o caret cai no deslocamento esperado e dentro do span. O Chromium resolve cliques em texto GIRADO com ate meio caractere de vies.
            sondar(dx, dy) {
              const no0 = faixa.startContainer, k0 = faixa.startOffset, no1 = faixa.endContainer, k1 = faixa.endOffset - 1;
              const dist = (a, b) => Math.hypot((a.l + a.r) / 2 - (b.l + b.r) / 2, (a.t + a.b) / 2 - (b.t + b.b) / 2);
              const c0 = um(no0, k0), c1 = um(no1, k1);
              const adv0 = k0 + 1 < no0.data.length ? dist(c0, um(no0, k0 + 1)) : Math.min(c0.r - c0.l, c0.b - c0.t);
              const adv1 = k1 >= 1 ? dist(c1, um(no1, k1 - 1)) : Math.min(c1.r - c1.l, c1.b - c1.t);
              const mediana = (no, esperado, c, adv) => {
                const boas = [];
                for (let t = -0.7; t <= 0.7001; t += 0.05) {
                  const x = (c.l + c.r) / 2 + dx * adv * t, y = (c.t + c.b) / 2 + dy * adv * t;
                  const q = document.caretRangeFromPoint(x, y);
                  if (q && q.startContainer === no && q.startOffset === esperado && document.elementFromPoint(x, y) === no.parentElement) boas.push({ x, y });
                }
                return boas.length ? boas[Math.floor(boas.length / 2)] : null;
              };
              return { inicio: mediana(no0, k0, c0, adv0), fim: mediana(no1, k1 + 1, c1, adv1) };
            },
            cabeNaTela() { const r = faixa.getBoundingClientRect(); const c = document.getElementById('leitor').getBoundingClientRect(); return r.height < c.height * 0.92 && r.width < c.width * 0.92; },
            pontas() {
              const dist = (a, b) => Math.hypot((a.l + a.r) / 2 - (b.l + b.r) / 2, (a.t + a.b) / 2 - (b.t + b.b) / 2);
              const no0 = faixa.startContainer, k0 = faixa.startOffset, no1 = faixa.endContainer, k1 = faixa.endOffset - 1;
              // avanco = distancia entre os centros de dois caracteres vizinhos (0 se o trecho de um no so tem 1 caractere): o tamanho do alvo de um clique em texto inclinado.
              return {
                primeiro: um(no0, k0), ultimo: um(no1, k1),
                avancoInicio: k0 + 1 < no0.data.length ? dist(um(no0, k0), um(no0, k0 + 1)) : 0,
                avancoFim: k1 >= 1 ? dist(um(no1, k1), um(no1, k1 - 1)) : 0,
              };
            },
            primeiroNo(n) { const w = document.createTreeWalker(document.querySelector('.page[data-n="' + n + '"] .textLayer'), NodeFilter.SHOW_TEXT); return w.nextNode() ? true : false; },
            selecionarPaginas(de, ate) {
              const nos = (n) => { const w = document.createTreeWalker(document.querySelector('.page[data-n="' + n + '"] .textLayer'), NodeFilter.SHOW_TEXT); const l = []; for (let x = w.nextNode(); x; x = w.nextNode()) l.push(x); return l; };
              const a = nos(de), b = nos(ate);
              getSelection().setBaseAndExtent(a[0], 0, b[b.length - 1], b[b.length - 1].data.length);
              return true;
            },
          };
        })()
        """;

    public async Task InstalarAsync() => await amb.JsAsync(Js);

    /// <summary>Quantas vezes o texto (sem espacos) aparece na camada de texto da pagina; -1 sem camada. Com exatamente 1, deixa a faixa pronta.</summary>
    public async Task<int> PrepararAsync(int pagina, string texto) =>
        (await amb.JsAsync($"window.__t.preparar({pagina}, {JsonSerializer.Serialize(texto)})")).GetInt32();

    /// <summary>O trecho preparado cabe na area de leitura (so entao um arraste de mouse real alcanca as duas pontas sem rolagem automatica).</summary>
    public async Task<bool> CabeNaTelaAsync() => (await amb.JsAsync("window.__t.cabeNaTela()")).GetBoolean();

    public async Task LimparAsync()
    {
        await amb.JsAsync("window.__t.limpar()");
        await Task.Delay(350);   // o debounce do viewer (100 ms) e o evento de "sem selecao" assentam
        amb.LimparFilas();
    }

    public async Task SelecionarPorRangeAsync()
    {
        amb.LimparFilas();
        await amb.JsAsync("window.__t.aplicar()");
    }

    /// <summary>Seleciona arrastando o mouse real do inicio ao fim da faixa preparada. <paramref name="graus"/> = direcao do texto na tela (/Rotate + rotacao do usuario).</summary>
    public Task SelecionarPorMouseAsync(int graus)
    {
        var (dx, dy) = ((graus % 360 + 360) % 360) switch { 0 => (1.0, 0.0), 90 => (0.0, 1.0), 180 => (-1.0, 0.0), _ => (0.0, -1.0) };
        return SelecionarPorMouseAsync(dx, dy);
    }

    /// <summary>
    /// Idem, com a direcao do texto na tela como vetor unitario (x para a direita, y para baixo): serve a texto inclinado (E4-5).
    /// O ponto de apertar e o de soltar ficam um quarto do tamanho do caractere antes/depois do centro do primeiro/ultimo caractere.
    /// </summary>
    public async Task SelecionarPorMouseAsync(double dx, double dy, bool centralizarTrecho = false, double recuo = 0.25, bool sondar = false)
    {
        // O arraste sintetico as vezes nao ancora a selecao (layout ainda assentando apos a rolagem, mouse apertado antes do alvo estar sob o ponteiro).
        // Falha de GESTO (nenhuma selecao no DOM e nenhum evento): repete o gesto 1 vez. Selecao NO DOM sem evento do viewer e falha do PRODUTO e nao e repetida.
        for (var tentativa = 1; ; tentativa++)
        {
            var diag = await GestoAsync(dx, dy, centralizarTrecho, recuo, sondar);
            if (await amb.EsperarAsync(() => Task.FromResult(amb.Selecoes.Any(x => x.TemSelecao)), TimeSpan.FromSeconds(1.5)))
            {
                if (tentativa > 1)
                {
                    Registrar($"gesto repetido com sucesso na tentativa {tentativa}; 1a: {diag}");
                }

                return;
            }

            var estado = await amb.JsAsync("(() => { const s = getSelection(); return { colapsada: s.isCollapsed, texto: s.toString().length }; })()");
            var noDom = !estado.GetProperty("colapsada").GetBoolean();
            if (noDom)
            {
                throw new InvalidOperationException($"o DOM tem selecao ({estado.GetProperty("texto").GetInt32()} caracteres) mas o viewer nao emitiu selecaoMudou: {diag}");
            }

            var muts = (await amb.JsAsync("window.__muts")).GetInt32();
            var evs = string.Join(",", amb.Selecoes.Select(x => x.TemSelecao ? "S" : "n"));
            Registrar($"gesto sem selecao (tentativa {tentativa}): {diag} mutacoes_no_leitor={muts} eventos=[{evs}]");
            if (tentativa >= 2)
            {
                return;   // o chamador reprova com a mensagem dele (citacao vazia)
            }

            await amb.JsAsync("window.__t.limpar()");
            await Task.Delay(350);
            amb.LimparFilas();
        }
    }

    private static void Registrar(string linha)
    {
        var pasta = Environment.GetEnvironmentVariable("ALEXANDRIA_RESULTADOS_VIEWER");
        if (!string.IsNullOrWhiteSpace(pasta))
        {
            Directory.CreateDirectory(pasta);
            File.AppendAllText(Path.Combine(pasta, "mouse-repeticoes.txt"), DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + linha + Environment.NewLine);
        }
    }

    /// <summary>Um gesto de arraste. Devolve um resumo do estado (para diagnostico).</summary>
    private async Task<string> GestoAsync(double dx, double dy, bool centralizarTrecho, double recuo, bool sondar)
    {
        await amb.JsAsync("(() => { if (!window.__muts_obs) { window.__muts = 0; window.__muts_obs = new MutationObserver((m) => { window.__muts += m.length; }); window.__muts_obs.observe(document.getElementById('leitor'), { childList: true, subtree: true }); } window.__muts = 0; return true; })()");
        await amb.JsAsync(centralizarTrecho ? "window.__t.rolarTrecho()" : "window.__t.rolar()");
        // Espera o layout assentar: as duas medidas seguidas (com 50 ms entre elas) precisam coincidir.
        var pontas = await amb.JsAsync("window.__t.pontas()");
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(50);
            var outra = await amb.JsAsync("window.__t.pontas()");
            var igual = outra.GetRawText() == pontas.GetRawText();
            pontas = outra;
            if (igual)
            {
                break;
            }
        }

        (double X, double Y, double Ao) Ponto(JsonElement r, int sinal, double avanco)
        {
            var l = r.GetProperty("l").GetDouble();
            var t = r.GetProperty("t").GetDouble();
            var rr = r.GetProperty("r").GetDouble();
            var b = r.GetProperty("b").GetDouble();
            // Tamanho do caractere ao longo da direcao do texto: a caixa do DOM de um caractere inclinado e a do envolvente, entao o menor lado.
            var alinhado = Math.Abs(dx) > 0.99 || Math.Abs(dy) > 0.99;
            var ao = Math.Abs(dx) > 0.99 ? rr - l : Math.Abs(dy) > 0.99 ? b - t : Math.Min(rr - l, b - t);
            // Texto inclinado: o alvo do clique e o AVANCO do caractere (a caixa do DOM de um caractere girado e bem maior que ele); um quarto de
            // avanco (`recuo`) para fora do centro cai dentro do caractere. Fora do texto o Chromium resolve o clique pelo layout SEM a rotacao (medido no E4-5).
            if (!alinhado && avanco > 0)
            {
                ao = avanco;
            }

            // Caractere de um trecho de 1 caractere so (letras empilhadas, um span cada): o centro cai na fronteira do caractere; vai um pouco mais para dentro.
            if (avanco == 0 && !alinhado)
            {
                return ((l + rr) / 2 + (sinal * dx * ao * 0.4), (t + b) / 2 + (sinal * dy * ao * 0.4), ao);
            }

            return ((l + rr) / 2 + (sinal * dx * ao * recuo), (t + b) / 2 + (sinal * dy * ao * recuo), ao);
        }

        var inicio = Ponto(pontas.GetProperty("primeiro"), -1, pontas.GetProperty("avancoInicio").GetDouble());
        var fim = Ponto(pontas.GetProperty("ultimo"), +1, pontas.GetProperty("avancoFim").GetDouble());
        if (sondar)
        {
            var sonda = await amb.JsAsync(string.Create(CultureInfo.InvariantCulture, $"window.__t.sondar({dx}, {dy})"));
            if (sonda.GetProperty("inicio").ValueKind == JsonValueKind.Object)
            {
                inicio = (sonda.GetProperty("inicio").GetProperty("x").GetDouble(), sonda.GetProperty("inicio").GetProperty("y").GetDouble(), inicio.Ao);
            }

            if (sonda.GetProperty("fim").ValueKind == JsonValueKind.Object)
            {
                fim = (sonda.GetProperty("fim").GetProperty("x").GetDouble(), sonda.GetProperty("fim").GetProperty("y").GetDouble(), fim.Ao);
            }
        }

        var sobInicio = (await amb.JsAsync(string.Create(CultureInfo.InvariantCulture, $"(() => {{ const e = document.elementFromPoint({inicio.X}, {inicio.Y}); return (document.hasFocus() ? 'foco ' : 'SEM-foco ') + (e ? e.tagName + '.' + (e.className || '') + (e.closest('.textLayer') ? '@textLayer' : '') : 'nada'); }})()"))).GetString();
        amb.LimparFilas();
        await amb.MouseAsync("mouseMoved", inicio.X, inicio.Y);
        await amb.MouseAsync("mousePressed", inicio.X, inicio.Y, botoes: 1, cliques: 1);
        // Como a mao: um primeiro movimento curto com o botao apertado antes do arraste (o Chromium so ancora a selecao nele; sob carga o
        // arraste "seco" as vezes nao comecava e nenhuma selecao chegava, observado na suite inteira).
        await amb.MouseAsync("mouseMoved", inicio.X + (dx * 2), inicio.Y + (dy * 2), botoes: 1);
        await Task.Delay(40);
        // Em texto inclinado a mao faz muitos movimentos pequenos (60 Hz); alguns movimentos rapidos demais deixavam o fim da selecao para tras.
        var passos = Math.Abs(dx) > 0.99 || Math.Abs(dy) > 0.99 ? 4 : 24;
        for (var i = 1; i <= passos; i++)
        {
            await amb.MouseAsync("mouseMoved", inicio.X + ((fim.X - inicio.X) * i / passos), inicio.Y + ((fim.Y - inicio.Y) * i / passos), botoes: 1);
            if (passos > 4)
            {
                await Task.Delay(16);
            }
        }

        await amb.MouseAsync("mouseMoved", fim.X, fim.Y, botoes: 1);
        if (passos > 4)
        {
            await Task.Delay(60);
        }

        await amb.MouseAsync("mouseReleased", fim.X, fim.Y, botoes: 0, cliques: 1);
        return string.Create(CultureInfo.InvariantCulture, $"inicio=({inicio.X:F1},{inicio.Y:F1}) fim=({fim.X:F1},{fim.Y:F1}) sob_inicio={sobInicio}");
    }

    /// <summary>Espera o primeiro evento de selecao que cumpre o predicado (o viewer pode mandar intermediarios).</summary>
    public async Task<SelecaoDoLeitor?> EsperarAsync(Func<SelecaoDoLeitor, bool> predicado, TimeSpan? limite = null)
    {
        SelecaoDoLeitor? achada = null;
        await amb.EsperarAsync(() =>
        {
            achada = amb.Selecoes.FirstOrDefault(predicado);
            return Task.FromResult(achada is not null);
        }, limite ?? TimeSpan.FromSeconds(4));
        return achada;
    }

    public static string SemEspacos(SelecaoDoLeitor s) => OraculoDePdf.SemEspacos(string.Concat(s.Paginas.Select(p => p.Citacao)));

    public static string F(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);
}
