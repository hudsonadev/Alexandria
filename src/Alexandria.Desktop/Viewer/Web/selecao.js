// Selecao de texto do viewer (E4-1, ARCHITECTURE 3.2 e 3.4): observa a selecao do usuario na camada de texto do PDF.js e manda ao
// host `selecaoMudou` com, POR PAGINA, os retangulos das linhas selecionadas (normalizados em [0,1], espaco da pagina sem rotacao)
// e a citacao. Nao grava nada e nao decide regras: so descreve a selecao e diz se esta `incompleta` (o host nunca grava incompleta).
//
// Regras (opcao A da selecao longa, ARCHITECTURE 3.6 / 7(h)):
//  - no maximo 2 paginas; 3 ou mais (pelas pontas da selecao) => incompleta=true, e so as pontas sao descritas;
//  - pagina da selecao sem camada de texto pronta (virtualizada, ainda carregando, removida) => incompleta=true;
//  - mais de 500 retangulos (ou citacao acima do limite) numa pagina => descreve os primeiros e incompleta=true (nunca em silencio);
//  - selecao colapsada, fora das paginas ou sem texto (PDF escaneado) => temSelecao=false (e, se antes havia, UM evento avisando);
//  - texto inclinado ou vertical (E4-5, ARCHITECTURE 3.7): o retangulo e a CAIXA ENVOLVENTE alinhada aos eixos de cada trecho (a que o proprio
//    navegador da para o span girado), geometria v1 inalterada; retangulos de direcoes diferentes nunca se juntam (geometria.js, classeDaDirecao);
//  - fronteira da selecao FORA das paginas (Ctrl+A: o Range comeca antes da primeira e termina depois da ultima) vale como "antes da
//    pagina 1" / "depois da ultima": a selecao toca todas as paginas (3 ou mais => incompleta). Nunca vira uma selecao de 1 pagina;
//  - selecao incompleta em que nenhuma ponta tem camada de texto pronta => temSelecao=true, paginas=[] e incompleta=true (o aviso
//    aparece mesmo assim: sem perda silenciosa). E reavaliada quando uma camada de texto fica pronta ou e descartada (`reavaliar`).
import { SELECAO_PAGINAS_MAX, SELECAO_RETANGULOS_MAX, SELECAO_CITACAO_MAX, validarSelecaoMudou } from './protocolo.js';
import { normalizarCantos, mesclarPorLinha, separadorDaCitacao, limparCitacao, classeDaDirecao, RUIDO_MINIMO_PX } from './geometria.js';

const ATRASO_MS = 100;   // debounce curto: durante o arrastar so a pausa (ou soltar o botao) dispara o calculo

const VAZIA = Object.freeze({ temSelecao: false, paginas: [], incompleta: false });

export function criarSelecao({ paginasEl, geometriaDaPagina, emitir, aoAvaliar }) {
  let temporizador = null;
  let ultimaAssinatura = null;      // JSON do ultimo estado enviado com selecao (para nao repetir)
  let haSelecaoEnviada = false;     // o host acha que ha selecao?
  const contagem = { emitidas: 0, descartadas: 0 };

  document.addEventListener('selectionchange', agendar);
  // Soltar o botao fecha o arrastar: calcula sem esperar o debounce (a selecao ja assentou no proximo ciclo).
  document.addEventListener('mouseup', () => { setTimeout(avaliarAgora, 0); }, true);

  function agendar() {
    if (temporizador !== null) clearTimeout(temporizador);
    temporizador = setTimeout(avaliarAgora, ATRASO_MS);
  }

  /** Pagina (1-based) do ponto de uma fronteira do Range, ou null se o ponto esta fora das paginas. */
  function paginaDoPonto(no, deslocamento, ehFim) {
    let el = no.nodeType === Node.ELEMENT_NODE ? no : no.parentElement;
    let pagina = el?.closest('.page');
    if (pagina) return +pagina.dataset.n;
    if (no.nodeType === Node.ELEMENT_NODE && paginasEl.contains(no)) {
      // Fronteira no proprio contêiner das paginas: vale a pagina vizinha (o fim olha para tras).
      const filho = no.childNodes[ehFim ? Math.min(deslocamento, no.childNodes.length) - 1 : deslocamento];
      el = filho?.nodeType === Node.ELEMENT_NODE ? filho : filho?.parentElement;
      pagina = el?.closest('.page');
      if (pagina) return +pagina.dataset.n;
    }
    return null;
  }

  /** Onde a fronteira cai em relacao ao contêiner das paginas: -1 antes de todas, 0 dentro, 1 depois de todas. */
  function ladoDoPonto(no, deslocamento) {
    try {
      const todas = document.createRange();
      todas.selectNodeContents(paginasEl);
      return todas.comparePoint(no, deslocamento);
    } catch { return 0; }
  }

  /**
   * Direcao do span que guarda o texto (E4-5). A transformacao do proprio span esta no espaco da pagina SEM rotacao (a camada de texto inteira
   * e que gira com o /Rotate e a rotacao do usuario), entao a CLASSE de mescla sai so dela. Para decidir se dois trechos seguem na mesma linha
   * a comparacao e na tela: la o angulo e o do span mais o da camada. Para o texto horizontal (o caso comum) a classe e 'h' e nada muda.
   * Tamanhos em px de tela (comprimento e altura do span, centro) e o corpo em pontos (para a folga da mescla).
   */
  function direcaoDoSpan(no, ptPorPx) {
    const span = no.parentElement;
    if (!span) return null;
    const angulo = (el) => {
      try { const m = new DOMMatrix(getComputedStyle(el).transform); return { g: Math.atan2(m.b, m.a) * 180 / Math.PI, a: m.a, b: m.b, c: m.c, d: m.d }; } catch { return { g: 0, a: 1, b: 0, c: 0, d: 1 }; }
    };
    const doSpan = angulo(span), daCamada = angulo(span.closest('.textLayer') ?? span);
    const caixa = span.getBoundingClientRect();
    const altura = span.offsetHeight * Math.hypot(doSpan.c, doSpan.d);
    return {
      classe: classeDaDirecao(doSpan.g), graus: doSpan.g + daCamada.g, cx: (caixa.left + caixa.right) / 2, cy: (caixa.top + caixa.bottom) / 2,
      comprimento: span.offsetWidth * Math.hypot(doSpan.a, doSpan.b), altura, corpoPt: altura * ptPorPx,
    };
  }

  /** Le o que a selecao cobre numa pagina: retangulos normalizados (ja mesclados por linha) e citacao. */
  function lerPagina(faixa, g) {
    const camada = g.div.querySelector('.textLayer');
    if (!camada) return null;
    const caixaPx = g.div.getBoundingClientRect();
    if (!(caixaPx.width > 0) || !(caixaPx.height > 0)) return null;
    const sx = g.vp.width / caixaPx.width, sy = g.vp.height / caixaPx.height;
    const larguraPt = g.view[2] - g.view[0], alturaPt = g.view[3] - g.view[1];
    const paraPdf = (px, py) => g.vp.convertToPdfPoint(px, py);
    const ptPorPx = sx / (g.vp.scale || 1);
    const sub = document.createRange();
    const andador = document.createTreeWalker(camada, NodeFilter.SHOW_TEXT);
    const brutos = [], partes = [];

    for (let no = andador.nextNode(); no; no = andador.nextNode()) {
      if (!faixa.intersectsNode(no)) continue;
      const ini = no === faixa.startContainer ? faixa.startOffset : 0;
      const fim = no === faixa.endContainer ? faixa.endOffset : no.data.length;
      if (fim <= ini) continue;
      sub.setStart(no, ini); sub.setEnd(no, fim);
      let caixaDaParte = null;
      const dir = direcaoDoSpan(no, ptPorPx);
      for (const c of sub.getClientRects()) {
        if (c.width < RUIDO_MINIMO_PX || c.height < RUIDO_MINIMO_PX) continue;
        const r = normalizarCantos(
          [(c.left - caixaPx.left) * sx, (c.top - caixaPx.top) * sy],
          [(c.right - caixaPx.left) * sx, (c.bottom - caixaPx.top) * sy], paraPdf, g.view);
        if (!r) continue;
        if (dir) { r.classe = dir.classe; r.corpo = dir.corpoPt; }
        brutos.push(r);
        caixaDaParte = caixaDaParte
          ? { x0: Math.min(caixaDaParte.x0, r.x0 * larguraPt), y0: Math.min(caixaDaParte.y0, r.y0 * alturaPt), x1: Math.max(caixaDaParte.x1, r.x1 * larguraPt), y1: Math.max(caixaDaParte.y1, r.y1 * alturaPt) }
          : { x0: r.x0 * larguraPt, y0: r.y0 * alturaPt, x1: r.x1 * larguraPt, y1: r.y1 * alturaPt };
      }
      partes.push({ texto: no.data.slice(ini, fim), caixa: caixaDaParte, dir });
    }

    let texto = '';
    for (let i = 0; i < partes.length; i++) texto += (i > 0 ? separadorDaCitacao(partes[i - 1], partes[i]) : '') + partes[i].texto;
    let citacao = limparCitacao(texto);
    let retangulos = mesclarPorLinha(brutos, larguraPt, alturaPt);
    if (!citacao || retangulos.length === 0) return { vazia: true };

    let truncou = false;
    if (retangulos.length > SELECAO_RETANGULOS_MAX) { retangulos = retangulos.slice(0, SELECAO_RETANGULOS_MAX); truncou = true; }
    if (citacao.length > SELECAO_CITACAO_MAX) { citacao = limparCitacao(citacao.slice(0, SELECAO_CITACAO_MAX)); truncou = true; }
    return { vazia: false, truncou, retangulos: retangulos.map((r) => [r.x0, r.y0, r.x1, r.y1]), citacao };
  }

  /** Pagina da fronteira: { n, fora } (fora = a fronteira esta antes/depois de todas as paginas), ou null se nao da para saber. */
  function pontoDaFronteira(no, deslocamento, ehFim, total) {
    const n = paginaDoPonto(no, deslocamento, ehFim);
    if (n !== null) return { n, fora: false };
    const lado = ladoDoPonto(no, deslocamento);
    if (lado < 0) return { n: 1, fora: true };
    if (lado > 0) return { n: total, fora: true };
    return null;
  }

  function calcular() {
    const sel = document.getSelection();
    if (!sel || sel.rangeCount === 0 || sel.isCollapsed) return VAZIA;
    const faixa = sel.getRangeAt(0);
    if (faixa.collapsed) return VAZIA;
    const total = paginasEl.children.length;
    if (total === 0) return VAZIA;
    const a = pontoDaFronteira(faixa.startContainer, faixa.startOffset, false, total);
    const b = pontoDaFronteira(faixa.endContainer, faixa.endOffset, true, total);
    if (a === null && b === null) return VAZIA;
    const primeira = Math.min((a ?? b).n, (b ?? a).n), ultima = Math.max((a ?? b).n, (b ?? a).n);

    // Contar as paginas tocadas ANTES de ler qualquer retangulo: so as pontas sao lidas, qualquer que seja o tamanho da selecao.
    let incompleta = ultima - primeira + 1 > SELECAO_PAGINAS_MAX || a === null || b === null;   // fronteira desconhecida: nao afirma "completa"
    const alvos = primeira === ultima ? [primeira] : [primeira, ultima];
    const paginas = [];
    for (const n of alvos) {
      const g = geometriaDaPagina(n);
      const pagina = g ? lerPagina(faixa, g) : null;
      if (!pagina) { incompleta = true; continue; }          // sem camada de texto pronta: nao da para descrever
      if (pagina.vazia) continue;                            // pagina da ponta sem nada selecionado
      if (pagina.truncou) incompleta = true;
      paginas.push({ pagina: n, retangulos: pagina.retangulos, citacao: pagina.citacao });
    }
    // Nenhuma ponta descrita: se foi por falta de camada de texto, o aviso ainda e devido (temSelecao com incompleta e sem paginas).
    if (paginas.length === 0) return incompleta ? { temSelecao: true, paginas: [], incompleta: true } : VAZIA;
    // Duas paginas descritas mas nao adjacentes (a do meio nao existe na selecao de 2): so pode ser incompleta.
    if (paginas.length === 2 && paginas[1].pagina - paginas[0].pagina !== 1) incompleta = true;
    return { temSelecao: true, paginas, incompleta };
  }

  function avaliarAgora() {
    if (temporizador !== null) { clearTimeout(temporizador); temporizador = null; }
    const dados = calcular();
    try { aoAvaliar?.(dados); } catch (e) { console.error('barra de selecao', e?.name); }   // a barra (E4-2) nunca derruba a selecao
    if (!dados.temSelecao) {
      if (haSelecaoEnviada) { haSelecaoEnviada = false; ultimaAssinatura = null; enviar(dados); }
      return;
    }
    const assinatura = JSON.stringify(dados);
    if (assinatura === ultimaAssinatura) return;
    ultimaAssinatura = assinatura; haSelecaoEnviada = true;
    enviar(dados);
  }

  function enviar(dados) {
    const v = validarSelecaoMudou(dados);
    if (!v.ok) { contagem.descartadas++; console.warn('selecao descartada:', v.motivo); return; }
    contagem.emitidas++;
    emitir('selecaoMudou', dados);
  }

  return {
    /** Comando `limparSelecao`: tira a selecao do documento e avisa o host na hora. */
    limpar() { document.getSelection()?.removeAllRanges(); avaliarAgora(); },
    /** Ao abrir ou fechar um documento: esquece o que foi enviado, sem avisar (o host zera a selecao por conta propria). */
    reiniciar() {
      // Tira tambem a selecao do documento: uma selecao feita por Ctrl+A tem pontas no corpo da pagina (fora das paginas) e sobreviveria
      // ao documento antigo, passando a cobrir o novo (e um novo arraste sobre ela viraria "arrastar o texto selecionado").
      document.getSelection()?.removeAllRanges();
      if (temporizador !== null) { clearTimeout(temporizador); temporizador = null; }
      ultimaAssinatura = null; haSelecaoEnviada = false;
    },
    avaliarAgora,
    /** Uma camada de texto ficou pronta ou foi descartada: se ha selecao, a descricao dela pode ter mudado (sem evento de selecao). */
    reavaliar() { const sel = document.getSelection(); if (haSelecaoEnviada || (sel && !sel.isCollapsed)) agendar(); },
    /** A descricao da selecao de agora, SEM enviar nada ao host (a barra pede isto no clique para nunca usar dado velho). */
    calcularAgora: () => calcular(),
    contagem: () => ({ ...contagem }),
  };
}
