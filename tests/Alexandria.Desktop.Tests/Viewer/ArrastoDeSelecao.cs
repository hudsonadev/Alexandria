using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Alexandria.Desktop.Viewer.Protocolo;

namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>Onde o mouse deve apertar ou soltar: posicao em pixels CSS do viewer e o texto da linha (para o oraculo das pontas).</summary>
internal sealed record PontoDeTexto(double X, double Y, string Texto);

/// <summary>O que um arraste deixou para conferir: instantes, pontas e o que o host recebeu.</summary>
internal sealed record ResultadoDoArrasto(PontoDeTexto Inicio, PontoDeTexto Fim, long TicksDoSoltar, int PassosDeRoda);

/// <summary>
/// Seleciona como uma pessoa: aperta o botao do mouse no INICIO da linha mais baixa de uma pagina, arrasta (rolando a roda com o botao
/// apertado, se a pagina de destino ainda nao esta a vista) e solta no FIM da linha mais alta da pagina de destino. Tudo por
/// Input.dispatchMouseEvent (CDP), nunca por Range do DOM. O auxiliar JS e do TESTE (injetado pelo CDP; nao faz parte do viewer).
/// </summary>
internal sealed class ArrastoDeSelecao(AmbienteDoViewer amb)
{
    private const string Js = """
        window.__g = (() => {
          const spans = (n) => {
            const c = document.querySelector('.page[data-n="' + n + '"] .textLayer'); if (!c) return null;
            const out = []; const w = document.createTreeWalker(c, NodeFilter.SHOW_TEXT);
            for (let x = w.nextNode(); x; x = w.nextNode()) {
              const t = x.data; if (t.replace(/\s/g, '').length < 6) continue;
              const r = document.createRange(); r.selectNodeContents(x); const b = r.getBoundingClientRect();
              if (b.width < 40 || b.height < 2) continue;
              out.push({ l: b.left, t: b.top, r: b.right, b: b.bottom, txt: t });
            }
            return out;
          };
          const ponto = (n, linha, borda) => {
            const s = spans(n); if (!s || !s.length) return null;
            const e = /^baixo[23]$/.test(linha) ? [...s].sort((a, b) => b.b - a.b)[Math.min(+linha.slice(5) - 1, s.length - 1)] : linha === 'baixo' ? s.reduce((a, b) => (b.b > a.b ? b : a)) : s.reduce((a, b) => (b.t < a.t ? b : a));
            const cw = (e.r - e.l) / e.txt.length;
            return { x: borda === 'inicio' ? e.l + 0.3 * cw : e.r - 0.3 * cw, y: (e.t + e.b) / 2, txt: e.txt };
          };
          return {
            ponto,
            posicionar(n, deBaixoPx) { const r = document.getElementById('leitor'); const d = document.querySelector('.page[data-n="' + n + '"]'); r.scrollTop = d.offsetTop + d.offsetHeight - deBaixoPx; return r.scrollTop; },
            noTopo(n, folga) { const r = document.getElementById('leitor'); const d = document.querySelector('.page[data-n="' + n + '"]'); r.scrollTop = d.offsetTop - folga; return r.scrollTop; },
            visivel(n) { const p = ponto(n, 'alto', 'fim'); return !!p && p.y > 40 && p.y < innerHeight - 40; },
            camada(n) { return !!document.querySelector('.page[data-n="' + n + '"] .textLayer'); },
            paginasTocadas() {
              const s = getSelection(); if (s.rangeCount === 0 || s.isCollapsed) return [];
              const f = s.getRangeAt(0); const out = [];
              for (const d of document.querySelectorAll('.page')) {
                const c = d.querySelector('.textLayer'); if (!c) continue;
                const w = document.createTreeWalker(c, NodeFilter.SHOW_TEXT); let toca = false;
                for (let x = w.nextNode(); x && !toca; x = w.nextNode()) {
                  if (!f.intersectsNode(x)) continue;
                  const ini = x === f.startContainer ? f.startOffset : 0, fim = x === f.endContainer ? f.endOffset : x.data.length;
                  if (fim > ini && x.data.slice(ini, fim).trim().length > 0) toca = true;
                }
                if (toca) out.push(+d.dataset.n);
              }
              return out;
            },
          };
        })()
        """;

    public async Task InstalarAsync() => await amb.JsAsync(Js);

    private static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    public async Task<PontoDeTexto?> PontoAsync(int pagina, string linha, string borda)
    {
        var r = await amb.JsAsync($"window.__g.ponto({pagina}, '{linha}', '{borda}')");
        return r.ValueKind == JsonValueKind.Null || r.ValueKind == JsonValueKind.Undefined
            ? null
            : new PontoDeTexto(r.GetProperty("x").GetDouble(), r.GetProperty("y").GetDouble(), r.GetProperty("txt").GetString() ?? string.Empty);
    }

    public async Task<bool> CamadaProntaAsync(int pagina) =>
        (await amb.JsAsync($"document.querySelector('.page[data-n=\"{pagina}\"]')?.dataset.pronta === '1'")).GetBoolean();

    public async Task EsperarProntaAsync(int pagina, int segundos = 20) =>
        Assert.True(await amb.EsperarAsync(() => CamadaProntaAsync(pagina), TimeSpan.FromSeconds(segundos)), "pagina " + pagina + " nao ficou pronta");

    /// <summary>Rola ate a base da pagina <paramref name="pagina"/> ficar a <paramref name="deBaixoPx"/> do topo da janela e espera a camada de texto dela.</summary>
    public async Task MostrarBaseAsync(int pagina, double deBaixoPx)
    {
        await amb.JsAsync($"window.__g.posicionar({pagina}, {N(deBaixoPx)})");
        await EsperarProntaAsync(pagina);
        // Refina pela ULTIMA LINHA DE TEXTO (a base da pagina pode ser margem em branco): a linha fica a deBaixoPx do topo da janela.
        await amb.JsAsync($"(() => {{ const p = window.__g.ponto({pagina}, 'baixo', 'inicio'); if (p) document.getElementById('leitor').scrollTop += p.y - {N(deBaixoPx)}; return true; }})()");
        await Task.Delay(250);
    }

    public async Task MostrarTopoAsync(int pagina, double folgaPx = 60)
    {
        await amb.JsAsync($"window.__g.noTopo({pagina}, {N(folgaPx)})");
        await EsperarProntaAsync(pagina);
        await Task.Delay(120);
    }

    private enum EstadoDoDestino
    {
        Longe,
        Renderizando,
        PodeSoltar,
    }

    /// <summary>A pagina de destino ja tem a linha-alvo a vista (PodeSoltar), esta na janela mas ainda sem camada de texto (Renderizando) ou esta longe (rolar mais).</summary>
    private async Task<EstadoDoDestino> EstadoDoDestinoAsync(int ate)
    {
        var pronta = await CamadaProntaAsync(ate);
        if (pronta && (await amb.JsAsync($"window.__g.visivel({ate})")).GetBoolean())
        {
            return EstadoDoDestino.PodeSoltar;
        }

        var topo = (await amb.JsAsync($"document.querySelector('.page[data-n=\"{ate}\"]').getBoundingClientRect().top")).GetDouble();
        var altura = (await amb.JsAsync("innerHeight")).GetDouble();
        return !pronta && topo < altura - 60 ? EstadoDoDestino.Renderizando : EstadoDoDestino.Longe;
    }

    /// <summary>
    /// Arrasta do INICIO da linha mais baixa de <paramref name="de"/> ao FIM da linha mais alta de <paramref name="ate"/> (de != ate), rolando
    /// com a roda (botao apertado) quando a pagina de destino nao esta a vista. Com <paramref name="deAteAMesma"/> (de == ate) arrasta do inicio da
    /// linha mais alta ao fim da mais baixa da MESMA pagina. Deixa o botao SOLTO no fim.
    /// </summary>
    public async Task<ResultadoDoArrasto> ArrastarAsync(int de, int ate, string linhaDeInicio = "baixo2")
    {
        var inicio = de == ate ? await PontoAsync(de, "alto", "inicio") : await PontoAsync(de, linhaDeInicio, "inicio");
        Assert.NotNull(inicio);
        amb.LimparFilas();
        await amb.MouseAsync("mouseMoved", inicio!.X, inicio.Y);
        await amb.MouseAsync("mousePressed", inicio.X, inicio.Y, botoes: 1, cliques: 1);
        if (de != ate)
        {
            // Como a mao: o arraste de verdade comeca com um movimento (o Chromium so ancora a selecao no primeiro movimento com o botao
            // apertado) e so depois a rolagem automatica entra. Sem isso a ancora e re-tomada onde o cursor estiver apos a roda.
            await amb.MouseAsync("mouseMoved", inicio.X + 25, inicio.Y + 1, botoes: 1);
            await Task.Delay(120);
        }

        var passos = 0;
        for (var volta = 0; volta < 80 && de != ate; volta++)
        {
            var estado = await EstadoDoDestinoAsync(ate);
            if (estado == EstadoDoDestino.PodeSoltar)
            {
                break;
            }

            if (estado == EstadoDoDestino.Renderizando)
            {
                await Task.Delay(100);
                continue;
            }

            await amb.RodaComBotaoAsync(inicio.X, inicio.Y, 400);
            passos++;
            await Task.Delay(140);
        }

        var fim = de == ate ? await PontoAsync(ate, "baixo", "fim") : await PontoAsync(ate, "alto", "fim");
        Assert.NotNull(fim);
        for (var i = 1; i <= 5; i++)
        {
            await amb.MouseAsync("mouseMoved", inicio.X + ((fim!.X - inicio.X) * i / 5), inicio.Y + ((fim.Y - inicio.Y) * i / 5), botoes: 1);
        }

        var soltar = Stopwatch.GetTimestamp();
        await amb.MouseAsync("mouseReleased", fim!.X, fim.Y, botoes: 0, cliques: 1);
        return new ResultadoDoArrasto(inicio, fim, soltar, passos);
    }

    /// <summary>Clique no inicio da linha mais baixa de <paramref name="de"/>, rola SEM botao ate o destino e Shift+clique no fim da linha mais alta de <paramref name="ate"/>.</summary>
    public async Task<ResultadoDoArrasto> ShiftCliqueAsync(int de, int ate)
    {
        var inicio = await PontoAsync(de, "baixo", "inicio");
        Assert.NotNull(inicio);
        amb.LimparFilas();
        await amb.CliqueAsync(inicio!.X, inicio.Y);
        var passos = 0;
        for (var volta = 0; volta < 80; volta++)
        {
            var estado = await EstadoDoDestinoAsync(ate);
            if (estado == EstadoDoDestino.PodeSoltar)
            {
                break;
            }

            if (estado == EstadoDoDestino.Renderizando)
            {
                await Task.Delay(100);
                continue;
            }

            await amb.RodaAsync(400);
            passos++;
            await Task.Delay(140);
        }

        var fim = await PontoAsync(ate, "alto", "fim");
        Assert.NotNull(fim);
        var soltar = Stopwatch.GetTimestamp();
        await amb.CliqueAsync(fim!.X, fim.Y, modificadores: 8);
        return new ResultadoDoArrasto(inicio, fim, soltar, passos);
    }

    /// <summary>
    /// Espera o host assentar (nenhum evento novo por <paramref name="quietoMs"/>) e devolve o ULTIMO estado e o instante em que ele chegou
    /// (primeiro evento igual ao final, apos o soltar). Null se nenhum evento chegou.
    /// </summary>
    public async Task<(SelecaoDoLeitor Selecao, long TicksDoPrimeiroIgual)?> AssentarAsync(int quietoMs = 450, int limiteMs = 6000)
    {
        var sw = Stopwatch.StartNew();
        var ultimo = -1;
        var desde = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < limiteMs)
        {
            var n = amb.SelecoesComTempo.Count;
            if (n != ultimo)
            {
                ultimo = n;
                desde.Restart();
            }
            else if (desde.ElapsedMilliseconds >= quietoMs)
            {
                break;
            }

            await Task.Delay(30);
        }

        var lista = amb.SelecoesComTempo.ToArray();
        if (lista.Length == 0)
        {
            return null;
        }

        var final = lista[^1].Selecao;
        var primeiro = lista.First(e => e.Selecao.Equals(final));
        return (final, primeiro.Ticks);
    }

    public async Task<IReadOnlyList<int>> PaginasTocadasAsync() =>
        [.. (await amb.JsAsync("window.__g.paginasTocadas()")).EnumerateArray().Select(e => e.GetInt32())];
}
