// Busca na pagina (E5-4, ARCHITECTURE 3.8): o que e PURO, sem DOM e sem PDF.js, para ser conferido isoladamente.
// O indice (SQLite FTS5) e a AUTORIDADE da contagem; aqui o viewer acha, por melhor esforco, onde contornar na camada de texto.
//
// EQUIVALENCIA com o indice (ARCHITECTURE 4.6 + tokenizador `unicode61 remove_diacritics 2`), regra a regra:
//  - NormalizadorDeTexto.cs: U+00AD e U+FFFE somem e engolem a quebra de linha logo depois; U+FFFD, U+FFFF, nao-caracteres, ZWSP/U+2060/U+FEFF, NUL e
//    demais controles (C0/C1) somem SEM separar a palavra; \t \f \v viram espaco; \r, U+0085, U+2028, U+2029 viram quebra; U+0091-U+0094 viram aspas
//    (separadores); ligaturas U+FB00-U+FB06 viram letras; hifen (U+002D ou U+2010) entre letra e letra MINUSCULA, com quebra de linha no meio, some
//    ("mami-\nfero" = "mamifero"; compostos quebrados na linha tambem se juntam, como no indice).
//  - Dobra v2 (DEC-045): o NormalizadorDeTexto.cs dobra as 11 letras sem decomposicao Unicode (DOBRA_V2 abaixo) ANTES do indice; como o texto do PDF.js
//    NAO passa pelo normalizador do C#, esta tabela as dobra aqui, igual (a paridade e testada contra o C#).
//  - unicode61 remove_diacritics 2: token = sequencia de letras (L*), numeros (N*) e uso privado (Co); o resto separa. Caixa nao conta. O SQLite tira o
//    acento so de letras LATINAS (aqui: NFD, tira as marcas combinantes, so em letra latina); acento de letra grega ou cirilica NAO e tirado (a, e, i
//    com tonos ficam como estao, assim como o i breve e o e trema cirilicos), e e preciso casar assim para contar como o indice.
// DIFERENCAS conhecidas (por isso o painel e a autoridade, R-11): (1) o SQLite trata como acento um conjunto proprio de letras latinas, que pode nao
// coincidir com o do Unicode NFD em letras raras; o indice tambem normaliza o texto em NFC antes, o que aqui nao e feito: grego ou cirilico JA
// decomposto (letra + marca solta) perde a marca aqui e a mantem la; (2) a ordem do texto vem da camada do PDF.js, que pode diferir da do PDFium em
// layouts complexos (colunas, notas), entao a n-esima ocorrencia pode cair numa palavra igual noutro lugar da pagina; (3) um espaco entre palavras que
// o PDF.js nao colocou na camada junta as palavras ("fimdo"); (4) palavra partida em duas linhas SEM hifen nao se junta (nem no indice).

/** Marcas desenhadas por pagina (alem da ocorrencia atual, que sempre e desenhada). Acima disso o viewer para de contornar, em silencio. */
export const MARCAS_POR_PAGINA_MAX = 400;

const LIGADURAS = new Map([[0xFB00, 'ff'], [0xFB01, 'fi'], [0xFB02, 'fl'], [0xFB03, 'ffi'], [0xFB04, 'ffl'], [0xFB05, 'st'], [0xFB06, 'st']]);
/**
 * A dobra v2 do NormalizadorDeTexto.cs (DEC-045), caixa preservada: so estas 11 letras, que o NFD nao decompoe e o SQLite nao dobra sozinho.
 * Espelha NormalizadorDeTexto.Dobrar; a mesma lista esta no teste de paridade (OcorrenciasJsTests). Mudou la, muda aqui.
 */
export const DOBRA_V2 = new Map([['ø', 'o'], ['Ø', 'O'], ['ł', 'l'], ['Ł', 'L'], ['đ', 'd'], ['Đ', 'D'], ['ħ', 'h'], ['Ħ', 'H'], ['ŧ', 't'], ['Ŧ', 'T'], ['ı', 'i']]);
const RE_TOKEN = /^[\p{L}\p{N}\p{Co}]+$/u;
const RE_MARCA = /\p{M}/gu;
const RE_SO_MARCA = /^\p{M}+$/u;
const RE_LATINA = /^\p{Script=Latin}/u;
const RE_LETRA = /^\p{L}/u;
const RE_MINUSCULA = /^\p{Ll}/u;
const RE_ESPACO_SEM_QUEBRA = /[^\S\n]/;

// Tipos de caractere
const SEPARADOR = 0, TRANSPARENTE = 1, TOKEN = 2, QUEBRA = 3;
const cache = new Map();

/** { k, f, letra, minuscula } de um ponto de codigo: k = SEPARADOR | TRANSPARENTE | TOKEN | QUEBRA; f = o texto dobrado (so TOKEN). */
function classe(cp) {
  let c = cache.get(cp);
  if (c) return c;
  c = calcularClasse(cp);
  if (cache.size < 20000) cache.set(cp, c);
  return c;
}

function calcularClasse(cp) {
  const fixa = (k) => ({ k, f: '', letra: false, minuscula: false });
  if ((cp >= 0xD800 && cp <= 0xDFFF) || (cp & 0xFFFE) === 0xFFFE || (cp >= 0xFDD0 && cp <= 0xFDEF)) return fixa(TRANSPARENTE);
  if (cp === 0x0A || cp === 0x0D || cp === 0x85 || cp === 0x2028 || cp === 0x2029) return fixa(QUEBRA);
  if (cp === 0x09 || cp === 0x0B || cp === 0x0C) return fixa(SEPARADOR);
  if (cp >= 0x91 && cp <= 0x94) return fixa(SEPARADOR);
  if (cp < 0x20 || (cp >= 0x7F && cp <= 0x9F)) return fixa(TRANSPARENTE);
  if (cp === 0xAD || cp === 0x200B || cp === 0x2060 || cp === 0xFEFF || cp === 0xFFFD) return fixa(TRANSPARENTE);
  const ligadura = LIGADURAS.get(cp);
  if (ligadura) return { k: TOKEN, f: ligadura, letra: true, minuscula: true };
  const ch = String.fromCodePoint(cp);
  let f;
  if (cp < 0x80) {
    f = ch.toLowerCase();
  } else {
    if (RE_SO_MARCA.test(ch)) return fixa(TRANSPARENTE); // marca combinante solta: o tokenizador a descarta sem separar
    const dobrada = DOBRA_V2.get(ch) ?? ch;
    // So a letra latina perde o acento (como o remove_diacritics 2 do SQLite); grega e cirilica so baixam a caixa.
    f = RE_LATINA.test(dobrada)
      ? dobrada.normalize('NFD').replace(RE_MARCA, '').toLowerCase().normalize('NFD').replace(RE_MARCA, '')
      : dobrada.toLowerCase();
  }
  if (!RE_TOKEN.test(f)) return fixa(SEPARADOR);
  return { k: TOKEN, f, letra: RE_LETRA.test(ch), minuscula: RE_MINUSCULA.test(ch) };
}

/**
 * Tokens do texto, como o indice os veria: [{ t, i, f }], t = o token dobrado (sem acento, minusculo) e [i, f) = o trecho do texto ORIGINAL (UTF-16) que ele cobre.
 * `texto` pode ter '\n' onde a camada de texto tem <br> (fim de linha); e isso que liga as duas metades de uma palavra hifenizada.
 */
export function tokenizar(texto) {
  const tokens = [];
  const n = texto.length;
  let atual = '', ini = -1, fim = -1, ultimaLetra = false;
  const fechar = () => { if (atual !== '') tokens.push({ t: atual, i: ini, f: fim }); atual = ''; };
  for (let p = 0; p < n;) {
    const cp = texto.codePointAt(p), tam = cp > 0xFFFF ? 2 : 1, c = classe(cp);
    if (c.k === TOKEN) {
      if (atual === '') ini = p;
      atual += c.f; fim = p + tam; ultimaLetra = c.letra; p += tam;
    } else if (c.k === TRANSPARENTE) {
      p += tam;
      if (cp === 0xAD || cp === 0xFFFE) p = depoisDaQuebraDeHifen(texto, p);
    } else if ((cp === 0x2D || cp === 0x2010) && atual !== '' && ultimaLetra) {
      const q = depoisDoHifenDeFimDeLinha(texto, p + 1);
      if (q < 0) { fechar(); p += tam; } else p = q;     // hifen de fim de linha: some, a palavra continua na linha seguinte
    } else {
      fechar(); p += tam;
    }
  }
  fechar();
  return tokens;
}

/** Depois de U+00AD/U+FFFE: [ \t]* quebra [ \t]* some junto (a palavra fecha). Sem quebra, nao mexe. */
function depoisDaQuebraDeHifen(texto, p) {
  let q = p;
  while (q < texto.length && (texto[q] === ' ' || texto[q] === '\t')) q++;
  if (q >= texto.length || (texto[q] !== '\n' && texto[q] !== '\r' && texto[q] !== '\u0085' && texto[q] !== ' ' && texto[q] !== ' ')) return p;
  q++;
  while (q < texto.length && (texto[q] === ' ' || texto[q] === '\t')) q++;
  return q;
}

/** Depois de um hifen: [espacos] '\n' [espacos] e a proxima letra minuscula => devolve onde a palavra continua; senao -1. */
function depoisDoHifenDeFimDeLinha(texto, p) {
  let q = p;
  while (q < texto.length && RE_ESPACO_SEM_QUEBRA.test(texto[q])) q++;
  if (texto[q] !== '\n') return -1;
  q++;
  while (q < texto.length && RE_ESPACO_SEM_QUEBRA.test(texto[q])) q++;
  if (q >= texto.length) return -1;
  const cp = texto.codePointAt(q);
  const c = classe(cp);
  return c.k === TOKEN && c.minuscula ? q : -1;
}

/**
 * A consulta pronta para casar: uma parte por termo (palavra ou frase; cada uma e uma sequencia de tokens adjacentes, como a frase entre aspas do FTS5).
 * `prefixoNoUltimo`: o ultimo token do ULTIMO termo casa por prefixo (a mesma regra do indice, DEC-042). Com mais de uma parte, as de uma palavra de
 * 1 a 2 letras ficam `curta` (valem para a contagem e para achar a ocorrencia, mas nao sao contornadas, desenho 6.7).
 */
export function prepararConsulta(termos, prefixoNoUltimo) {
  const partes = [];
  for (const termo of termos) {
    const tokens = tokenizar(termo).map((x) => x.t);
    if (tokens.length > 0) partes.push({ tokens, prefixo: false, curta: false });
  }
  if (partes.length === 0) return partes;
  if (prefixoNoUltimo) partes[partes.length - 1].prefixo = true;
  if (partes.length > 1) for (const p of partes) p.curta = p.tokens.length === 1 && [...p.tokens[0]].length <= 2;
  return partes;
}

/**
 * As ocorrencias da consulta nos tokens da pagina, em ordem de posicao e sem sobreposicao: [{ i, f, curta }] ([i, f) no texto original; `curta` = so
 * palavras curtas a produziram). E por PAGINA, como o indice: se algum termo nao aparece, a pagina nao casa (AND) e nao ha ocorrencia.
 */
export function acharOcorrencias(tokens, partes) {
  if (partes.length === 0) return [];
  const achados = [];
  const presente = new Array(partes.length).fill(false);
  for (let k = 0; k < partes.length; k++) {
    const { tokens: alvo, prefixo, curta } = partes[k];
    const L = alvo.length;
    for (let a = 0; a + L <= tokens.length; a++) {
      let ok = true;
      for (let b = 0; b < L; b++) {
        const t = tokens[a + b].t;
        if (b === L - 1 && prefixo ? !t.startsWith(alvo[b]) : t !== alvo[b]) { ok = false; break; }
      }
      if (ok) { achados.push({ i: tokens[a].i, f: tokens[a + L - 1].f, curta }); presente[k] = true; }
    }
  }
  if (!presente.every(Boolean)) return [];
  achados.sort((x, y) => (x.i - y.i) || (x.f - y.f));
  const saida = [];
  for (const a of achados) {
    const u = saida[saida.length - 1];
    if (u && a.i < u.f) { u.f = Math.max(u.f, a.f); u.curta = u.curta && a.curta; } else saida.push({ i: a.i, f: a.f, curta: a.curta });
  }
  return saida;
}

/**
 * Junta os retangulos (px da tela: { l, t, r, b }) de UMA ocorrencia que sao da mesma linha: sobreposicao vertical de pelo menos metade da menor altura e
 * lacuna horizontal de no maximo 0,6 da menor altura (um espaco). Uma frase que passa de uma linha para outra fica com um retangulo por linha.
 */
export function mesclarDaLinha(retangulos) {
  const lista = retangulos.filter((r) => r.r > r.l && r.b > r.t).sort((p, q) => (p.t - q.t) || (p.l - q.l));
  const saida = [];
  for (const r of lista) {
    const u = saida[saida.length - 1];
    if (u) {
      const menor = Math.min(u.b - u.t, r.b - r.t);
      const sobre = Math.min(u.b, r.b) - Math.max(u.t, r.t);
      const lacuna = r.l - u.r;
      if (sobre >= 0.5 * menor && lacuna <= 0.6 * menor && lacuna >= -(u.r - u.l)) {
        u.l = Math.min(u.l, r.l); u.t = Math.min(u.t, r.t); u.r = Math.max(u.r, r.r); u.b = Math.max(u.b, r.b);
        continue;
      }
    }
    saida.push({ l: r.l, t: r.t, r: r.r, b: r.b });
  }
  return saida;
}
