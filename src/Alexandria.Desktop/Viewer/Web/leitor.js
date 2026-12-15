// Motor do leitor: abre o PDF por faixas (PDFDataRangeTransport sobre o host virtual), monta a rolagem continua com
// paginas virtualizadas (canvas e camada de texto so perto da janela visivel), zoom, rotacao e posicao, e libera tudo
// em fechar() (loadingTask.destroy(), ARCHITECTURE 3.9). Nao conhece o protocolo: fala com o host por `emitir`.
import { MENSAGEM_TECNICA_MAX, sanitizarMensagemTecnica, DESTAQUES_MAX } from './protocolo.js';

const BASE = new URL('./pdfjs/', import.meta.url).href;
const TAMANHO_DA_FAIXA = 65536;          // primeira leitura e tamanho de pedido do PDF.js (rangeChunkSize)
const MARGEM = 16;                        // px de respiro em volta das paginas ao ajustar
const RAIO_DE_PAGINAS = 3;                // canvas so das paginas visiveis +-3 (ARCHITECTURE 3.9)
const MAXIMO_DE_PIXELS_DO_CANVAS = 33554432;
const INTERVALO_DE_POSICAO_MS = 250;      // no maximo 4 posicaoMudou por segundo (3.2)
const ESCALA_MIN = 0.25;
const ESCALA_AJUSTAR_MAX = 1.25;          // teto do "ajustar" (FLUXO 4: escala maxima de 125%); o zoom escolhido vai ate 400%

class FalhaDeAbertura extends Error {
  constructor(classe, detalhe) { super(detalhe); this.classe = classe; }
}

export function criarLeitor({ rolagem, paginasEl, pdfjsLib, emitir, diag, aoMudarCamadasDeTexto, aoPaginaPronta }) {
  let tarefa = null, pdf = null, total = 0;
  let geracao = 0, abortador = null;
  let paginas = [], base = [], divs = [];
  let rotacao = 0, modo = 'ajustar', fator = 1, escala = 1;
  let observador = null, observadorDeTamanho = null;
  const intersecao = new Set();
  const renderizadas = new Map();
  let abertoEm = 0, aguardandoPrimeiroTexto = false, paginaDoPrimeiroTexto = 1;
  let temporizadorDePosicao = null, ultimoEnvioDePosicao = 0, ultimaChaveDePosicao = '', temporizadorDeTamanho = null;
  let mensagensIgnoradas = 0, violacoesDeCsp = 0;
  // Destaques (E4-2): o host manda, o viewer so desenha. id -> { id, pagina, retangulos, temNota }; porPagina: pagina -> Map(id -> item).
  const destaques = new Map(), porPagina = new Map();
  let destaquesRecusados = 0;

  document.addEventListener('securitypolicyviolation', () => { violacoesDeCsp++; });
  rolagem.addEventListener('scroll', () => agendarPosicao(), { passive: true });

  // ---------- geometria ----------
  const tamanhoDe = (n) => {
    const b = base[n - 1] ?? base[0] ?? { w: 612, h: 792 };
    return rotacao % 180 === 0 ? b : { w: b.h, h: b.w };
  };
  const limitar = (v, a, b) => Math.max(a, Math.min(b, v));

  // `clientWidth` e a largura util SEM a barra de rolagem vertical (viewer.css reserva o vao com scrollbar-gutter: stable, entao ela
  // ja vale antes de haver paginas): a pagina ajustada nunca passa dela e nao nasce barra horizontal.
  function calcularEscala() {
    if (modo === 'fator') return fator;
    const t = tamanhoDe(1);
    const largura = (rolagem.clientWidth - 2 * MARGEM) / t.w;
    const bruta = modo === 'ajustar' ? largura : Math.min(largura, (rolagem.clientHeight - 2 * MARGEM) / t.h);
    return limitar(Math.min(bruta, ESCALA_AJUSTAR_MAX), ESCALA_MIN, ESCALA_AJUSTAR_MAX);
  }

  function posicao() {
    const n = divs.length;
    if (n === 0) return { pagina: 1, fracao: 0, escala };
    const topo = rolagem.scrollTop, fundo = topo + rolagem.clientHeight;
    // primeira pagina cujo fim passa do topo (busca binaria: offsetTop cresce com o indice)
    let lo = 0, hi = n - 1;
    while (lo < hi) {
      const meio = (lo + hi) >> 1;
      const d = divs[meio];
      if (d.offsetTop + d.offsetHeight > topo) hi = meio; else lo = meio + 1;
    }
    let melhor = lo, melhorArea = -1;
    for (let i = lo; i < n; i++) {
      const d = divs[i], y0 = d.offsetTop;
      if (y0 >= fundo) break;
      const area = Math.min(fundo, y0 + d.offsetHeight) - Math.max(topo, y0);
      if (area > melhorArea) { melhorArea = area; melhor = i; }   // empate: fica a menor numeracao
    }
    const d = divs[melhor];
    return { pagina: melhor + 1, fracao: limitar((topo - d.offsetTop) / Math.max(1, d.offsetHeight), 0, 1), escala };
  }

  function irPara(pagina, fracao = 0) {
    const d = divs[limitar(pagina, 1, Math.max(1, divs.length)) - 1];
    if (d) rolagem.scrollTop = d.offsetTop + fracao * d.offsetHeight;
  }

  const zoomAtual = () => ({ modo, valor: +limitar(escala, 0.1, 8).toFixed(4) });
  const dadosDePosicao = () => { const p = posicao(); return { pagina: p.pagina, fracao: +p.fracao.toFixed(6), zoom: zoomAtual() }; };

  // ---------- eventos de posicao (<= 4 por segundo) ----------
  function agendarPosicao() {
    if (temporizadorDePosicao !== null || divs.length === 0) return;
    const espera = Math.max(0, INTERVALO_DE_POSICAO_MS - (performance.now() - ultimoEnvioDePosicao));
    temporizadorDePosicao = setTimeout(() => { temporizadorDePosicao = null; enviarPosicao(); }, espera);
  }
  function enviarPosicao() {
    if (divs.length === 0) return;
    const d = dadosDePosicao();
    const chave = `${d.pagina}|${d.fracao}|${d.zoom.modo}|${d.zoom.valor}`;
    if (chave === ultimaChaveDePosicao) return;
    ultimaChaveDePosicao = chave; ultimoEnvioDePosicao = performance.now();
    emitir('posicaoMudou', d);
  }

  // ---------- layout e renderizacao ----------
  function montarLayout() {
    const ger = geracao;
    observador?.disconnect();
    cancelarRenders();
    intersecao.clear();
    paginasEl.textContent = '';
    divs = [];
    escala = calcularEscala();
    observador = new IntersectionObserver((entradas) => {
      if (ger !== geracao) return;
      for (const e of entradas) {
        const n = +e.target.dataset.n;
        if (e.isIntersecting) { intersecao.add(n); renderizar(n, ger); } else intersecao.delete(n);
      }
      podar();
    }, { root: rolagem, rootMargin: '50% 0px' });
    const fragmento = document.createDocumentFragment();
    for (let i = 1; i <= total; i++) {
      const t = tamanhoDe(i), div = document.createElement('div');
      div.className = 'page'; div.dataset.n = String(i);
      div.style.width = `${t.w * escala}px`; div.style.height = `${t.h * escala}px`;
      // Obrigatorio para a camada de texto de paginas rotacionadas (PoC-1, limitacao 1): o viewer oficial define
      // estas variaveis em `.pdfViewer .page`; sem elas o texto de /Rotate 90 e 270 sai deslocado.
      div.style.setProperty('--total-scale-factor', String(escala));
      div.style.setProperty('--scale-factor', String(escala));
      div.style.setProperty('--scale-round-x', '1px');
      div.style.setProperty('--scale-round-y', '1px');
      fragmento.appendChild(div); divs.push(div);
    }
    paginasEl.appendChild(fragmento);
    for (const d of divs) observador.observe(d);
  }

  function ajustarTamanho(n, page) {
    const v = page.getViewport({ scale: 1, rotation: page.rotate });
    const atual = base[n - 1] ?? base[0];
    if (atual && Math.abs(atual.w - v.width) < 0.01 && Math.abs(atual.h - v.height) < 0.01) { base[n - 1] = atual; return; }
    const div = divs[n - 1];
    const alturaAntiga = div.offsetHeight, acima = div.offsetTop + alturaAntiga <= rolagem.scrollTop;
    base[n - 1] = { w: v.width, h: v.height };
    const t = tamanhoDe(n);
    div.style.width = `${t.w * escala}px`; div.style.height = `${t.h * escala}px`;
    // Pagina de tamanho diferente acima da janela: compensa para o que esta na tela nao andar.
    if (acima) rolagem.scrollTop += div.offsetHeight - alturaAntiga;
  }

  async function renderizar(n, ger) {
    if (ger !== geracao || renderizadas.has(n)) return;
    const estado = { cancelado: false, render: null, camada: null };
    renderizadas.set(n, estado);
    try {
      let page = paginas[n - 1];
      if (!page) { page = await pdf.getPage(n); paginas[n - 1] = page; }
      if (ger !== geracao || estado.cancelado) return;
      ajustarTamanho(n, page);
      const vp = page.getViewport({ scale: escala, rotation: (page.rotate + rotacao) % 360 });
      estado.vp = vp;                                    // a selecao (E4-1) converte da tela para a pagina sem rotacao com este viewport
      const div = divs[n - 1];
      let saida = window.devicePixelRatio || 1;
      if (vp.width * vp.height * saida * saida > MAXIMO_DE_PIXELS_DO_CANVAS) saida = Math.sqrt(MAXIMO_DE_PIXELS_DO_CANVAS / (vp.width * vp.height));
      const canvas = document.createElement('canvas');
      canvas.width = Math.max(1, Math.floor(vp.width * saida)); canvas.height = Math.max(1, Math.floor(vp.height * saida));
      div.insertBefore(canvas, div.firstChild);
      desenharDestaques(n);                              // entre o canvas e a camada de texto: a pagina recriada ja nasce com os destaques
      estado.render = page.render({ canvasContext: canvas.getContext('2d', { alpha: false }), viewport: vp, transform: saida !== 1 ? [saida, 0, 0, saida, 0, 0] : null });
      await estado.render.promise;
      if (ger !== geracao || estado.cancelado) return;
      const camada = document.createElement('div');
      camada.className = 'textLayer'; div.appendChild(camada);
      estado.camada = new pdfjsLib.TextLayer({ textContentSource: page.streamTextContent(), container: camada, viewport: vp });
      await estado.camada.render();
      if (ger !== geracao || estado.cancelado) return;
      div.dataset.pronta = '1';
      aoMudarCamadasDeTexto?.();                         // a selecao que tocava esta pagina pode ter deixado de estar incompleta
      aoPaginaPronta?.(n, true);                         // a busca (E5-4) marca as ocorrencias da pagina que acabou de ficar pronta
      if (aguardandoPrimeiroTexto && n === paginaDoPrimeiroTexto) { aguardandoPrimeiroTexto = false; relatarPrimeiroTexto(canvas); }
    } catch (err) {
      if (estado.cancelado || ger !== geracao || String(err?.name).includes('RenderingCancelled') || String(err?.name).includes('AbortException')) return;
      divs[n - 1] && (divs[n - 1].dataset.erro = '1');
      aoPaginaPronta?.(n, false);                        // a busca nao fica esperando uma pagina que nao veio
      console.error('render', n, err?.name);
    }
  }

  function descartarPagina(n) {
    const estado = renderizadas.get(n);
    if (!estado) return;
    estado.cancelado = true;
    try { estado.render?.cancel(); } catch { /* ja terminou */ }
    try { estado.camada?.cancel(); } catch { /* ja terminou */ }
    renderizadas.delete(n);
    const div = divs[n - 1];
    if (div) {
      const c = div.querySelector('canvas'); if (c) { c.width = 0; c.height = 0; c.remove(); }
      div.querySelectorAll('.textLayer').forEach((t) => t.remove());
      div.querySelectorAll(':scope > .hlLayer, :scope > .marcasLayer, :scope > .buscaLayer').forEach((t) => t.remove());
      delete div.dataset.pronta; delete div.dataset.erro;
    }
    try { paginas[n - 1]?.cleanup(); } catch { /* pagina ja liberada */ }
    aoMudarCamadasDeTexto?.();                           // uma selecao que tocava esta pagina agora esta incompleta
  }

  // Paginas que guardam uma ponta da selecao do usuario (ancora ou foco; pode ser so o cursor, antes de arrastar). Descartar a camada de
  // texto de uma delas arranca a ponta do DOM e o navegador a move para o que sobrou: uma selecao de 8 paginas viraria "2 paginas
  // completas" (ou sumiria) sem aviso. Por isso o virtualizador nao as poda enquanto a selecao existir (E4-4; no maximo 2 paginas a mais).
  function paginasComPontaDeSelecao() {
    const presas = new Set();
    const sel = document.getSelection();
    if (!sel || sel.rangeCount === 0) return presas;
    const faixa = sel.getRangeAt(0);
    for (const no of [faixa.startContainer, faixa.endContainer]) {
      const el = no.nodeType === Node.ELEMENT_NODE ? no : no.parentElement;
      const pagina = el?.closest?.('.page');
      if (pagina) presas.add(+pagina.dataset.n);
    }
    return presas;
  }

  // Mantem canvas e camada de texto so das paginas na janela (com margem) e das +-RAIO ao redor da atual.
  function podar() {
    if (renderizadas.size <= 2 * RAIO_DE_PAGINAS + 1) return;
    const atual = posicao().pagina;
    const presas = paginasComPontaDeSelecao();
    for (const n of [...renderizadas.keys()]) {
      if (!intersecao.has(n) && Math.abs(n - atual) > RAIO_DE_PAGINAS && !presas.has(n)) descartarPagina(n);
    }
  }

  function cancelarRenders() {
    for (const n of [...renderizadas.keys()]) descartarPagina(n);
    renderizadas.clear();
  }

  function relayout() {
    const p = posicao();
    geracao++;
    montarLayout();
    irPara(p.pagina, p.fracao);
    agendarPosicao();
  }

  // ---------- abertura por faixas ----------
  async function lerFaixa(url, inicio, fim, sinal) {
    // Pode vir menos que o pedido (o host limita cada resposta); repete ate completar.
    const saida = new Uint8Array(fim - inicio);
    let lido = 0, falhas = 0;
    while (lido < saida.length) {
      try {
        const r = await fetch(url, { headers: { Range: `bytes=${inicio + lido}-${fim - 1}` }, signal: sinal, cache: 'no-store', credentials: 'omit', mode: 'cors' });
        if (r.status !== 206) throw new Error('status');
        const buf = new Uint8Array(await r.arrayBuffer());
        if (buf.length === 0) throw new Error('vazio');
        saida.set(buf.subarray(0, saida.length - lido), lido); lido += buf.length;
      } catch (e) {
        if (sinal.aborted || ++falhas > 1) throw e;     // uma nova tentativa
      }
    }
    return saida;
  }

  async function abrirTransporte(url, sinal) {
    let r;
    try {
      r = await fetch(url, { headers: { Range: `bytes=0-${TAMANHO_DA_FAIXA - 1}` }, signal: sinal, cache: 'no-store', credentials: 'omit', mode: 'cors' });
    } catch (e) {
      if (sinal.aborted) throw e;
      throw new FalhaDeAbertura('outro', 'falha de rede ao ler o livro');
    }
    if (r.status === 404) throw new FalhaDeAbertura('ausente', 'livro nao encontrado');
    if (r.status === 416) throw new FalhaDeAbertura('invalido', 'arquivo vazio');   // faixa inicial fora de um arquivo de 0 bytes
    if (r.status !== 206 && r.status !== 200) throw new FalhaDeAbertura('outro', `status ${r.status} ao ler o livro`);
    const primeiro = new Uint8Array(await r.arrayBuffer());
    if (primeiro.length === 0) throw new FalhaDeAbertura('invalido', 'arquivo vazio');
    if (r.status === 200) return { data: primeiro };            // arquivo inteiro de uma vez (pequeno)
    const m = /^bytes (\d+)-(\d+)\/(\d+)$/.exec(r.headers.get('Content-Range') ?? '');
    if (!m) throw new FalhaDeAbertura('outro', 'resposta sem Content-Range');
    const tamanho = +m[3];
    if (primeiro.length >= tamanho) return { data: primeiro };
    const transporte = new pdfjsLib.PDFDataRangeTransport(tamanho, primeiro);
    transporte.requestDataRange = (inicio, fim) => {
      lerFaixa(url, inicio, Math.min(fim, tamanho), sinal).then(
        (dados) => transporte.onDataRange(inicio, dados),
        (e) => { if (!sinal.aborted) console.error('faixa', e?.name); });
    };
    return { range: transporte, length: tamanho };
  }

  function classificar(err) {
    if (err instanceof FalhaDeAbertura) return err;
    const nome = String(err?.name ?? '');
    const texto = sanitizarMensagemTecnica(`${nome}: ${err?.message ?? ''}`);
    if (nome === 'PasswordException') return new FalhaDeAbertura('senha', texto);
    if (nome === 'InvalidPDFException' || nome === 'FormatError' || nome === 'XRefParseException') return new FalhaDeAbertura('invalido', texto);
    if (nome === 'MissingPDFException') return new FalhaDeAbertura('ausente', texto);
    return new FalhaDeAbertura('outro', texto);
  }

  function aplicarPreferencias(p) {
    if (p.altoContraste !== undefined) document.body.classList.toggle('altoContraste', p.altoContraste);
    if (p.reduzirMovimento !== undefined) document.body.classList.toggle('reduzirMovimento', p.reduzirMovimento);
  }

  async function abrir(d, id) {
    await fechar(null, true);
    const ger = ++geracao;
    abertoEm = performance.now();
    abortador = new AbortController();
    modo = d.zoom.modo; if (modo === 'fator') fator = d.zoom.valor;
    rotacao = 0;
    aplicarPreferencias({ altoContraste: d.altoContraste });
    // Nome da regiao para o leitor de tela (F6 anuncia o que ela e): Páginas de “Título”.
    rolagem.setAttribute('aria-label', d.titulo ? `Páginas de “${d.titulo}”` : 'Páginas do livro');
    try {
      const fonte = await abrirTransporte(d.url, abortador.signal);
      if (ger !== geracao) return;
      tarefa = pdfjsLib.getDocument({
        ...fonte,
        cMapUrl: `${BASE}cmaps/`, cMapPacked: true, wasmUrl: `${BASE}wasm/`, iccUrl: `${BASE}iccs/`,
        // Sem standardFontDataUrl: standard_fonts/ nao e distribuida (DEC-026); o PDF.js usa as fontes do sistema.
        // Sem useWorkerFetch explicito: sem standardFontDataUrl o padrao do PDF.js ja busca os dados na thread
        // principal, onde a CSP vale (no Worker nao vale, spike E3-S1 3.1).
        isEvalSupported: false, enableScripting: false, enableXfa: false, useSystemFonts: true, disableAutoFetch: true,
      });
      pdf = await tarefa.promise;
      if (ger !== geracao) return;
      total = pdf.numPages;
      const p1 = await pdf.getPage(1);
      if (ger !== geracao) return;
      paginas = []; paginas[0] = p1;
      const v = p1.getViewport({ scale: 1, rotation: p1.rotate });
      base = [{ w: v.width, h: v.height }];
    } catch (err) {
      if (ger !== geracao) return;                     // fechar() ou outro abrir() assumiu: nada a relatar
      const f = classificar(err);
      await fechar(null, true);
      emitir('erroDocumento', { classe: f.classe, mensagemTecnica: f.message.slice(0, MENSAGEM_TECNICA_MAX) }, id);
      return;
    }
    emitir('documentoAberto', { totalPaginas: total }, id);
    const pagina = Math.min(d.paginaInicial, total);
    paginaDoPrimeiroTexto = pagina; aguardandoPrimeiroTexto = true;
    montarLayout();
    irPara(pagina, d.fracao);
    ultimaChaveDePosicao = '';
    const p = dadosDePosicao();
    ultimaChaveDePosicao = `${p.pagina}|${p.fracao}|${p.zoom.modo}|${p.zoom.valor}`;
    emitir('posicaoRestaurada', p, id);
    observarTamanho();
  }

  // Ajustar/pagina acompanham a largura e a altura da janela (gaveta que empurra, redimensionar).
  function observarTamanho() {
    observadorDeTamanho?.disconnect();
    let primeira = true;
    observadorDeTamanho = new ResizeObserver(() => {
      if (primeira) { primeira = false; return; }
      if (modo === 'fator' || divs.length === 0) return;
      clearTimeout(temporizadorDeTamanho);
      temporizadorDeTamanho = setTimeout(() => { if (calcularEscala() !== escala) relayout(); }, 60);
    });
    observadorDeTamanho.observe(rolagem);
  }

  async function fechar(id, silencioso = false) {
    geracao++;
    abortador?.abort(); abortador = null;
    clearTimeout(temporizadorDePosicao); temporizadorDePosicao = null;
    clearTimeout(temporizadorDeTamanho); temporizadorDeTamanho = null;
    observadorDeTamanho?.disconnect(); observadorDeTamanho = null;
    observador?.disconnect(); observador = null;
    cancelarRenders(); intersecao.clear();
    document.querySelectorAll('canvas').forEach((c) => { c.width = 0; c.height = 0; });
    paginasEl.textContent = '';
    divs = []; paginas = []; base = []; total = 0; aguardandoPrimeiroTexto = false; ultimaChaveDePosicao = '';
    destaques.clear(); porPagina.clear();               // destaque e do livro aberto: nunca sobra para o proximo
    let destruida = null;
    if (tarefa) {
      const t = tarefa; tarefa = null; pdf = null;
      try { await t.destroy(); } catch (e) { console.error('destroy', e?.name); }
      destruida = t.destroyed;
    }
    if (!silencioso) {
      if (diag) emitir('diagnostico', { evento: 'fechamento', ...medir(), tarefaDestruida: destruida === true });
      emitir('fechado', undefined, id);
    }
    return destruida;
  }

  // ---------- comandos ----------
  function irParaPagina(d) {
    if (divs.length === 0) return;
    irPara(Math.min(d.pagina, total), d.fracao ?? 0);
    agendarPosicao();
  }
  function definirZoom(d) {
    if (divs.length === 0) return;
    modo = d.modo; if (modo === 'fator') fator = d.valor;
    relayout();
  }
  /** Navegacao por pagina (Ctrl+Alt+setas e setas no ajuste de pagina): +1 proxima; -1 volta ao topo da pagina, ou a anterior se ja esta no topo. */
  function paginaRelativa(passo) {
    if (divs.length === 0) return;
    const p = posicao();
    const alvo = passo > 0 ? p.pagina + 1 : (p.fracao > 0.02 ? p.pagina : p.pagina - 1);
    irPara(limitar(alvo, 1, total));
    agendarPosicao();
  }
  function definirRotacao(d) {
    if (divs.length === 0) return;
    rotacao = d.graus;
    relayout();
  }

  // ---------- destaques (E4-2) ----------
  // O retangulo guardado esta no espaco normalizado da pagina SEM rotacao (ARCHITECTURE 3.4). Para desenhar, o caminho inverso do da
  // selecao: normalizado -> ponto do PDF (caixa visivel `view`) -> viewport da pagina exibida (convertToViewportPoint, que ja traz /Rotate,
  // a rotacao do usuario e o zoom). A posicao vai em PORCENTAGEM da pagina: mudar o zoom nao exige recalcular nada.
  function guardarDestaque(item) {
    const antigo = destaques.get(item.id);
    if (antigo) porPagina.get(antigo.pagina)?.delete(item.id);
    destaques.set(item.id, item);
    if (!porPagina.has(item.pagina)) porPagina.set(item.pagina, new Map());
    porPagina.get(item.pagina).set(item.id, item);
    return antigo?.pagina;
  }

  function percentuais(item, vp, view) {
    const largura = view[2] - view[0], altura = view[3] - view[1];
    const saida = [];
    for (const r of item.retangulos) {
      const a = vp.convertToViewportPoint(view[0] + r[0] * largura, view[3] - r[1] * altura);
      const b = vp.convertToViewportPoint(view[0] + r[2] * largura, view[3] - r[3] * altura);
      const x0 = Math.min(a[0], b[0]), x1 = Math.max(a[0], b[0]), y0 = Math.min(a[1], b[1]), y1 = Math.max(a[1], b[1]);
      saida.push([x0 / vp.width * 100, y0 / vp.height * 100, (x1 - x0) / vp.width * 100, (y1 - y0) / vp.height * 100]);
    }
    return saida;
  }

  const SVG = 'http://www.w3.org/2000/svg';

  /** Icone "nota" do desenho (prototipo.html, i-nota) dentro do pino. So DOM criado por codigo. */
  function iconeDoPino() {
    const svg = document.createElementNS(SVG, 'svg');
    svg.setAttribute('viewBox', '0 0 18 18'); svg.setAttribute('aria-hidden', 'true'); svg.setAttribute('focusable', 'false');
    const caminho = document.createElementNS(SVG, 'path');
    caminho.setAttribute('d', 'M3.5 2.5h11v9l-4 4h-7zM10.5 15.5v-4h4M6 6h6M6 9h4');
    caminho.setAttribute('fill', 'none'); caminho.setAttribute('stroke', 'currentColor'); caminho.setAttribute('stroke-width', '1.6'); caminho.setAttribute('stroke-linejoin', 'round');
    svg.appendChild(caminho);
    return svg;
  }

  /**
   * A camada de marcas da pagina (E4-3): acima da camada de texto, nunca recebe o mouse, EXCETO o pino. Por destaque: um ponto de foco
   * `.hlFoco` (botao transparente sobre a caixa do destaque; so o teclado chega nele, Enter abre o item no painel) e, se tem nota, o
   * pino `.pino` na margem esquerda da pagina, na altura do centro do retangulo mais alto do destaque (em espaco de TELA: com a pagina
   * rotacionada o pino continua na margem esquerda que a pessoa ve). Posicoes em porcentagem; so o tamanho do pino e fixo (22 px).
   */
  function montarCamadaDeMarcas(n, itens, estado, page) {
    const camada = document.createElement('div');
    camada.className = 'marcasLayer'; camada.setAttribute('role', 'group'); camada.setAttribute('aria-label', `Destaques e notas da página ${n}`);
    for (const item of itens.values()) {
      const rects = percentuais(item, estado.vp, page.view);
      const esq = Math.min(...rects.map((p) => p[0])), topo = Math.min(...rects.map((p) => p[1]));
      const dir = Math.max(...rects.map((p) => p[0] + p[2])), fundo = Math.max(...rects.map((p) => p[1] + p[3]));
      const foco = document.createElement('button');
      foco.type = 'button'; foco.className = 'hlFoco'; foco.dataset.tipo = 'destaque'; foco.dataset.id = item.id;
      foco.tabIndex = -1;
      foco.setAttribute('aria-label', item.temNota ? `Destaque com nota na página ${n}` : `Destaque na página ${n}`);
      foco.style.left = `${esq}%`; foco.style.top = `${topo}%`; foco.style.width = `${dir - esq}%`; foco.style.height = `${fundo - topo}%`;
      camada.appendChild(foco);
      if (item.temNota) {
        const maisAlto = rects.reduce((a, b) => (b[1] < a[1] ? b : a));
        const pino = document.createElement('button');
        pino.type = 'button'; pino.className = 'pino'; pino.dataset.tipo = 'pino'; pino.dataset.id = item.id;
        pino.setAttribute('aria-label', `Nota na página ${n}`);
        pino.style.top = `max(2px, calc(${maisAlto[1] + maisAlto[3] / 2}% - 11px))`;
        pino.appendChild(iconeDoPino());
        camada.appendChild(pino);
      }
    }
    return camada;
  }

  /** (Re)desenha as camadas de destaques e de marcas da pagina n, se ela esta montada. Sem a pagina montada nao faz nada: o render a desenha ao nascer. */
  function desenharDestaques(n) {
    const estado = renderizadas.get(n), div = divs[n - 1], page = paginas[n - 1];
    if (!estado?.vp || !div || !page) return;
    // Se o foco estava num ponto de foco ou num pino desta pagina, ele volta ao equivalente depois do redesenho.
    const ativo = document.activeElement;
    const refoco = ativo && div.contains(ativo) && ativo.dataset?.tipo ? { tipo: ativo.dataset.tipo, id: ativo.dataset.id } : null;
    div.querySelectorAll(':scope > .hlLayer, :scope > .marcasLayer').forEach((c) => c.remove());
    const itens = porPagina.get(n);
    if (!itens || itens.size === 0) { atualizarRoving(); return; }
    const camada = document.createElement('div');
    camada.className = 'hlLayer'; camada.setAttribute('aria-hidden', 'true');
    const fragmento = document.createDocumentFragment();
    for (const item of itens.values()) {
      for (const p of percentuais(item, estado.vp, page.view)) {
        const e = document.createElement('div');
        e.className = 'hl'; e.dataset.id = item.id;
        if (item.temNota) e.dataset.nota = '1';
        e.style.left = `${p[0]}%`; e.style.top = `${p[1]}%`; e.style.width = `${p[2]}%`; e.style.height = `${p[3]}%`;
        fragmento.appendChild(e);
      }
    }
    camada.appendChild(fragmento);
    const canvas = div.querySelector(':scope > canvas');
    div.insertBefore(camada, canvas ? canvas.nextSibling : div.firstChild);
    const marcas = montarCamadaDeMarcas(n, itens, estado, page);
    div.appendChild(marcas);
    atualizarRoving();
    if (refoco) {
      const alvo = [...marcas.children].find((c) => c.dataset.tipo === refoco.tipo && c.dataset.id === refoco.id) ?? [...marcas.children].find((c) => c.dataset.id === refoco.id);
      alvo?.focus({ preventScroll: true });
    }
  }

  // Foco por teclado nos destaques (tabindex roving): so UM ponto de foco de destaque fica no Tab (o atual); as setas andam entre eles.
  let focoAtual = null;
  function pontosDeFoco() { return [...paginasEl.querySelectorAll('.marcasLayer > .hlFoco')]; }
  function atualizarRoving() {
    const pontos = pontosDeFoco();
    if (pontos.length === 0) return;
    const escolhido = pontos.find((p) => p.dataset.id === focoAtual) ?? pontos[0];
    for (const p of pontos) p.tabIndex = p === escolhido ? 0 : -1;
  }
  /** Seta/Home/End num ponto de foco: move o foco entre os destaques desenhados (so as paginas montadas). Devolve true se tratou. */
  function teclaNoFoco(e) {
    const alvo = e.target;
    if (!alvo?.classList?.contains('hlFoco') || e.ctrlKey || e.altKey || e.metaKey || e.shiftKey) return false;
    const pontos = pontosDeFoco(), i = pontos.indexOf(alvo);
    let j = i;
    switch (e.key) {
      case 'ArrowDown': case 'ArrowRight': j = Math.min(pontos.length - 1, i + 1); break;
      case 'ArrowUp': case 'ArrowLeft': j = Math.max(0, i - 1); break;
      case 'Home': j = 0; break;
      case 'End': j = pontos.length - 1; break;
      default: return false;
    }
    e.preventDefault();
    if (j !== i) {
      focoAtual = pontos[j].dataset.id;
      atualizarRoving();
      pontos[j].focus();
    }
    return true;
  }
  document.addEventListener('focusin', (e) => {
    const t = e.target;
    if (t?.classList?.contains('hlFoco')) { focoAtual = t.dataset.id; atualizarRoving(); }
  });

  function redesenharTodas() { for (const n of renderizadas.keys()) desenharDestaques(n); }

  function definirDestaques(itens) {
    destaques.clear(); porPagina.clear();
    for (const item of itens) { if (destaques.size >= DESTAQUES_MAX) { destaquesRecusados++; continue; } guardarDestaque(item); }
    redesenharTodas();
  }
  /** Adicionar e atualizar sao a mesma coisa para o viewer (upsert por id): idempotente, e um `atualizar` de id desconhecido nao se perde. */
  function guardarOuAtualizar(item) {
    if (!destaques.has(item.id) && destaques.size >= DESTAQUES_MAX) { destaquesRecusados++; return; }
    const paginaAntiga = guardarDestaque(item);
    desenharDestaques(item.pagina);
    if (paginaAntiga !== undefined && paginaAntiga !== item.pagina) desenharDestaques(paginaAntiga);
  }
  function removerDestaque(id) {
    const item = destaques.get(id);
    if (!item) return;
    destaques.delete(id); porPagina.get(item.pagina)?.delete(id);
    desenharDestaques(item.pagina);
  }

  /** O id do destaque desenhado sob o ponto (coordenadas do viewport), ou null. O ultimo desenhado vence uma sobreposicao. */
  function destaqueNoPonto(x, y) {
    const div = document.elementFromPoint(x, y)?.closest?.('.page');
    const camada = div?.querySelector(':scope > .hlLayer');
    if (!camada) return null;
    for (let i = camada.children.length - 1; i >= 0; i--) {
      const r = camada.children[i].getBoundingClientRect();
      if (x >= r.left && x <= r.right && y >= r.top && y <= r.bottom) return camada.children[i].dataset.id;
    }
    return null;
  }

  // ---------- diagnostico (so com ?diag=1) ----------
  function medir() {
    const heap = performance.memory?.usedJSHeapSize;
    const r = {
      canvases: document.querySelectorAll('canvas').length,
      camadasDeTexto: document.querySelectorAll('.textLayer').length,
      paginasNoDom: divs.length,
      mensagensIgnoradas, violacoesCsp: violacoesDeCsp,
    };
    if (heap !== undefined) r.heapMb = +(heap / 1048576).toFixed(1);
    return r;
  }
  function variancia(canvas) {
    const t = document.createElement('canvas'); t.width = 64; t.height = 64;
    const c = t.getContext('2d'); c.drawImage(canvas, 0, 0, 64, 64);
    const px = c.getImageData(0, 0, 64, 64).data; let soma = 0, soma2 = 0;
    for (let i = 0; i < px.length; i += 4) { const l = 0.299 * px[i] + 0.587 * px[i + 1] + 0.114 * px[i + 2]; soma += l; soma2 += l * l; }
    const n = px.length / 4, media = soma / n;
    return soma2 / n - media * media;
  }
  function relatarPrimeiroTexto(canvas) {
    if (!diag) return;
    emitir('diagnostico', { evento: 'primeiroTexto', ms: +(performance.now() - abertoEm).toFixed(1), ...medir(), varianciaPrimeiraPagina: +variancia(canvas).toFixed(3) });
  }

  return {
    abrir, fechar, irParaPagina, definirZoom, paginaRelativa, modoDeZoom: () => modo, definirRotacao, definirPreferencias: aplicarPreferencias,
    posicao: dadosDePosicao,
    /** Para a busca (E5-4): total de paginas do documento aberto e as que estao com a camada de texto pronta agora. */
    totalDePaginas: () => total,
    paginasProntas: () => divs.flatMap((d, i) => (d.dataset.pronta === '1' && d.querySelector('.textLayer') ? [i + 1] : [])),
    /**
     * Para a selecao (E4-1): geometria da pagina n quando a camada de texto esta PRONTA (montada e completa no DOM), senao null
     * (pagina virtualizada, ainda carregando ou sem camada). `view` e a caixa visivel [x0, y0, x1, y1] em pontos (CropBox interseccao MediaBox).
     */
    geometriaDaPagina(n) {
      const div = divs[n - 1], estado = renderizadas.get(n), page = paginas[n - 1];
      if (!div || !estado?.vp || !page || div.dataset.pronta !== '1' || !div.querySelector('.textLayer')) return null;
      return { div, vp: estado.vp, view: page.view };
    },
    definirDestaques, adicionarDestaque: guardarOuAtualizar, atualizarDestaque: guardarOuAtualizar, removerDestaque, destaqueNoPonto, teclaNoFoco,
    /** Para teste (?diag=1): quantos destaques o viewer guarda, quantos recusou por limite e o que esta desenhado agora. */
    destaquesDiag: () => ({
      guardados: destaques.size, recusados: destaquesRecusados,
      camadas: [...document.querySelectorAll('.hlLayer')].map((c) => ({ pagina: +c.parentElement.dataset.n, retangulos: c.children.length })),
      marcas: [...document.querySelectorAll('.marcasLayer')].map((c) => ({
        pagina: +c.parentElement.dataset.n, pontosDeFoco: c.querySelectorAll('.hlFoco').length, pinos: c.querySelectorAll('.pino').length,
        tabindexZero: c.querySelectorAll('.hlFoco[tabindex="0"]').length,
      })),
    }),
    /** Para teste (?diag=1): geometria (coordenadas de tela) das marcas de cada pagina montada, para provar o alinhamento do pino. */
    marcasDiag: () => [...document.querySelectorAll('.marcasLayer')].map((c) => {
      const pg = c.parentElement, caixa = (e) => { const r = e.getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height }; };
      return {
        pagina: +pg.dataset.n, caixaDaPagina: caixa(pg),
        itens: [...c.querySelectorAll('.hlFoco')].map((f) => {
          const id = f.dataset.id, pino = c.querySelector(`.pino[data-id="${id}"]`);
          return {
            id, foco: caixa(f), pino: pino ? caixa(pino) : null, pinoAria: pino?.getAttribute('aria-label') ?? null, focoAria: f.getAttribute('aria-label'),
            retangulos: [...pg.querySelectorAll('.hlLayer > .hl')].filter((h) => h.dataset.id === id).map(caixa),
          };
        }),
      };
    }),
    contarIgnorada() { mensagensIgnoradas++; },
    medir,
    geometria: () => ({ escala, modo, clientWidth: rolagem.clientWidth, clientHeight: rolagem.clientHeight, scrollWidth: rolagem.scrollWidth, scrollHeight: rolagem.scrollHeight, scrollTop: rolagem.scrollTop, paginaLargura: divs[0]?.offsetWidth ?? 0, paginaAltura: divs[0]?.offsetHeight ?? 0 }),
    // Controle do teste de vazamento (so ?diag=1): fecha SEM loadingTask.destroy() para provar que o teste enxerga o defeito.
    async fecharSemDestroy() {
      geracao++;
      abortador?.abort(); abortador = null;
      observadorDeTamanho?.disconnect(); observador?.disconnect(); cancelarRenders(); intersecao.clear();
      document.querySelectorAll('canvas').forEach((c) => { c.width = 0; c.height = 0; });
      paginasEl.textContent = ''; divs = []; paginas = []; base = []; total = 0; tarefa = null; pdf = null;
      destaques.clear(); porPagina.clear();
    },
    // Consulta de teste: valores de estilo e rotacao de uma pagina montada.
    inspecionarPagina(n) {
      const d = divs[n - 1]; if (!d) return null;
      return {
        escalaTotal: d.style.getPropertyValue('--total-scale-factor'), escala: d.style.getPropertyValue('--scale-factor'),
        arredondaX: d.style.getPropertyValue('--scale-round-x'), arredondaY: d.style.getPropertyValue('--scale-round-y'),
        largura: d.offsetWidth, altura: d.offsetHeight, pronta: d.dataset.pronta === '1', temCanvas: !!d.querySelector('canvas'), temTexto: !!d.querySelector('.textLayer'),
        textoDaPagina: [...d.querySelectorAll('.textLayer span')].map((s) => s.textContent).join(' ').slice(0, 400),
      };
    },
  };
}
