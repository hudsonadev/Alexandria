// Viewer do ALEXANDRIA (E3-1): pagina local servida por viewer.alexandria.local. So desenha o PDF e fala o protocolo
// v1 com o host; nao grava nada e nao decide regras (ARCHITECTURE 3.1). Sem eval, sem conteudo remoto.
import * as pdfjsLib from './pdfjs/pdf.mjs';
import { VERSAO, montarEvento, validarComando, validarAcaoSelecao, validarDestaqueClicado, validarMenuDaPagina } from './protocolo.js';
import { criarLeitor } from './leitor.js';
import { criarOcorrencias } from './ocorrencias.js';
import { criarSelecao } from './selecao.js';
import { criarBarraDeSelecao } from './barra.js';
import { classificarTecla, criarAcumuladorDaRoda } from './teclado.js';

pdfjsLib.GlobalWorkerOptions.workerSrc = new URL('./pdfjs/pdf.worker.mjs', import.meta.url).href;

const DIAG = new URLSearchParams(location.search).get('diag') === '1';
const ponte = window.chrome?.webview;
const emitir = (tipo, dados, id) => ponte.postMessage(montarEvento(tipo, dados, id));

let selecao = null;
let ocorrencias = null;
const leitor = criarLeitor({
  rolagem: document.getElementById('leitor'), paginasEl: document.getElementById('paginas'), pdfjsLib, emitir, diag: DIAG,
  aoMudarCamadasDeTexto: () => selecao?.reavaliar(),
  aoPaginaPronta: (n, ok) => ocorrencias?.aoPaginaPronta(n, ok),
});
ocorrencias = criarOcorrencias({ rolagem: document.getElementById('leitor'), leitor, emitir });

// Barra "Destacar" (E4-2): HTML aqui dentro por causa do airspace. A selecao a alimenta (aoAvaliar) e ela pede a acao ao host.
const areaDeLeitura = document.getElementById('leitor');
const acoes = { enviadas: 0, descartadas: 0, destaquesClicados: 0, pinosClicados: 0, menusPedidos: 0 };   // so para o teste (?diag=1)
const barra = criarBarraDeSelecao({
  rolagem: areaDeLeitura,
  calcularSelecao: () => selecao.calcularAgora(),
  aoAcionar: (acao, dados) => {
    const corpo = { acao, temSelecao: dados.temSelecao, paginas: dados.paginas, incompleta: dados.incompleta };
    const v = validarAcaoSelecao(corpo);
    if (!v.ok) { acoes.descartadas++; console.warn('acao descartada:', v.motivo); return; }
    acoes.enviadas++;
    emitir('acaoSelecao', corpo);
  },
});
selecao = criarSelecao({ paginasEl: document.getElementById('paginas'), geometriaDaPagina: (n) => leitor.geometriaDaPagina(n), emitir, aoAvaliar: (dados) => barra.aoAvaliar(dados) });

async function tratar(dado) {
  const v = validarComando(dado);
  if (!v.ok) { leitor.contarIgnorada(); console.warn('mensagem do host ignorada:', v.motivo); return; }
  try {
    switch (v.tipo) {
      case 'abrir': ocorrencias.limpar(); selecao.reiniciar(); barra.ocultar(); await leitor.abrir(v.dados, v.id); break;
      case 'fechar': ocorrencias.limpar(); selecao.reiniciar(); barra.ocultar(); await leitor.fechar(v.id); break;
      case 'definirOcorrencias': ocorrencias.definir(v.dados, v.id); break;
      case 'limparOcorrencias': ocorrencias.limpar(); break;
      case 'limparSelecao': selecao.limpar(); break;
      case 'definirDestaques': leitor.definirDestaques(v.dados.itens); break;
      case 'adicionarDestaque': leitor.adicionarDestaque(v.dados); break;
      case 'atualizarDestaque': leitor.atualizarDestaque(v.dados); break;
      case 'removerDestaque': leitor.removerDestaque(v.dados.id); break;
      case 'irParaPagina': leitor.irParaPagina(v.dados); break;
      case 'definirZoom': leitor.definirZoom(v.dados); break;
      case 'definirRotacao': leitor.definirRotacao(v.dados); break;
      case 'definirPreferencias': leitor.definirPreferencias(v.dados); break;
    }
  } catch (e) {
    // Defeito do viewer: so o nome do erro (nada de mensagem, que pode ter dados).
    console.error('falha ao tratar', v.tipo, e?.name);
  }
}

// Teclado (ARCHITECTURE 3.10, E3-4): um dono por tecla (ver teclado.js). As teclas do app vao ao host como `atalho`; a navegacao por
// pagina e do viewer; as do navegador sao canceladas; o resto (PageUp/PageDown, setas, Home/End, espaco) e rolagem nativa da area de leitura.
const acoesDoTeclado = { host: 0, viewer: 0, bloqueio: 0, roda: 0 };   // so para o teste de "um dono por tecla" (?diag=1)
// Ctrl+H e Ctrl+J gravam a selecao QUE O HOST CONHECE. A selecao so vai ao host depois do debounce (100 ms): antes de avisar da tecla, o
// viewer despeja a selecao de agora (se mudou, o `selecaoMudou` sai ANTES do `atalho`; a ponte e ordenada). Assim uma selecao que acabou
// de crescer para 3 paginas ja chega como incompleta e o host nunca grava a descricao velha (E4-4, "sem perda silenciosa").
const ATALHOS_QUE_GRAVAM = new Set(['Ctrl+H', 'Ctrl+J']);
document.addEventListener('keydown', (e) => {
  const acao = classificarTecla(e, leitor.modoDeZoom());
  switch (acao.dono) {
    case 'host':
      e.preventDefault(); acoesDoTeclado.host++;
      if (ATALHOS_QUE_GRAVAM.has(acao.combinacao)) selecao.avaliarAgora();
      emitir('atalho', { combinacao: acao.combinacao });
      break;
    case 'viewer': e.preventDefault(); acoesDoTeclado.viewer++; leitor.paginaRelativa(acao.passo); break;
    case 'bloqueio': e.preventDefault(); acoesDoTeclado.bloqueio++; break;
    default: break;   // nativo
  }
}, true);

// Ctrl+roda = zoom do app (o do WebView2 esta desligado): cada passo da roda vira o mesmo atalho de Ctrl++ / Ctrl+-, sem tratar duas vezes.
const roda = criarAcumuladorDaRoda();
document.addEventListener('wheel', (e) => {
  if (!e.ctrlKey) return;
  e.preventDefault();
  const combinacao = roda.passar(e, performance.now());
  if (combinacao) { acoesDoTeclado.roda++; emitir('atalho', { combinacao }); }
}, { capture: true, passive: false });

// Perdeu o foco (o host vai agir pelo KeyBinding do WPF): o que o host sabe da selecao tem de ser o de agora.
window.addEventListener('blur', () => selecao.avaliarAgora());

// Quando o host poe o foco no WebView2 por codigo (abrir um livro) o foco do documento fica no <body>, que nao rola (overflow hidden):
// PageDown, setas, Home e End nao fariam nada. Leva-o a area de leitura, que e quem rola (E3-2). Esse foco vindo do codigo nao desenha o anel
// ouro (a pessoa acabou de clicar numa capa); o anel volta na primeira tecla. Entrar pelo Tab ja cai na area de leitura (anel normal).
window.addEventListener('focus', () => {
  if (document.activeElement === document.body || document.activeElement === null) {
    areaDeLeitura.classList.add('semAnel');
    areaDeLeitura.focus({ preventScroll: true });
  }
});
document.addEventListener('keydown', () => areaDeLeitura.classList.remove('semAnel'), true);

// Pino de nota e ponto de foco do destaque (E4-3): sao botoes, entao o clique do mouse, Enter e Espaco chegam aqui como `click`. O pino
// pede `pinoClicado`; o ponto de foco (so o teclado chega nele) pede `destaqueClicado`. O id sempre sai do proprio elemento e e validado.
document.getElementById('paginas').addEventListener('click', (e) => {
  const alvo = e.target?.closest?.('.pino, .hlFoco');
  if (!alvo) return;
  const corpo = { id: alvo.dataset.id };
  if (!validarDestaqueClicado(corpo).ok) return;
  if (alvo.classList.contains('pino')) { acoes.pinosClicados++; emitir('pinoClicado', corpo); } else { acoes.destaquesClicados++; emitir('destaqueClicado', corpo); }
});
document.getElementById('paginas').addEventListener('keydown', (e) => { leitor.teclaNoFoco(e); });

// Clique num destaque (E4-2): o desenho nunca recebe o mouse (pointer-events: none, senao bloquearia a selecao do texto por baixo); o
// clique e do texto e o viewer procura o destaque sob o ponto. So clique simples, sem arrastar: com selecao feita nao ha clique de destaque.
document.getElementById('paginas').addEventListener('click', (e) => {
  if (e.target?.closest?.('.pino, .hlFoco')) return;                       // ja tratado acima (o pino fica sobre o texto)
  if (e.button !== 0 || e.detail !== 1 || e.ctrlKey || e.shiftKey || e.altKey || e.metaKey) return;
  const sel = document.getSelection();
  if (sel && !sel.isCollapsed) return;
  const id = leitor.destaqueNoPonto(e.clientX, e.clientY);
  if (!id) return;
  const corpo = { id };
  if (!validarDestaqueClicado(corpo).ok) return;
  acoes.destaquesClicados++;
  emitir('destaqueClicado', corpo);
});

// Sem o menu do navegador e sem arrastar e soltar de arquivos para dentro do viewer. O botao direito (ou Shift+F10 / tecla Menu) so PEDE ao host o menu da pagina (1.1.0,
// "Usar esta pagina como capa"): o viewer diz qual pagina e onde; o host decide, desenha o menu e grava. A pagina e a que esta sob o ponteiro; sem pagina sob o ponto (teclado,
// margem entre paginas) vale a pagina atual. Do teclado o ponto vem da propria area de leitura (o navegador nao informa onde fica o foco).
function pedirMenuDaPagina(e) {
  const alvo = e.target?.closest?.('.page') ?? document.elementFromPoint(e.clientX, e.clientY)?.closest?.('.page');
  const daPagina = alvo ? Number(alvo.dataset.n) : NaN;
  const pagina = Number.isInteger(daPagina) && daPagina >= 1 ? daPagina : leitor.posicao().pagina;
  const doTeclado = e.button !== 2 || (e.clientX === 0 && e.clientY === 0);
  const area = areaDeLeitura.getBoundingClientRect();
  const x = doTeclado ? area.left + area.width / 2 : e.clientX;
  const y = doTeclado ? area.top + Math.min(area.height / 3, 240) : e.clientY;
  const corpo = { pagina, x: Math.max(0, Math.round(x)), y: Math.max(0, Math.round(y)) };
  if (!validarMenuDaPagina(corpo).ok) return;
  acoes.menusPedidos++;
  emitir('menuDaPagina', corpo);
}
document.addEventListener('contextmenu', (e) => { e.preventDefault(); pedirMenuDaPagina(e); });
for (const nome of ['dragover', 'drop']) document.addEventListener(nome, (e) => e.preventDefault());

if (ponte) ponte.addEventListener('message', (e) => { void tratar(e.data); });

if (DIAG) {
  // Ganchos de teste, so com ?diag=1 (o host liga no build de teste). Nao existem em producao.
  window.__alexDiag = {
    medir: () => leitor.medir(),
    posicao: () => leitor.posicao(),
    inspecionarPagina: (n) => leitor.inspecionarPagina(n),
    fecharSemDestroy: () => leitor.fecharSemDestroy(),
    acoesDoTeclado: () => ({ ...acoesDoTeclado }),
    geometria: () => leitor.geometria(),
    selecao: () => selecao.contagem(),
    reavaliarSelecao: () => selecao.reavaliar(),   // o gancho que o virtualizador aciona ao descartar/criar uma camada de texto
    barra: () => barra.estado(),
    acoes: () => ({ ...acoes }),
    destaques: () => leitor.destaquesDiag(),
    marcas: () => leitor.marcasDiag(),
    ocorrencias: () => ocorrencias.diag(),
    ocorrenciasDaPagina: (n) => ocorrencias.detalhes(n),
  };
}

emitir('pronto', { protocolo: VERSAO, versaoPdfjs: pdfjsLib.version });
