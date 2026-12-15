// Teclado do viewer (E3-4, ARCHITECTURE 3.10). Modulo puro (sem DOM): decide QUEM trata cada tecla. Um dono por tecla:
//  - 'host'    : tecla do app (lista ATALHOS de protocolo.js); o viewer so avisa o host com `atalho` e o host decide.
//  - 'viewer'  : navegacao que so o viewer sabe fazer (pagina a pagina); nada vai ao host.
//  - 'bloqueio': tecla de navegador (recarregar, imprimir, DevTools...); cancelada e ignorada.
//  - 'nativo'  : o proprio navegador rola a area de leitura (PageUp/PageDown, setas, Home/End, espaco).
import { combinacaoDoTeclado } from './protocolo.js';

/** Teclas do navegador que nao podem agir no viewer (o host tambem desliga os aceleradores; isto e a segunda barreira). */
const NAVEGADOR_COM_CTRL = new Set(['R', 'P', 'S', 'U', 'N', 'T', 'W', 'L', 'K', 'E']);
const NAVEGADOR_SEM_MODIFICADOR = new Set(['F3', 'F5', 'F7', 'F12']);

function teclaDoNavegador(e) {
  if (NAVEGADOR_SEM_MODIFICADOR.has(e.key)) return true;
  if (!e.ctrlKey) return false;
  if (e.shiftKey && ['I', 'J', 'C'].includes(String(e.key).toUpperCase())) return true;   // DevTools
  return !e.altKey && NAVEGADOR_COM_CTRL.has(String(e.key).toUpperCase());                  // Ctrl+R/P/S/U/N/T/W/L/K/E (+Shift). Ctrl+O fica de fora: e do app (Importar) e vai ao host como atalho
}

/** Direcao (+1/-1) da navegacao por pagina que o viewer faz sozinho, ou 0. */
function passoDePagina(e, modoDeZoom) {
  if (e.metaKey || e.shiftKey) return 0;
  const direita = e.key === 'ArrowRight' || e.key === 'ArrowDown', esquerda = e.key === 'ArrowLeft' || e.key === 'ArrowUp';
  if (e.ctrlKey && e.altKey) return direita ? 1 : esquerda ? -1 : 0;                         // Ctrl+Alt+setas: pagina a pagina em qualquer zoom
  if (e.ctrlKey || e.altKey) return 0;
  if (modoDeZoom === 'pagina') return e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : 0;   // so no ajuste de pagina inteira
  return 0;
}

/**
 * Classifica uma tecla. Devolve { dono, combinacao? , passo? }. `modoDeZoom` e 'ajustar', 'pagina' ou 'fator'.
 */
export function classificarTecla(e, modoDeZoom) {
  const combinacao = combinacaoDoTeclado(e);
  if (combinacao) return { dono: 'host', combinacao };
  const passo = passoDePagina(e, modoDeZoom);
  if (passo !== 0) return { dono: 'viewer', passo };
  if (teclaDoNavegador(e)) return { dono: 'bloqueio' };
  return { dono: 'nativo' };
}

const LIMIAR_DA_RODA = 40;       // soma de deltaY (px) que vale um passo de zoom: um clique da roda (100) ja basta; o toque fino acumula
const INTERVALO_MINIMO_MS = 70;  // no maximo um passo a cada 70 ms: girar a roda rapido nao salta o zoom inteiro

/**
 * Ctrl+roda -> passos de zoom. Devolve { passar(e, agora) }: 'Ctrl++' (roda para cima), 'Ctrl+-' (para baixo) ou null.
 * O passo em si (50, 67, 75...) e do host: o viewer so avisa, como com o teclado (um dono).
 */
export function criarAcumuladorDaRoda() {
  let soma = 0, ultimo = -Infinity;
  return {
    passar(e, agora) {
      let delta = e.deltaY;
      if (e.deltaMode === 1) delta *= 40; else if (e.deltaMode === 2) delta *= 400;
      if (!Number.isFinite(delta) || delta === 0) return null;
      if (Math.sign(delta) !== Math.sign(soma)) soma = 0;     // inverteu o sentido: recomeca
      soma += delta;
      if (Math.abs(soma) < LIMIAR_DA_RODA) return null;
      const combinacao = soma < 0 ? 'Ctrl++' : 'Ctrl+-';
      soma = 0;
      if (agora - ultimo < INTERVALO_MINIMO_MS) return null;
      ultimo = agora;
      return combinacao;
    },
  };
}
