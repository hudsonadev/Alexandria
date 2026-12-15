// Renderiza os PNG da marca a partir dos SVG de ../svg/ com o Brave headless (Chromium), sem dependencia nova.
// Uso (na raiz do projeto ou em qualquer pasta):  node design/alexandria/icone/final/fonte/renderizar-png.js
// Como funciona: monta uma pagina temporaria com cada SVG como data URL, desenha num <canvas> do tamanho exato
// (fundo transparente), escreve os PNG em base64 no DOM e le de volta com --dump-dom. Nada de rede.
// Cada tamanho do icone sai do SVG desenhado para ele (nunca de outro tamanho redimensionado).
const fs = require('fs'), path = require('path'), os = require('os'), { execFileSync } = require('child_process');

const BRAVE = process.env.ALEXANDRIA_CHROMIUM || 'C:/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe';
const BASE = path.resolve(__dirname, '..');
const SVG = path.join(BASE, 'svg'), PNG = path.join(BASE, 'png');
fs.mkdirSync(PNG, { recursive: true });

const jobs = [];
for (const t of [16, 20, 24, 32, 40, 48, 64, 256]) jobs.push([`alexandria-icone-${t}.svg`, t, t, `alexandria-icone-${t}.png`]);
jobs.push(['inno-assistente-grande.svg', 164, 314, 'inno-assistente-grande-164x314.png']);
jobs.push(['inno-assistente-grande.svg', 328, 628, 'inno-assistente-grande-328x628.png']);
jobs.push(['inno-assistente-pequena.svg', 58, 58, 'inno-assistente-pequena-58.png']);
jobs.push(['inno-assistente-pequena.svg', 116, 116, 'inno-assistente-pequena-116.png']);

const itens = jobs.map(([svg, w, h, png]) => ({
  src: 'data:image/svg+xml;base64,' + fs.readFileSync(path.join(SVG, svg)).toString('base64'), w, h, png,
}));
const html = `<!DOCTYPE html><meta charset="utf-8"><body><pre id="out"></pre><script>
const itens=${JSON.stringify(itens)};
Promise.all(itens.map(it=>new Promise((ok,erro)=>{const im=new Image();im.onload=()=>{const c=document.createElement('canvas');
c.width=it.w;c.height=it.h;c.getContext('2d').drawImage(im,0,0,it.w,it.h);ok({png:it.png,dados:c.toDataURL('image/png')});};
im.onerror=()=>erro(it.png);im.src=it.src;}))).then(r=>{document.getElementById('out').textContent='@@'+JSON.stringify(r)+'@@';})
.catch(e=>{document.getElementById('out').textContent='@@ERRO '+e+'@@';});
</script>`;
const tmp = path.join(os.tmpdir(), `alexandria-render-${process.pid}.html`);
fs.writeFileSync(tmp, html, 'utf8');
try {
  const dom = execFileSync(BRAVE, ['--headless=new', '--disable-gpu', '--virtual-time-budget=5000', '--dump-dom', 'file:///' + tmp.replace(/\\/g, '/')],
    { encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  const m = dom.match(/@@([\s\S]*?)@@/);
  if (!m || m[1].startsWith('ERRO')) throw new Error('render falhou: ' + (m ? m[1] : 'sem saida'));
  const txt = m[1].replace(/&quot;/g, '"').replace(/&amp;/g, '&').replace(/&lt;/g, '<').replace(/&gt;/g, '>');
  for (const { png, dados } of JSON.parse(txt)) {
    fs.writeFileSync(path.join(PNG, png), Buffer.from(dados.split(',')[1], 'base64'));
    console.log(path.join(PNG, png));
  }
} finally { fs.rmSync(tmp, { force: true }); }
