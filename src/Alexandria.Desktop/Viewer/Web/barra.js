// Barra de selecao do viewer (E4-2/E4-3, ARCHITECTURE 3.5 opcao 1, FLUXO estado leitor-selecao): "Destacar Ctrl+H" e "Anotar Ctrl+J". E HTML
// DENTRO do viewer (nao WPF) por causa do airspace do WebView2: so aqui ela fica colada ao texto e acompanha rolagem e zoom.
// Sem innerHTML e sem eval: so DOM criado por codigo.
//
//  - selecao completa (e so ela) mostra a barra perto do FIM da selecao, dentro da area de leitura;
//  - selecao incompleta mostra um aviso curto no mesmo lugar (sem botao): nada e gravado a partir dela;
//  - sem selecao, Esc (o host manda limparSelecao) ou novo mousedown fora da barra: some;
//  - o clique no botao (ou Enter/Espaco com foco nele) pede `acaoSelecao` ("destacar" ou "anotar"); Ctrl+H e Ctrl+J sao do host
//    (um dono por tecla: protocolo.js ATALHOS).
const SVG = 'http://www.w3.org/2000/svg';
const FOLGA = 8;                 // px entre a barra e a borda da area de leitura / do texto
const TRAVA_DO_CLIQUE_MS = 700;  // dois cliques seguidos pedem uma gravacao so (o host ainda e idempotente)

export const TEXTO_DO_AVISO = 'Selecione até 2 páginas por vez';

function criar(tag, classe, texto) {
  const e = document.createElement(tag);
  if (classe) e.className = classe;
  if (texto !== undefined) e.textContent = texto;
  return e;
}

function icone(tipo) {
  const svg = document.createElementNS(SVG, 'svg');
  svg.setAttribute('viewBox', '0 0 16 16'); svg.setAttribute('aria-hidden', 'true'); svg.setAttribute('focusable', 'false');
  if (tipo === 'nota') {
    // O icone "nota" do desenho (prototipo.html, i-nota), em 18x18.
    svg.setAttribute('viewBox', '0 0 18 18');
    const folha = document.createElementNS(SVG, 'path');
    folha.setAttribute('d', 'M3.5 2.5h11v9l-4 4h-7zM10.5 15.5v-4h4M6 6h6M6 9h4');
    folha.setAttribute('fill', 'none'); folha.setAttribute('stroke', 'currentColor'); folha.setAttribute('stroke-width', '1.4'); folha.setAttribute('stroke-linejoin', 'round');
    svg.append(folha);
    return svg;
  }
  const caneta = document.createElementNS(SVG, 'path');
  caneta.setAttribute('d', 'M10.5 2.5l3 3-6.8 6.8-3.4.4.4-3.4z');
  caneta.setAttribute('fill', 'none'); caneta.setAttribute('stroke', 'currentColor'); caneta.setAttribute('stroke-width', '1.4'); caneta.setAttribute('stroke-linejoin', 'round');
  const traco = document.createElementNS(SVG, 'path');
  traco.setAttribute('d', 'M2 14.5h12'); traco.setAttribute('stroke', 'currentColor'); traco.setAttribute('stroke-width', '1.4'); traco.setAttribute('stroke-linecap', 'round');
  svg.append(caneta, traco);
  return svg;
}

/**
 * @param {object} o
 * @param {HTMLElement} o.rolagem  area de leitura (define a janela dentro da qual a barra fica)
 * @param {() => object} o.calcularSelecao  descricao FRESCA da selecao (selecao.calcularAgora)
 * @param {(acao: 'destacar' | 'anotar', dados: object) => void} o.aoAcionar  chamado com a selecao completa no momento do clique
 */
export function criarBarraDeSelecao({ rolagem, calcularSelecao, aoAcionar }) {
  const barra = criar('div', 'selbar');
  barra.id = 'barraSelecao'; barra.hidden = true;
  barra.setAttribute('role', 'toolbar'); barra.setAttribute('aria-label', 'Seleção');
  const botao = criar('button', 'selbar-acao');
  botao.type = 'button'; botao.setAttribute('aria-keyshortcuts', 'Control+H');
  botao.append(icone('destaque'), document.createTextNode('Destacar'), criar('kbd', '', 'Ctrl+H'));
  const botaoAnotar = criar('button', 'selbar-acao');
  botaoAnotar.type = 'button'; botaoAnotar.setAttribute('aria-keyshortcuts', 'Control+J');
  botaoAnotar.append(icone('nota'), document.createTextNode('Anotar'), criar('kbd', '', 'Ctrl+J'));
  barra.append(botao, botaoAnotar);

  // Regiao viva (status, polite): o aviso curto da selecao incompleta. Existe sempre; so o texto entra e sai.
  const aviso = criar('div', 'selaviso');
  aviso.id = 'avisoSelecao'; aviso.setAttribute('role', 'status'); aviso.setAttribute('aria-live', 'polite');
  document.body.append(barra, aviso);

  let botaoDoMousePressionado = false, ocupadoAte = 0, quadro = 0, modo = 'nenhum';   // 'nenhum' | 'barra' | 'aviso'
  let ultimoTemSelecao = false;

  function ocultar() {
    const tinhaFoco = barra.contains(document.activeElement);
    barra.hidden = true; aviso.textContent = ''; aviso.classList.remove('visivel'); modo = 'nenhum';
    if (tinhaFoco) { rolagem.classList.add('semAnel'); rolagem.focus({ preventScroll: true }); }
  }

  /** Retangulo (tela) do ultimo caractere da selecao, ou null. Nunca a caixa de um contêiner inteiro. */
  function retanguloDoFim() {
    const sel = document.getSelection();
    if (!sel || sel.rangeCount === 0 || sel.isCollapsed) return null;
    const faixa = sel.getRangeAt(0);
    const no = faixa.endContainer, fim = faixa.endOffset;
    if (no.nodeType === Node.TEXT_NODE && no.data.length > 0) {
      const r = document.createRange();
      const antes = fim > 0;
      r.setStart(no, antes ? fim - 1 : 0); r.setEnd(no, antes ? fim : 1);
      const c = [...r.getClientRects()].filter((x) => x.height > 0).pop();
      if (c) return c;
    }
    // Fim fora de um texto (triplo clique, fim em contêiner): o ultimo retangulo "de linha" (descarta caixas altas de contêiner).
    const linhas = [...faixa.getClientRects()].filter((x) => x.width > 0 && x.height > 0 && x.height < 120);
    return linhas.length ? linhas[linhas.length - 1] : null;
  }

  function posicionar() {
    quadro = 0;
    if (modo === 'nenhum') return;
    const fim = retanguloDoFim();
    const area = rolagem.getBoundingClientRect();
    const limite = { esq: area.left, dir: area.left + rolagem.clientWidth, topo: area.top, base: area.top + rolagem.clientHeight };
    if (!fim || fim.bottom < limite.topo || fim.top > limite.base) {
      barra.hidden = true;
      if (modo !== 'aviso') { aviso.classList.remove('visivel'); return; }          // a barra de botoes volta quando o fim voltar
      // O aviso NAO some com o fim fora da tela (Ctrl+A, selecao de varias paginas): e o unico sinal de que Destacar/Anotar nao gravam.
      // Fica colado na borda da area de leitura, do lado em que o fim da selecao esta.
      aviso.classList.add('visivel');
      const acima = !!fim && fim.bottom < limite.topo;
      const largura = aviso.offsetWidth, altura = aviso.offsetHeight;
      aviso.style.left = `${Math.round(Math.max(limite.esq + FOLGA, limite.dir - largura - FOLGA))}px`;
      aviso.style.top = `${Math.round(acima ? limite.topo + FOLGA : limite.base - altura - FOLGA)}px`;
      return;
    }
    const alvo = modo === 'barra' ? barra : aviso;
    if (modo === 'barra') { barra.hidden = false; } else { aviso.classList.add('visivel'); }
    const largura = alvo.offsetWidth, altura = alvo.offsetHeight;
    let esq = fim.right - largura;
    esq = Math.max(limite.esq + FOLGA, Math.min(esq, limite.dir - largura - FOLGA));
    let topo = fim.bottom + FOLGA;
    if (topo + altura > limite.base - FOLGA) topo = fim.top - altura - FOLGA;       // sem espaco abaixo: acima do texto
    topo = Math.max(limite.topo + FOLGA, Math.min(topo, limite.base - altura - FOLGA));
    alvo.style.left = `${Math.round(esq)}px`; alvo.style.top = `${Math.round(topo)}px`;
  }
  function agendarPosicao() { if (!quadro && modo !== 'nenhum') quadro = requestAnimationFrame(posicionar); }

  /** Chamado a cada avaliacao da selecao (selecao.js), ja com o que o viewer mandou ao host. */
  function aoAvaliar(dados) {
    ultimoTemSelecao = !!dados.temSelecao;
    if (!dados.temSelecao) { ocultar(); return; }
    if (botaoDoMousePressionado) return;                                              // ainda arrastando: so ao soltar
    if (dados.incompleta) {
      barra.hidden = true; modo = 'aviso';
      if (aviso.textContent !== TEXTO_DO_AVISO) aviso.textContent = TEXTO_DO_AVISO;
    } else {
      aviso.textContent = ''; aviso.classList.remove('visivel'); modo = 'barra';
    }
    posicionar();
  }

  function acionar(acao) {
    const agora = performance.now();
    if (agora < ocupadoAte) return;
    const dados = calcularSelecao();
    if (!dados.temSelecao || dados.incompleta) return;                                // nunca grava incompleta
    ocupadoAte = agora + TRAVA_DO_CLIQUE_MS;
    aoAcionar(acao, dados);
  }

  // O botao nao rouba a selecao nem o foco do texto ao ser clicado com o mouse.
  barra.addEventListener('mousedown', (e) => e.preventDefault());
  botao.addEventListener('click', () => acionar('destacar'));
  botaoAnotar.addEventListener('click', () => acionar('anotar'));

  document.addEventListener('mousedown', (e) => {
    if (e.button !== 0) return;
    if (barra.contains(e.target)) return;
    botaoDoMousePressionado = true;
    if (modo !== 'nenhum') ocultar();                                                   // nova selecao a caminho
  }, true);
  const soltou = () => { botaoDoMousePressionado = false; };
  window.addEventListener('mouseup', soltou, true);
  window.addEventListener('blur', soltou);
  document.addEventListener('mousemove', (e) => { if (e.buttons === 0) botaoDoMousePressionado = false; }, { passive: true });
  rolagem.addEventListener('scroll', agendarPosicao, { passive: true });
  window.addEventListener('resize', agendarPosicao);

  return {
    aoAvaliar,
    ocultar() { botaoDoMousePressionado = false; ocultar(); },
    /** Para teste (?diag=1): o que a barra mostra agora. `avisoVisivel` = o aviso esta a vista (a regiao viva existe sempre, so a opacidade a esconde). */
    estado: () => ({ modo, visivel: !barra.hidden, aviso: aviso.textContent, avisoVisivel: aviso.classList.contains('visivel') && aviso.textContent !== '', temSelecao: ultimoTemSelecao }),
  };
}
