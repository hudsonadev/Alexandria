// Protocolo host <-> viewer, versao 1 (ARCHITECTURE 3.2). Modulo puro: sem DOM e sem PDF.js.
// Toda mensagem que chega do host e entrada nao confiavel: e validada aqui, campo a campo (tipo, faixa, tamanho,
// campos exatos). Mensagem invalida e ignorada pelo chamador e contada; o conteudo dela nunca e registrado.
// Os limites repetem os de LimitesDoProtocolo.cs; um teste de contrato confere os dois lados.

export const VERSAO = 1;
export const LIMITE_BYTES = 2 * 1024 * 1024;
export const PAGINA_MAX = 1000000;
export const ZOOM_MIN = 0.5;
export const ZOOM_MAX = 4.0;
export const ESCALA_EFETIVA_MIN = 0.1;
export const ESCALA_EFETIVA_MAX = 8.0;
export const MENSAGEM_TECNICA_MAX = 300;
export const ROTACOES = [0, 90, 180, 270];
export const URL_DE_LIVRO = /^https:\/\/livros\.alexandria\.local\/[0-9a-f]{32}\.pdf$/;
export const SELECAO_PAGINAS_MAX = 2;          // opcao A da selecao longa (ARCHITECTURE 3.6, 7(h)): no maximo 2 paginas
export const SELECAO_RETANGULOS_MAX = 500;     // por pagina (DEC-019, CHECK de highlight.rects)
export const SELECAO_CITACAO_MAX = 20000;      // caracteres por pagina
export const DESTAQUE_RETANGULOS_MAX = 500;        // por destaque (um destaque e uma pagina; DEC-019)
export const DESTAQUES_POR_DEFINICAO = 500;        // itens de um definirDestaques (o host manda o resto com adicionarDestaque)
export const RETANGULOS_POR_DEFINICAO = 10000;     // retangulos somados de um definirDestaques
export const DESTAQUES_MAX = 2000;                 // destaques que o viewer guarda de um livro (LimitesDeDestaque.PorLivro)
export const ID_DE_DESTAQUE = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/;   // UUID minusculo, 36 caracteres
export const OCORRENCIAS_TERMOS_MAX = 12;          // termos de um definirOcorrencias (= IConstrutorDeConsultaFts.MaximoDeTermos)
export const OCORRENCIA_TERMO_MAX = 200;           // caracteres de um termo (= IConstrutorDeConsultaFts.TamanhoMaximoDoTexto)
export const ORDEM_NA_PAGINA_MAX = 100000;         // maior "ordem na pagina" (a pagina indexada tem no maximo 100.000 caracteres)
export const PONTO_DO_MENU_MAX = 20000;            // x e y de um menuDaPagina, em pixels da pagina web (= LimitesDoProtocolo.PontoDoMenuMaximo)
export const ATALHOS = new Set(['Ctrl+F', 'Ctrl+D', 'Ctrl+H', 'Ctrl+J', 'Ctrl+G', 'Ctrl+O', 'Escape', 'Alt+ArrowLeft', 'F6', 'F9', 'Ctrl+0', 'Ctrl++', 'Ctrl+-']);

const ID_VALIDO = /^[A-Za-z0-9_-]{1,64}$/;
const MODOS = ['ajustar', 'pagina', 'fator'];

class Invalida extends Error {}
const recusar = (motivo) => { throw new Invalida(motivo); };

const ehObjetoSimples = (x) => {
  if (x === null || typeof x !== 'object' || Array.isArray(x)) return false;
  const p = Object.getPrototypeOf(x);
  return p === Object.prototype || p === null;
};

function soPermite(o, nomes) {
  for (const k of Object.keys(o)) if (!nomes.includes(k)) recusar('campoDesconhecido');
}
function inteiro(o, nome, min, max, opcional = false) {
  if (!(nome in o)) { if (opcional) return undefined; recusar('campoAusente'); }
  const v = o[nome];
  if (typeof v !== 'number' || !Number.isInteger(v)) recusar('tipoDeCampoInvalido');
  if (v < min || v > max) recusar('valorForaDaFaixa');
  return v;
}
function numero(o, nome, min, max, opcional = false) {
  if (!(nome in o)) { if (opcional) return undefined; recusar('campoAusente'); }
  const v = o[nome];
  if (typeof v !== 'number' || !Number.isFinite(v)) recusar('tipoDeCampoInvalido');
  if (v < min || v > max) recusar('valorForaDaFaixa');
  return v;
}
function booleano(o, nome, opcional = false) {
  if (!(nome in o)) { if (opcional) return undefined; recusar('campoAusente'); }
  if (typeof o[nome] !== 'boolean') recusar('tipoDeCampoInvalido');
  return o[nome];
}
function zoomDe(o) {
  if (!ehObjetoSimples(o)) recusar('tipoDeCampoInvalido');
  soPermite(o, ['modo', 'valor']);
  if (typeof o.modo !== 'string' || !MODOS.includes(o.modo)) recusar('valorForaDaFaixa');
  const valor = numero(o, 'valor', ZOOM_MIN, ZOOM_MAX, o.modo !== 'fator');
  if (o.modo !== 'fator' && valor !== undefined) recusar('campoDesconhecido');
  return { modo: o.modo, valor };
}
function idDeDestaque(o) {
  if (typeof o.id !== 'string') recusar('tipoDeCampoInvalido');
  if (!ID_DE_DESTAQUE.test(o.id) || o.id === '00000000-0000-0000-0000-000000000000') recusar('valorForaDaFaixa');
  return o.id;
}
function dadosDe(m, obrigatorio) {
  if (!('dados' in m)) { if (obrigatorio) recusar('campoAusente'); return {}; }
  if (!ehObjetoSimples(m.dados)) recusar('tipoDeCampoInvalido');
  return m.dados;
}

/**
 * Valida um comando do host. Devolve { ok: true, tipo, id, dados } ou { ok: false, motivo } (motivo e um codigo fixo).
 */
export function validarComando(m) {
  try {
    let tamanho;
    try { tamanho = JSON.stringify(m).length; } catch { recusar('jsonInvalido'); }
    if (tamanho === undefined || tamanho > LIMITE_BYTES) recusar('mensagemGrandeDemais');
    if (!ehObjetoSimples(m)) recusar('naoEObjeto');
    soPermite(m, ['v', 'tipo', 'id', 'dados']);
    if (m.v !== VERSAO) recusar('versaoDesconhecida');
    if (typeof m.tipo !== 'string') recusar('tipoDeCampoInvalido');
    let id = null;
    if ('id' in m) { if (typeof m.id !== 'string' || !ID_VALIDO.test(m.id)) recusar('idInvalido'); id = m.id; }

    let dados;
    switch (m.tipo) {
      case 'abrir': {
        const d = dadosDe(m, true);
        soPermite(d, ['url', 'paginaInicial', 'fracao', 'zoom', 'altoContraste', 'titulo']);
        if (typeof d.url !== 'string' || d.url.length > 2048 || !URL_DE_LIVRO.test(d.url)) recusar('valorForaDaFaixa');
        if (!('zoom' in d)) recusar('campoAusente');
        dados = {
          url: d.url,
          paginaInicial: inteiro(d, 'paginaInicial', 1, PAGINA_MAX),
          fracao: numero(d, 'fracao', 0, 1),
          zoom: zoomDe(d.zoom),
          altoContraste: booleano(d, 'altoContraste'),
        };
        if ('titulo' in d) {                                   // opcional: so o nome acessivel da pagina
          if (typeof d.titulo !== 'string') recusar('tipoDeCampoInvalido');
          if (d.titulo.length > 200) recusar('valorForaDaFaixa');
          dados.titulo = d.titulo;
        }
        break;
      }
      case 'fechar': {
        const d = dadosDe(m, false); soPermite(d, []); dados = {};
        break;
      }
      case 'irParaPagina': {
        const d = dadosDe(m, true); soPermite(d, ['pagina', 'fracao']);
        dados = { pagina: inteiro(d, 'pagina', 1, PAGINA_MAX), fracao: numero(d, 'fracao', 0, 1, true) };
        break;
      }
      case 'definirZoom': dados = zoomDe(dadosDe(m, true)); break;
      case 'definirRotacao': {
        const d = dadosDe(m, true); soPermite(d, ['graus']);
        const graus = inteiro(d, 'graus', 0, 270);
        if (!ROTACOES.includes(graus)) recusar('valorForaDaFaixa');
        dados = { graus };
        break;
      }
      case 'limparSelecao': {
        const d = dadosDe(m, false); soPermite(d, []); dados = {};
        break;
      }
      case 'definirDestaques': {
        const d = dadosDe(m, true); soPermite(d, ['itens']);
        if (!Array.isArray(d.itens)) recusar('tipoDeCampoInvalido');
        if (d.itens.length > DESTAQUES_POR_DEFINICAO) recusar('valorForaDaFaixa');
        const vistos = new Set();
        let retangulos = 0;
        const itens = d.itens.map((i) => {
          const item = itemDeDestaque(i);
          if (vistos.has(item.id)) recusar('valorForaDaFaixa');
          vistos.add(item.id);
          retangulos += item.retangulos.length;
          if (retangulos > RETANGULOS_POR_DEFINICAO) recusar('valorForaDaFaixa');
          return item;
        });
        dados = { itens };
        break;
      }
      case 'adicionarDestaque':
      case 'atualizarDestaque': dados = itemDeDestaque(dadosDe(m, true)); break;
      case 'removerDestaque': {
        const d = dadosDe(m, true); soPermite(d, ['id']);
        dados = { id: idDeDestaque(d) };
        break;
      }
      case 'definirOcorrencias': {
        const d = dadosDe(m, true); soPermite(d, ['termos', 'prefixoNoUltimoTermo', 'atual']);
        if (!Array.isArray(d.termos)) recusar('tipoDeCampoInvalido');
        if (d.termos.length < 1 || d.termos.length > OCORRENCIAS_TERMOS_MAX) recusar('valorForaDaFaixa');
        const termos = d.termos.map((t) => {
          if (typeof t !== 'string') recusar('tipoDeCampoInvalido');
          if (t.trim().length === 0 || t.length > OCORRENCIA_TERMO_MAX || CONTROLE.test(t) || SUBSTITUTO_SOLTO.test(t)) recusar('valorForaDaFaixa');
          return t;
        });
        dados = { termos, prefixoNoUltimoTermo: booleano(d, 'prefixoNoUltimoTermo'), atual: null };
        if ('atual' in d) {
          if (!ehObjetoSimples(d.atual)) recusar('tipoDeCampoInvalido');
          soPermite(d.atual, ['pagina', 'ordemNaPagina']);
          dados.atual = { pagina: inteiro(d.atual, 'pagina', 1, PAGINA_MAX), ordemNaPagina: inteiro(d.atual, 'ordemNaPagina', 1, ORDEM_NA_PAGINA_MAX) };
        }
        break;
      }
      case 'limparOcorrencias': {
        const d = dadosDe(m, false); soPermite(d, []); dados = {};
        break;
      }
      case 'definirPreferencias': {
        const d = dadosDe(m, true); soPermite(d, ['altoContraste', 'reduzirMovimento']);
        dados = { altoContraste: booleano(d, 'altoContraste', true), reduzirMovimento: booleano(d, 'reduzirMovimento', true) };
        break;
      }
      default: recusar('tipoDesconhecido');
    }
    return { ok: true, tipo: m.tipo, id, dados };
  } catch (e) {
    if (e instanceof Invalida) return { ok: false, motivo: e.message };
    return { ok: false, motivo: 'erroInterno' };
  }
}

const CONTROLE = /[\u0000-\u001f\u007f-\u009f]/;
const SUBSTITUTO_SOLTO = /[\ud800-\udbff](?![\udc00-\udfff])|(?<![\ud800-\udbff])[\udc00-\udfff]/;

function retanguloDe(r) {
  if (!Array.isArray(r) || r.length !== 4) recusar('tipoDeCampoInvalido');
  for (const v of r) {
    if (typeof v !== 'number' || !Number.isFinite(v)) recusar('tipoDeCampoInvalido');
    if (v < 0 || v > 1) recusar('valorForaDaFaixa');
  }
  if (!(r[0] < r[2]) || !(r[1] < r[3])) recusar('valorForaDaFaixa');
}

/** Um destaque do host: id UUID, pagina, 1 a 500 retangulos [x0,y0,x1,y1] em [0,1] (x0<x1, y0<y1) e temNota. Campos exatos. */
function itemDeDestaque(o) {
  if (!ehObjetoSimples(o)) recusar('tipoDeCampoInvalido');
  soPermite(o, ['id', 'pagina', 'retangulos', 'temNota']);
  const id = idDeDestaque(o);
  const pagina = inteiro(o, 'pagina', 1, PAGINA_MAX);
  if (!Array.isArray(o.retangulos)) recusar('tipoDeCampoInvalido');
  if (o.retangulos.length < 1 || o.retangulos.length > DESTAQUE_RETANGULOS_MAX) recusar('valorForaDaFaixa');
  for (const r of o.retangulos) retanguloDe(r);
  const temNota = booleano(o, 'temNota');
  return { id, pagina, retangulos: o.retangulos.map((r) => [r[0], r[1], r[2], r[3]]), temNota };
}

export const ACOES_DA_SELECAO = ['destacar', 'anotar'];

/**
 * Valida o corpo de `acaoSelecao` ANTES de ir ao host: "destacar" ou "anotar" (corpo igual), com selecao presente e COMPLETA
 * (mesmas regras de `selecaoMudou`). O host valida de novo (LeitorDeEventos.cs).
 */
export function validarAcaoSelecao(d) {
  try {
    if (!ehObjetoSimples(d)) recusar('tipoDeCampoInvalido');
    if (typeof d.acao !== 'string' || !ACOES_DA_SELECAO.includes(d.acao)) recusar('valorForaDaFaixa');
    const { acao, ...corpo } = d;
    const v = validarSelecaoMudou(corpo);
    if (!v.ok) return v;
    if (!corpo.temSelecao || corpo.incompleta) recusar('valorForaDaFaixa');
    return { ok: true, acao };
  } catch (e) {
    if (e instanceof Invalida) return { ok: false, motivo: e.message };
    return { ok: false, motivo: 'erroInterno' };
  }
}

/** Corpo de `menuDaPagina` (1.1.0): pagina 1 a PAGINA_MAX e o ponto do menu (x, y) entre 0 e PONTO_DO_MENU_MAX. Campos exatos. O host valida de novo (LeitorDeEventos.cs). */
export function validarMenuDaPagina(d) {
  try {
    if (!ehObjetoSimples(d)) recusar('tipoDeCampoInvalido');
    soPermite(d, ['pagina', 'x', 'y']);
    inteiro(d, 'pagina', 1, PAGINA_MAX); numero(d, 'x', 0, PONTO_DO_MENU_MAX); numero(d, 'y', 0, PONTO_DO_MENU_MAX);
    return { ok: true };
  } catch (e) {
    if (e instanceof Invalida) return { ok: false, motivo: e.message };
    return { ok: false, motivo: 'erroInterno' };
  }
}

/** Corpo de `destaqueClicado` e de `pinoClicado`: so o id de um destaque (UUID). */
export function validarDestaqueClicado(d) {
  try {
    if (!ehObjetoSimples(d)) recusar('tipoDeCampoInvalido');
    soPermite(d, ['id']);
    idDeDestaque(d);
    return { ok: true };
  } catch (e) {
    if (e instanceof Invalida) return { ok: false, motivo: e.message };
    return { ok: false, motivo: 'erroInterno' };
  }
}

/**
 * Valida o corpo de `selecaoMudou` ANTES de ir ao host (o host valida de novo, LeitorDeEventos.cs). Devolve { ok: true } ou
 * { ok: false, motivo }. Regras: sem selecao => sem paginas e incompleta=false; com selecao => 1 a 2 paginas (0 se incompleta) distintas e
 * crescentes, 1 a 500 retangulos [x0,y0,x1,y1] em [0,1] com x0<x1 e y0<y1, citacao de 1 a 20000 caracteres sem controle; e
 * incompleta=false so com paginas adjacentes (a regra de 2 paginas).
 */
export function validarSelecaoMudou(d) {
  try {
    if (!ehObjetoSimples(d)) recusar('tipoDeCampoInvalido');
    soPermite(d, ['temSelecao', 'paginas', 'incompleta']);
    const tem = booleano(d, 'temSelecao'), incompleta = booleano(d, 'incompleta');
    if (!Array.isArray(d.paginas)) recusar('tipoDeCampoInvalido');
    if (!tem) {
      if (d.paginas.length !== 0 || incompleta) recusar('valorForaDaFaixa');
      return { ok: true };
    }
    // Sem nenhuma pagina descrita so vale como incompleta (aviso sem retangulo: nenhuma ponta tinha camada de texto pronta).
    if (d.paginas.length < (incompleta ? 0 : 1) || d.paginas.length > SELECAO_PAGINAS_MAX) recusar('valorForaDaFaixa');
    let anterior = 0;
    for (const p of d.paginas) {
      if (!ehObjetoSimples(p)) recusar('tipoDeCampoInvalido');
      soPermite(p, ['pagina', 'retangulos', 'citacao']);
      const pagina = inteiro(p, 'pagina', 1, PAGINA_MAX);
      if (pagina <= anterior) recusar('valorForaDaFaixa');
      if (!incompleta && anterior !== 0 && pagina !== anterior + 1) recusar('valorForaDaFaixa');
      anterior = pagina;
      if (!Array.isArray(p.retangulos)) recusar('tipoDeCampoInvalido');
      if (p.retangulos.length < 1 || p.retangulos.length > SELECAO_RETANGULOS_MAX) recusar('valorForaDaFaixa');
      for (const r of p.retangulos) retanguloDe(r);
      if (typeof p.citacao !== 'string') recusar('tipoDeCampoInvalido');
      if (p.citacao.length < 1 || p.citacao.length > SELECAO_CITACAO_MAX || CONTROLE.test(p.citacao)) recusar('valorForaDaFaixa');
    }
    return { ok: true };
  } catch (e) {
    if (e instanceof Invalida) return { ok: false, motivo: e.message };
    return { ok: false, motivo: 'erroInterno' };
  }
}

/**
 * Valida o corpo de `ocorrenciaMarcada` ANTES de ir ao host (o host valida de novo, LeitorDeEventos.cs): pagina 1 a PAGINA_MAX, ordemNaPagina
 * 1 a ORDEM_NA_PAGINA_MAX, achada booleano, e nada alem disso.
 */
export function validarOcorrenciaMarcada(d) {
  try {
    if (!ehObjetoSimples(d)) recusar('tipoDeCampoInvalido');
    soPermite(d, ['pagina', 'ordemNaPagina', 'achada']);
    inteiro(d, 'pagina', 1, PAGINA_MAX); inteiro(d, 'ordemNaPagina', 1, ORDEM_NA_PAGINA_MAX); booleano(d, 'achada');
    return { ok: true };
  } catch (e) {
    if (e instanceof Invalida) return { ok: false, motivo: e.message };
    return { ok: false, motivo: 'erroInterno' };
  }
}

/** Texto tecnico seguro para ir ao host: sem controle, sem URL, truncado. */
export function sanitizarMensagemTecnica(texto) {
  return String(texto ?? '')
    .replace(/https?:\/\/\S+/gi, '<url>')
    .replace(/[\u0000-\u001f\u007f-\u009f]/g, ' ')
    .slice(0, MENSAGEM_TECNICA_MAX);
}

/** Envelope de um evento do viewer. `dados` indefinido = sem o campo. */
export function montarEvento(tipo, dados, id) {
  const m = { v: VERSAO, tipo };
  if (id) m.id = id;
  if (dados !== undefined) m.dados = dados;
  return m;
}

/** Nome normalizado de uma combinacao de teclas, ou null se nao for um atalho do app (ARCHITECTURE 3.10). */
export function combinacaoDoTeclado(e) {
  let tecla = e.key;
  if (typeof tecla !== 'string' || tecla.length === 0) return null;
  if (tecla === '=') tecla = '+';
  if (tecla.length === 1) tecla = tecla.toUpperCase();
  if (e.shiftKey && tecla !== '+') return null;
  const c = (e.ctrlKey ? 'Ctrl+' : '') + (e.altKey ? 'Alt+' : '') + tecla;
  return ATALHOS.has(c) ? c : null;
}
