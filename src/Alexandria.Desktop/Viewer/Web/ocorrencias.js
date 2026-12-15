// Contorno das ocorrencias da busca na pagina (E5-4, ARCHITECTURE 3.8, melhor esforco). O host manda os termos (definirOcorrencias); aqui se acha
// onde eles caem na CAMADA DE TEXTO do PDF.js (busca.js: mesmas regras de normalizacao do indice) e se desenha uma camada propria por pagina, so de
// <div> posicionados em porcentagem. Nada toca na camada de texto: a selecao, os destaques e os pinos (E4) seguem como estavam; a camada e as marcas
// tem pointer-events: none e ficam entre o texto e as marcas do usuario (viewer.css).
//
// Trabalho por pagina PRONTA (camada de texto montada), a atual primeiro, cedendo ao navegador a cada ~8 ms; cancelavel (troca de termos, limpar,
// abrir, fechar). Pagina podada pelo virtualizador perde a camada junto com o resto; ao renderizar de novo, o leitor avisa e a marcacao volta.
// O PAINEL E A AUTORIDADE da contagem: o que o viewer nao achar nao muda numero nenhum; ele so responde, na ocorrencia atual, se achou (ocorrenciaMarcada).
import { MARCAS_POR_PAGINA_MAX, tokenizar, prepararConsulta, acharOcorrencias, mesclarDaLinha } from './busca.js';
import { validarOcorrenciaMarcada } from './protocolo.js';

const FATIA_DE_TRABALHO_MS = 8;           // depois disto sem ceder, o laco de paginas devolve o controle ao navegador
const MARGEM_DE_VISAO_PX = 24;            // a atual precisa estar a pelo menos isto das bordas, senao a area de leitura rola

export function criarOcorrencias({ rolagem, leitor, emitir }) {
  let estado = null;                       // { consulta, atual: { pagina, ordem } | null, id, respondida, rolar }
  let geracao = 0;
  let bombeando = false;
  const fila = [];
  const cachePorCamada = new WeakMap();    // camada de texto -> { texto, nos, tokens }
  const diagPorPagina = new Map();         // pagina -> { achadas, curtas, desenhadas, marcas, ms }
  const paginasComCamada = new Set();      // paginas com camada de busca desenhada (para limpar sem varrer o DOM todo)
  let rangeCompartilhado = null;

  const cederAoNavegador = () => new Promise((r) => setTimeout(r, 0));

  // ---------- texto da pagina ----------
  /** O texto da camada na ordem do DOM (como a leitura) e onde cada no de texto comeca nele. <br> (fim de linha do PDF.js) vira '\n'. */
  function extrair(camada) {
    const nos = [];
    let texto = '';
    const andador = document.createTreeWalker(camada, NodeFilter.SHOW_TEXT | NodeFilter.SHOW_ELEMENT);
    for (let no = andador.nextNode(); no; no = andador.nextNode()) {
      if (no.nodeType === Node.TEXT_NODE) {
        nos.push({ no, ini: texto.length, fim: texto.length + no.data.length });
        texto += no.data;
      } else if (no.nodeName === 'BR') texto += '\n';
    }
    return { texto, nos, tokens: null };
  }

  /** Retangulos de tela ({ l, t, r, b }) do trecho [a, b) do texto da pagina: um Range por no de texto tocado (nunca um Range atravessando spans). */
  function retangulosDe(nos, a, b) {
    let lo = 0, hi = nos.length - 1;
    while (lo < hi) { const m = (lo + hi) >> 1; if (nos[m].fim > a) hi = m; else lo = m + 1; }
    const saida = [];
    rangeCompartilhado ??= document.createRange();
    for (let k = lo; k < nos.length && nos[k].ini < b; k++) {
      const { no, ini, fim } = nos[k];
      const de = Math.max(a, ini) - ini, ate = Math.min(b, fim) - ini;
      if (ate <= de) continue;
      rangeCompartilhado.setStart(no, de); rangeCompartilhado.setEnd(no, ate);
      for (const r of rangeCompartilhado.getClientRects()) if (r.width > 0 && r.height > 0) saida.push({ l: r.left, t: r.top, r: r.right, b: r.bottom });
    }
    return saida;
  }

  // ---------- desenho ----------
  function removerCamada(div) { div.querySelectorAll(':scope > .buscaLayer').forEach((c) => c.remove()); }

  function limparDesenho() {
    for (const n of paginasComCamada) {
      const div = document.querySelector(`.page[data-n="${n}"]`);
      if (div) removerCamada(div);
    }
    paginasComCamada.clear();
    diagPorPagina.clear();
  }

  function processar(n) {
    const g = leitor.geometriaDaPagina(n);
    if (!g || !estado) return false;                      // pagina sem camada pronta: o leitor avisa quando ficar
    const div = g.div, camada = div.querySelector(':scope > .textLayer');
    if (!camada) return false;
    const inicio = performance.now();
    let c = cachePorCamada.get(camada);
    if (!c) { c = extrair(camada); c.tokens = tokenizar(c.texto); cachePorCamada.set(camada, c); }

    const ocorrencias = acharOcorrencias(c.tokens, estado.consulta);
    const ordemAtual = estado.atual && estado.atual.pagina === n ? estado.atual.ordem : 0;
    // Quais desenhar: as de mais de 2 letras (ou todas, se a busca e de uma palavra) ate o limite da pagina, e a atual SEMPRE.
    const escolhidas = [];
    let desenhadas = 0, curtas = 0;
    for (let k = 0; k < ocorrencias.length; k++) {
      if (ocorrencias[k].curta) curtas++;
      if (k + 1 === ordemAtual) escolhidas.push(k);
      else if (!ocorrencias[k].curta && desenhadas < MARCAS_POR_PAGINA_MAX) { escolhidas.push(k); desenhadas++; }
    }

    // Primeiro SO leitura de layout (retangulos), depois so escrita no DOM: uma passada, sem ir e voltar.
    const itens = [];
    for (const k of escolhidas) {
      const rects = mesclarDaLinha(retangulosDe(c.nos, ocorrencias[k].i, ocorrencias[k].f));
      if (rects.length > 0) itens.push({ k, rects });
    }
    const caixa = div.getBoundingClientRect();
    removerCamada(div);
    paginasComCamada.delete(n);
    let marcas = 0, elementoAtual = null;
    if (itens.length > 0 && caixa.width > 0 && caixa.height > 0) {
      const camadaDeBusca = document.createElement('div');
      camadaDeBusca.className = 'buscaLayer'; camadaDeBusca.setAttribute('aria-hidden', 'true');
      const fragmento = document.createDocumentFragment();
      for (const { k, rects } of itens) {
        for (const r of rects) {
          const e = document.createElement('div');
          e.className = k + 1 === ordemAtual ? 'bm atual' : 'bm';
          e.dataset.o = String(k + 1);
          e.style.left = `${(r.l - caixa.left) / caixa.width * 100}%`; e.style.top = `${(r.t - caixa.top) / caixa.height * 100}%`;
          e.style.width = `${(r.r - r.l) / caixa.width * 100}%`; e.style.height = `${(r.b - r.t) / caixa.height * 100}%`;
          fragmento.appendChild(e);
          if (k + 1 === ordemAtual) elementoAtual ??= e;
          marcas++;
        }
      }
      camadaDeBusca.appendChild(fragmento);
      div.appendChild(camadaDeBusca);
      paginasComCamada.add(n);
    }
    diagPorPagina.set(n, { achadas: ocorrencias.length, curtas, desenhadas: itens.filter((i) => i.k + 1 !== ordemAtual).length, marcas, ms: +(performance.now() - inicio).toFixed(2) });

    if (ordemAtual > 0) responderAtual(n, elementoAtual, div);
    return true;
  }

  /** A pagina da ocorrencia atual ficou pronta: diz ao host se achou, e leva a ocorrencia (ou a pagina) para a tela se o host acabou de pedi-la. */
  function responderAtual(n, elemento, div) {
    const achada = elemento !== null;
    if (estado.rolar) {
      estado.rolar = false;
      if (achada) garantirVisivel(elemento); else garantirPaginaVisivel(div, n);
    }
    if (estado.respondida) return;                        // a pagina foi refeita (zoom, poda): o host ja sabe
    estado.respondida = true;
    const corpo = { pagina: n, ordemNaPagina: estado.atual.ordem, achada };
    if (validarOcorrenciaMarcada(corpo).ok) emitir('ocorrenciaMarcada', corpo, estado.id);
  }

  function garantirVisivel(elemento) {
    const r = elemento.getBoundingClientRect(), v = rolagem.getBoundingClientRect();
    const foraEmY = r.top < v.top + MARGEM_DE_VISAO_PX || r.bottom > v.bottom - MARGEM_DE_VISAO_PX;
    const foraEmX = r.left < v.left + MARGEM_DE_VISAO_PX || r.right > v.right - MARGEM_DE_VISAO_PX;
    if (foraEmY) rolagem.scrollTop += (r.top - v.top) - Math.max(MARGEM_DE_VISAO_PX, rolagem.clientHeight / 3);
    if (foraEmX) rolagem.scrollLeft += (r.left + r.right) / 2 - (v.left + v.right) / 2;
  }

  function garantirPaginaVisivel(div, n) {
    const r = div.getBoundingClientRect(), v = rolagem.getBoundingClientRect();
    if (r.bottom <= v.top || r.top >= v.bottom) leitor.irParaPagina({ pagina: n });
  }

  // ---------- fila ----------
  function agendar(n, frente) {
    if (fila.includes(n)) { if (frente) { fila.splice(fila.indexOf(n), 1); fila.unshift(n); } return; }
    if (frente) fila.unshift(n); else fila.push(n);
    if (!bombeando) { bombeando = true; void bombear(geracao); }
  }

  async function bombear(ger) {
    let t0 = performance.now();
    while (fila.length > 0 && ger === geracao) {
      processar(fila.shift());
      if (performance.now() - t0 > FATIA_DE_TRABALHO_MS) { await cederAoNavegador(); t0 = performance.now(); }
    }
    if (ger === geracao) bombeando = false;
  }

  // ---------- comandos ----------
  function reiniciar() {
    geracao++; bombeando = false; fila.length = 0;
    limparDesenho();
  }

  /** definirOcorrencias (ja validado por protocolo.js): substitui a busca anterior e marca as paginas prontas, a atual primeiro. */
  function definir(dados, id) {
    reiniciar();
    const consulta = prepararConsulta(dados.termos, dados.prefixoNoUltimoTermo);
    estado = { consulta, atual: dados.atual ? { pagina: dados.atual.pagina, ordem: dados.atual.ordemNaPagina } : null, id: id ?? undefined, respondida: false, rolar: dados.atual !== null };
    const total = leitor.totalDePaginas();
    if (estado.atual && (estado.atual.pagina > total || consulta.length === 0)) {
      // Pagina que o livro nao tem, ou termos sem nenhum token: nada a achar. Responde ja, para a tela nao esperar.
      estado.respondida = true;
      const corpo = { pagina: estado.atual.pagina, ordemNaPagina: estado.atual.ordem, achada: false };
      if (validarOcorrenciaMarcada(corpo).ok) emitir('ocorrenciaMarcada', corpo, estado.id);
      estado.atual = null; estado.rolar = false;
    }
    if (consulta.length === 0) return;
    const prontas = leitor.paginasProntas();
    if (estado.atual) {
      if (!prontas.includes(estado.atual.pagina)) leitor.irParaPagina({ pagina: estado.atual.pagina });
      else agendar(estado.atual.pagina, true);
    }
    for (const n of prontas) if (!estado.atual || n !== estado.atual.pagina) agendar(n, false);
  }

  /** limparOcorrencias, e tambem abrir/fechar: nada da busca sobra para o proximo livro. */
  function limpar() {
    estado = null;
    reiniciar();
  }

  /** O leitor terminou de desenhar a camada de texto da pagina n (primeira vez, ou depois de poda ou zoom). */
  function aoPaginaPronta(n, ok = true) {
    if (!estado) return;
    if (!ok) {                                            // a pagina da atual nao veio: responde "nao achada" em vez de esperar para sempre
      if (estado.atual && estado.atual.pagina === n && !estado.respondida) {
        estado.respondida = true; estado.rolar = false;
        const corpo = { pagina: n, ordemNaPagina: estado.atual.ordem, achada: false };
        if (validarOcorrenciaMarcada(corpo).ok) emitir('ocorrenciaMarcada', corpo, estado.id);
      }
      return;
    }
    agendar(n, !!estado.atual && estado.atual.pagina === n && !estado.respondida);
  }

  return {
    definir, limpar, aoPaginaPronta,
    /** Para teste (?diag=1): o que foi achado e desenhado em cada pagina, e o estado da busca. */
    diag: () => ({
      ativa: estado !== null, atual: estado?.atual ?? null, respondida: estado?.respondida ?? false, limite: MARCAS_POR_PAGINA_MAX, fila: fila.length,
      paginas: [...diagPorPagina.entries()].map(([pagina, d]) => ({ pagina, ...d })),
    }),
    /** Para teste (?diag=1): as ocorrencias que o viewer ve na pagina n, com o texto original de cada uma (sem desenhar). */
    detalhes(n) {
      const g = leitor.geometriaDaPagina(n);
      const camada = g?.div.querySelector(':scope > .textLayer');
      if (!camada || !estado) return null;
      let c = cachePorCamada.get(camada);
      if (!c) { c = extrair(camada); c.tokens = tokenizar(c.texto); cachePorCamada.set(camada, c); }
      return { tokens: c.tokens.length, ocorrencias: acharOcorrencias(c.tokens, estado.consulta).map((o, k) => ({ ordem: k + 1, curta: o.curta, texto: c.texto.slice(o.i, o.f) })) };
    },
  };
}
