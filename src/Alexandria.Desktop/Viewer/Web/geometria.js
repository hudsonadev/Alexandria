// Geometria pura da selecao (E4-1, ARCHITECTURE 3.4): sem DOM e sem PDF.js, para ser conferida isoladamente.
// Espaco normalizado = a caixa visivel da pagina SEM rotacao (CropBox interseccao MediaBox), origem no canto superior esquerdo,
// x e y em [0,1]. O mesmo retangulo vale em qualquer zoom e com qualquer /Rotate ou rotacao do usuario.

/** Retangulo menor que isto (px do ecra) e ruido da camada de texto (espaco no fim da linha, no vazio). */
export const RUIDO_MINIMO_PX = 0.5;
/** Dois trechos da mesma linha se juntam se a lacuna for no maximo esta fracao da menor altura (um espaco ocupa ~0,25 da altura). */
export const LACUNA_MAXIMA_DA_LINHA = 0.75;
/** Dois retangulos estao na mesma linha se a sobreposicao vertical for pelo menos esta fracao da menor altura. */
export const SOBREPOSICAO_MINIMA_DA_LINHA = 0.5;
/** Texto cuja direcao difere de um eixo por no maximo isto (graus) conta como horizontal ou vertical; alem disso e inclinado (E4-5). */
export const DESVIO_DE_EIXO_GRAUS = 2;
/** Direcoes inclinadas se agrupam em classes de ate isto (graus): so trechos da mesma classe se juntam. */
export const PASSO_DA_CLASSE_INCLINADA = 3;
/** Casas decimais do que vai ao host (1e-6 de pagina = 0,0008 pt numa pagina A4). */
export const CASAS = 6;

const limitar01 = (v) => Math.max(0, Math.min(1, v));
const arredondar = (v) => +v.toFixed(CASAS);

/**
 * Converte dois cantos opostos, dados em pixels do viewport da pagina EXIBIDA (px/py), para o espaco normalizado sem rotacao.
 * `paraPdf(px, py)` e viewport.convertToPdfPoint; `caixa` e a view [x0, y0, x1, y1] da pagina em pontos (CropBox interseccao MediaBox).
 * Devolve { x0, y0, x1, y1 } ordenado e preso a [0,1], ou null se o resultado nao tiver area.
 */
export function normalizarCantos(a, b, paraPdf, caixa) {
  const largura = caixa[2] - caixa[0], altura = caixa[3] - caixa[1];
  if (!(largura > 0) || !(altura > 0)) return null;
  const pa = paraPdf(a[0], a[1]), pb = paraPdf(b[0], b[1]);
  const ua = (pa[0] - caixa[0]) / largura, ub = (pb[0] - caixa[0]) / largura;
  const va = (caixa[3] - pa[1]) / altura, vb = (caixa[3] - pb[1]) / altura;
  if (![ua, ub, va, vb].every(Number.isFinite)) return null;
  const r = { x0: limitar01(Math.min(ua, ub)), y0: limitar01(Math.min(va, vb)), x1: limitar01(Math.max(ua, ub)), y1: limitar01(Math.max(va, vb)) };
  return r.x0 < r.x1 && r.y0 < r.y1 ? r : null;
}

/**
 * Classe de mescla de uma direcao de texto (graus, no espaco da pagina SEM rotacao; o sentido do texto nao importa, so o eixo):
 * 'h' horizontal, 'v' vertical, ou 'i<n>' inclinado (n = grau arredondado a PASSO_DA_CLASSE_INCLINADA). Retangulos de classes diferentes
 * NUNCA se juntam: uma caixa envolvente de texto inclinado cobre muito mais que o texto e engoliria as linhas horizontais ao lado.
 */
export function classeDaDirecao(graus) {
  if (!Number.isFinite(graus)) return 'h';
  const g = ((graus % 180) + 180) % 180;
  if (g <= DESVIO_DE_EIXO_GRAUS || g >= 180 - DESVIO_DE_EIXO_GRAUS) return 'h';
  if (Math.abs(g - 90) <= DESVIO_DE_EIXO_GRAUS) return 'v';
  return `i${(Math.round(g / PASSO_DA_CLASSE_INCLINADA) * PASSO_DA_CLASSE_INCLINADA) % 180}`;
}

/**
 * Junta retangulos que sao do mesmo trecho de texto (ruido de varios spans por linha). Entrada e saida em coordenadas normalizadas; as
 * decisoes usam pontos (largura e altura da caixa da pagina) porque x e y normalizados tem escalas diferentes.
 * Cada retangulo de entrada pode trazer `classe` (classeDaDirecao; sem ela, 'h') e `corpo` (altura da linha de texto, em pontos).
 *  - 'h': linhas horizontais (o algoritmo do E4-1, inalterado);
 *  - 'v': o mesmo algoritmo com os eixos trocados (colunas);
 *  - inclinado: componentes conexos de caixas que se tocam (folga de 0,75 do corpo): um paragrafo inclinado vira UM retangulo, duas
 *    linhas inclinadas distantes continuam duas.
 * A saida e a caixa envolvente alinhada aos eixos de cada grupo (sem classe).
 */
export function mesclarPorLinha(retangulos, larguraPt, alturaPt) {
  const porClasse = new Map();
  for (const r of retangulos) {
    const c = r.classe ?? 'h';
    if (!porClasse.has(c)) porClasse.set(c, []);
    porClasse.get(c).push(r);
  }
  if (porClasse.size <= 1 && (porClasse.size === 0 || porClasse.has('h'))) return mesclarHorizontais(retangulos, larguraPt, alturaPt);
  const saida = [];
  for (const [classe, lista] of porClasse) {
    if (classe === 'h') saida.push(...mesclarHorizontais(lista, larguraPt, alturaPt));
    else if (classe === 'v') {
      const girados = lista.map((r) => ({ x0: r.y0, y0: r.x0, x1: r.y1, y1: r.x1 }));
      for (const r of mesclarHorizontais(girados, alturaPt, larguraPt)) saida.push({ x0: r.y0, y0: r.x0, x1: r.y1, y1: r.x1 });
    } else saida.push(...mesclarInclinados(lista, larguraPt, alturaPt));
  }
  saida.sort((p, q) => ((p.y0 + p.y1) - (q.y0 + q.y1)) || (p.x0 - q.x0));
  return saida;
}

/** Retangulos inclinados: componentes conexos das caixas que se tocam; cada componente vira a sua caixa envolvente. */
function mesclarInclinados(retangulos, larguraPt, alturaPt) {
  const itens = retangulos
    .map((r) => ({ x0: r.x0 * larguraPt, x1: r.x1 * larguraPt, y0: r.y0 * alturaPt, y1: r.y1 * alturaPt, corpo: r.corpo > 0 ? r.corpo : 0 }))
    .filter((r) => r.x1 > r.x0 && r.y1 > r.y0)
    .sort((p, q) => p.x0 - q.x0);
  const pai = itens.map((_, i) => i);
  const raiz = (i) => { while (pai[i] !== i) { pai[i] = pai[pai[i]]; i = pai[i]; } return i; };
  const folgaMaxima = LACUNA_MAXIMA_DA_LINHA * itens.reduce((m, r) => Math.max(m, r.corpo), 0);
  for (let i = 0; i < itens.length; i++) {
    for (let j = i + 1; j < itens.length && itens[j].x0 <= itens[i].x1 + folgaMaxima; j++) {
      const a = itens[i], b = itens[j];
      const folga = LACUNA_MAXIMA_DA_LINHA * Math.min(a.corpo || b.corpo, b.corpo || a.corpo);
      if (b.x0 <= a.x1 + folga && Math.min(a.y1, b.y1) + folga >= Math.max(a.y0, b.y0)) pai[raiz(j)] = raiz(i);
    }
  }
  const grupos = new Map();
  for (let i = 0; i < itens.length; i++) {
    const g = grupos.get(raiz(i));
    const r = itens[i];
    if (!g) grupos.set(raiz(i), { x0: r.x0, y0: r.y0, x1: r.x1, y1: r.y1 });
    else { g.x0 = Math.min(g.x0, r.x0); g.y0 = Math.min(g.y0, r.y0); g.x1 = Math.max(g.x1, r.x1); g.y1 = Math.max(g.y1, r.y1); }
  }
  const resultado = [];
  for (const r of grupos.values()) {
    const n = { x0: arredondar(limitar01(r.x0 / larguraPt)), y0: arredondar(limitar01(r.y0 / alturaPt)), x1: arredondar(limitar01(r.x1 / larguraPt)), y1: arredondar(limitar01(r.y1 / alturaPt)) };
    if (n.x0 < n.x1 && n.y0 < n.y1) resultado.push(n);
  }
  return resultado;
}

function mesclarHorizontais(retangulos, larguraPt, alturaPt) {
  const itens = retangulos
    .map((r) => ({ x0: r.x0 * larguraPt, x1: r.x1 * larguraPt, y0: r.y0 * alturaPt, y1: r.y1 * alturaPt }))
    .filter((r) => r.x1 > r.x0 && r.y1 > r.y0);
  itens.sort((p, q) => (p.y0 + p.y1) - (q.y0 + q.y1));

  const linhas = [];
  for (const r of itens) {
    let alvo = null;
    for (let i = linhas.length - 1; i >= 0 && i >= linhas.length - 3; i--) {
      const l = linhas[i];
      const sobreposicao = Math.min(r.y1, l.y1) - Math.max(r.y0, l.y0);
      if (sobreposicao >= SOBREPOSICAO_MINIMA_DA_LINHA * Math.min(r.y1 - r.y0, l.y1 - l.y0)) { alvo = l; break; }
    }
    if (alvo) { alvo.y0 = Math.min(alvo.y0, r.y0); alvo.y1 = Math.max(alvo.y1, r.y1); alvo.itens.push(r); }
    else linhas.push({ y0: r.y0, y1: r.y1, itens: [r] });
  }
  linhas.sort((p, q) => (p.y0 + p.y1) - (q.y0 + q.y1));

  const saida = [];
  for (const linha of linhas) {
    linha.itens.sort((p, q) => p.x0 - q.x0);
    let atual = { ...linha.itens[0] };
    for (let i = 1; i < linha.itens.length; i++) {
      const r = linha.itens[i];
      const lacuna = r.x0 - atual.x1;
      if (lacuna <= LACUNA_MAXIMA_DA_LINHA * Math.min(atual.y1 - atual.y0, r.y1 - r.y0)) {
        atual.x1 = Math.max(atual.x1, r.x1); atual.y0 = Math.min(atual.y0, r.y0); atual.y1 = Math.max(atual.y1, r.y1);
      } else { saida.push(atual); atual = { ...r }; }
    }
    saida.push(atual);
  }

  const resultado = [];
  for (const r of saida) {
    const n = { x0: arredondar(limitar01(r.x0 / larguraPt)), y0: arredondar(limitar01(r.y0 / alturaPt)), x1: arredondar(limitar01(r.x1 / larguraPt)), y1: arredondar(limitar01(r.y1 / alturaPt)) };
    if (n.x0 < n.x1 && n.y0 < n.y1) resultado.push(n);
  }
  return resultado;
}

/**
 * Separador entre dois trechos consecutivos da citacao: nada se ja ha espaco ou se estao colados; espaco se mudou de linha ou ha lacuna.
 * Trechos girados (vertical ou inclinado, E4-5) trazem `dir` ({ classe, graus, cx, cy, comprimento, altura } em px de tela) e sao
 * comparados no referencial do proprio texto: as caixas na tela de linhas inclinadas se sobrepoem e nao dizem se a linha mudou.
 */
export function separadorDaCitacao(anterior, atual) {
  if (/\s$/u.test(anterior.texto) || /^\s/u.test(atual.texto)) return '';
  if (anterior.dir && atual.dir && (anterior.dir.classe !== 'h' || atual.dir.classe !== 'h')) return separadorDeTextoGirado(anterior.dir, atual.dir);
  if (!anterior.caixa || !atual.caixa) return ' ';
  const a = anterior.caixa, b = atual.caixa;
  const altura = Math.min(a.y1 - a.y0, b.y1 - b.y0);
  const sobreposicao = Math.min(a.y1, b.y1) - Math.max(a.y0, b.y0);
  if (!(altura > 0) || sobreposicao < SOBREPOSICAO_MINIMA_DA_LINHA * altura) return ' ';
  return (b.x0 - a.x1) > 0.15 * altura ? ' ' : '';
}

/** Dois trechos girados: so seguem na mesma linha se tem a mesma classe, estao na mesma altura do texto e a lacuna ao longo dele e pequena. */
function separadorDeTextoGirado(a, b) {
  if (a.classe !== b.classe) return ' ';
  const rad = a.graus * Math.PI / 180;
  const dx = b.cx - a.cx, dy = b.cy - a.cy;
  const ao = dx * Math.cos(rad) + dy * Math.sin(rad), atraves = -dx * Math.sin(rad) + dy * Math.cos(rad);
  const altura = Math.min(a.altura, b.altura);
  if (!(altura > 0) || Math.abs(atraves) > SOBREPOSICAO_MINIMA_DA_LINHA * altura) return ' ';
  const lacuna = Math.abs(ao) - (a.comprimento + b.comprimento) / 2;
  return lacuna > 0.15 * altura ? ' ' : '';
}

/** Citacao limpa: sem controle, espacos colapsados, sem pontas, texto bem formado (sem substituto solto). */
export function limparCitacao(texto) {
  let t = String(texto ?? '').replace(/[\u0000-\u001f\u007f-\u009f]/g, ' ').replace(/\s+/gu, ' ').trim();
  if (typeof t.toWellFormed === 'function') t = t.toWellFormed();
  return t;
}
