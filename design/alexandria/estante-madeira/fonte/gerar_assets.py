# Gera os recortes da estante de madeira a partir da imagem do gestor (design/alexandria/estante-com-lira.jpeg).
# Aprovado (DEC-025). Imagem de autoria do gestor. A imagem original nunca e alterada: este script so le.
# Uso: python -I gerar_assets.py <caminho do jpeg> <pasta de saida>
# Requer Pillow e NumPy. Todos os recortes sao gerados em resolucao nativa (1,5x a 2,3x do tamanho de exibicao),
# com fundo removido (alfa) e o tratamento de cor "noite" ja aplicado (o WPF nao precisa de efeito nenhum).
import sys, os, json
import numpy as np
from PIL import Image, ImageFilter

SRC, OUT = sys.argv[1], sys.argv[2]
os.makedirs(OUT, exist_ok=True)
img = np.asarray(Image.open(SRC).convert('RGB')).astype(float)
H, W, _ = img.shape
FUNDO = np.array([10, 18, 29.])        # azul do fundo da imagem (#0A121D)
NOITE = np.array([14, 23, 38.]) / 255  # token noite #0E1726

# ---------------------------------------------------------------- tratamento de cor
def luma(c):
    return 0.2126 * c[..., 0] + 0.7152 * c[..., 1] + 0.0722 * c[..., 2]

def tratar(rgb, sat, ganho, teto, ar):
    """rgb 0..255 -> 0..255. sat: saturacao; ganho: escurece; teto: luminancia maxima (comprime so os realces,
    preservando o matiz); ar: mistura com a noite (esfria e assenta no fundo)."""
    c = rgb / 255.0
    l = luma(c)[..., None]
    c = l + (c - l) * sat
    c = c * ganho
    l = np.maximum(luma(c)[..., None], 1e-4)
    k = teto * 0.55
    l2 = np.where(l > k, k + (teto - k) * (1 - np.exp(-(l - k) / (teto - k))), l)
    c = c * (l2 / l)
    c = c * (1 - ar) + NOITE * ar
    return np.clip(c * 255, 0, 255)

MADEIRA = dict(sat=0.80, ganho=0.90, teto=0.56, ar=0.08)
HERA = dict(sat=0.50, ganho=0.70, teto=0.36, ar=0.16)

# ---------------------------------------------------------------- mascaras
def alfa_do_fundo(rgb):
    d = np.sqrt(((rgb - FUNDO) ** 2).sum(-1))
    return np.clip((d - 16) / 26, 0, 1)

def verdor(rgb):
    return rgb[..., 1] - np.maximum(rgb[..., 0], rgb[..., 2])

def mascara_hera(rgb, fechar=5):
    m = (verdor(rgb) > 3).astype(np.uint8) * 255
    M = Image.fromarray(m).filter(ImageFilter.MaxFilter(fechar)).filter(ImageFilter.MinFilter(fechar))
    M = M.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(0.7))
    return np.asarray(M).astype(float) / 255

def salvar(rgb, a, nome, meta, exib):
    rgba = np.dstack([rgb, np.clip(a, 0, 1) * 255]).astype(np.uint8)
    p = os.path.join(OUT, nome)
    Image.fromarray(rgba, 'RGBA').save(p, optimize=True)
    meta[nome] = dict(nativo=[rgba.shape[1], rgba.shape[0]], exibicao=exib, bytes=os.path.getsize(p))

def nivelar_h(rgb, raio=40):
    """Tira as manchas largas ao longo do comprimento da tabua (o ladrilho repetido nao mostra 'a mancha de novo')."""
    l = luma(rgb / 255.0).mean(0)
    k = np.ones(2 * raio + 1) / (2 * raio + 1)
    lp = np.pad(l, raio, mode='reflect'); suave = np.convolve(lp, k, 'valid')
    fator = (suave.mean() / np.maximum(suave, 1e-3))[None, :, None]
    return np.clip(rgb * fator, 0, 255)

def sem_costura_h(rgb, a, banda):
    """Ladrilho horizontal: as ultimas 'banda' colunas entram em degrade sobre as primeiras."""
    w = rgb.shape[1] - banda
    t = np.linspace(0, 1, banda)[None, :, None]
    out = rgb[:, :w].copy(); oa = a[:, :w].copy()
    out[:, :banda] = rgb[:, w:] * (1 - t) + rgb[:, :banda] * t
    oa[:, :banda] = a[:, w:] * (1 - t[..., 0]) + a[:, :banda] * t[..., 0]
    return out, oa

def sem_costura_v(rgb, a, banda):
    h = rgb.shape[0] - banda
    t = np.linspace(0, 1, banda)[:, None, None]
    out = rgb[:h].copy(); oa = a[:h].copy()
    out[:banda] = rgb[h:] * (1 - t) + rgb[:banda] * t
    oa[:banda] = a[h:] * (1 - t[..., 0]) + a[:banda] * t[..., 0]
    return out, oa

def inpaint(rgb, buraco, passos=60):
    """Difusao simples: preenche 'buraco' (bool) com a media dos vizinhos validos."""
    c = rgb.copy(); ok = ~buraco
    for _ in range(passos):
        soma = np.zeros_like(c); n = np.zeros(c.shape[:2])
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            sc = np.roll(c, (dy, dx), (0, 1)); so = np.roll(ok, (dy, dx), (0, 1))
            soma += sc * so[..., None]; n += so
        novo = buraco & (n > 0)
        c[novo] = soma[novo] / n[novo][:, None]
        ok = ok | novo; buraco = buraco & ~novo
        if not buraco.any():
            break
    return c

meta = {}
def corte(x0, y0, x1, y1, base=img):
    return base[y0:y1, x0:x1].copy()

# ---------------------------------------------------------------- 1. tabua (prateleira de cada fileira e cornija)
# Tabua de cima da imagem: y 149..179 (face de cima clara + frente). Trecho limpo x 470..1010.
t = corte(470, 148, 1010, 180); ta = alfa_do_fundo(t); t = nivelar_h(t)
t, ta = sem_costura_h(t, ta, 60)
salvar(tratar(t, **MADEIRA), ta, 'tabua-meio.png', meta, 'altura 20 (ladrilho horizontal; largura do ladrilho 300)')
# Ponta direita da mesma tabua (a esquerda e o espelho).
p = corte(1160, 148, 1250, 180); pa = alfa_do_fundo(p)
salvar(tratar(p, **MADEIRA), pa, 'tabua-ponta.png', meta, '56 x 20 (direita; espelhar para a esquerda)')

# ---------------------------------------------------------------- 2. base (tabua grossa de baixo)
b = corte(300, 585, 900, 631); ba = alfa_do_fundo(b); b = nivelar_h(b)
b, ba = sem_costura_h(b, ba, 80)
salvar(tratar(b, **MADEIRA), ba, 'base-meio.png', meta, 'altura 30 (ladrilho horizontal; largura do ladrilho 339)')
bp = corte(104, 585, 129, 631); bpa = alfa_do_fundo(bp)
salvar(tratar(bp, **MADEIRA), bpa, 'base-ponta.png', meta, '16 x 30 (esquerda; espelhar para a direita)')

# ---------------------------------------------------------------- 3. lira limpa (coluna da esquerda, com pe)
esp = img[:, ::-1].copy(); g = np.zeros_like(esp); g[:, 10:] = esp[:, :-10]   # coluna da direita espelhada e alinhada (dx = -10)
def verde_suave(im):
    m = (verdor(im) > -2).astype(np.uint8) * 255
    M = Image.fromarray(m).filter(ImageFilter.MaxFilter(7)).filter(ImageFilter.GaussianBlur(2))
    return np.asarray(M).astype(float) / 255
vA, vG = verde_suave(img), verde_suave(g)
w = np.where(vG > 0.05, np.clip(1 - vA, 0, 1), 0)[..., None]
mist = g * (1 - w) + img * w
X0, Y0, X1, Y1 = 66, 180, 242, 596
L = mist[Y0:Y1, X0:X1].copy()
resto = mascara_hera(L, 3) > 0.3                    # folhas que sobraram nas duas fontes
La = alfa_do_fundo(L)
# folha sobre o fundo: some; folha sobre a madeira: difusao a partir da madeira vizinha
fundo_perto = np.asarray(Image.fromarray(((alfa_do_fundo(np.where(resto[..., None], 0, L)) < 0.2) * 255).astype(np.uint8))
                         .filter(ImageFilter.MinFilter(5))).astype(bool)
La[resto & fundo_perto] = 0
L = inpaint(L, resto & ~fundo_perto)
# retoque: restos de folha no braco de fora da lira (caixa x 20..70, y 220..336 do recorte).
# Por linha, a borda do braco e o primeiro pixel de madeira (vermelho bem acima do verde e do azul); o que esta
# fora dela some, o que esta dentro e verde e refeito so a partir da madeira.
cx0, cy0, cx1, cy1 = 20, 220, 70, 336
madeira = ((L[..., 0] - L[..., 2]) > 40) & ((L[..., 0] - L[..., 1]) > 24) & (L[..., 0] > 70)
for y in range(cy0, cy1):
    xs = np.where(madeira[y, cx0:cx1 + 30])[0]
    borda = cx0 + (xs[0] if len(xs) else cx1)
    La[y, cx0:borda] = 0
sub = L[cy0:cy1, cx0:cx1]
buraco = np.zeros(L.shape[:2], bool)
buraco[cy0:cy1, cx0:cx1] = ~madeira[cy0:cy1, cx0:cx1] & (La[cy0:cy1, cx0:cx1] > 0.5)
fonte_ok = madeira & ~buraco
c = L.copy(); ok = fonte_ok.copy(); alvo = buraco.copy()
for _ in range(80):
    soma = np.zeros_like(c); n = np.zeros(c.shape[:2])
    for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        sc = np.roll(c, (dy, dx), (0, 1)); so = np.roll(ok, (dy, dx), (0, 1))
        soma += sc * so[..., None]; n += so
    novo = alvo & (n > 0)
    c[novo] = soma[novo] / n[novo][:, None]; ok |= novo; alvo &= ~novo
    if not alvo.any():
        break
L = c
# so a peca principal fica: fragmentos soltos (restos de folha sobre o fundo) somem
from scipy import ndimage
rot, n = ndimage.label(La > 0.25)
if n > 1:
    tam = ndimage.sum(np.ones_like(La), rot, range(1, n + 1))
    principal = rot == (1 + int(np.argmax(tam)))
    perto = ndimage.binary_dilation(principal, iterations=2)
    La = np.where(perto, La, 0)
LIRA = dict(MADEIRA, ganho=MADEIRA['ganho'] * 0.88)   # Olhar de fora: a lira competia com as capas; um degrau mais escura que as tabuas
salvar(tratar(L, **LIRA), La, 'lira.png', meta, '80 x 188 (esquerda; espelhar para a direita)')

# ---------------------------------------------------------------- 4. poste (ladrilho vertical, entre uma lira e a seguinte)
po = corte(214, 228, 242, 340); poa = alfa_do_fundo(po)
po, poa = sem_costura_v(po, poa, 24)
salvar(tratar(po, **MADEIRA), poa, 'poste.png', meta, 'largura 13 (ladrilho vertical; altura do ladrilho 41)')

# ---------------------------------------------------------------- 5. hera (so as folhas, sem a madeira de tras)
ha = corte(60, 80, 500, 490); hm = mascara_hera(ha)
salvar(tratar(ha, **HERA), hm, 'hera-alto.png', meta, '200 x 186 (canto de cima, a esquerda)')
hb = corte(920, 370, 1290, 640); hbm = mascara_hera(hb)
salvar(tratar(hb, **HERA), hbm, 'hera-baixo.png', meta, '168 x 123 (canto de baixo, a direita)')

# ---------------------------------------------------------------- 6. sombra de contato da capa (bitmap unico, reutilizado)
# 152 x 40 nativo (exibido 152 x 40 a 1x: e borrado, nao perde nitidez). Elipse achatada sob a base da capa.
sw, sh = 304, 80
yy, xx = np.mgrid[0:sh, 0:sw]
cx, cy = sw / 2, sh * 0.38
d = ((xx - cx) / (sw * 0.40)) ** 2 + ((yy - cy) / (sh * 0.22)) ** 2
s = np.clip(1 - d, 0, 1) ** 1.6 * 0.70
S = Image.fromarray((s * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(6))
s = np.asarray(S).astype(float) / 255
sombra = np.dstack([np.full((sh, sw), 3), np.full((sh, sw), 6), np.full((sh, sw), 12), s * 255]).astype(np.uint8)
Image.fromarray(sombra, 'RGBA').save(os.path.join(OUT, 'sombra-capa.png'), optimize=True)
meta['sombra-capa.png'] = dict(nativo=[sw, sh], exibicao='152 x 40, centrada na base da capa (metade acima, metade abaixo)',
                               bytes=os.path.getsize(os.path.join(OUT, 'sombra-capa.png')))

# ---------------------------------------------------------------- 7. referencia: amostras de cor (modelo x tratado)
amostras = {'madeira-media': (111, 67, 38), 'madeira-brilho': (242, 206, 158), 'madeira-sombra': (56, 32, 18),
            'hera-media': (86, 128, 46), 'hera-brilho': (150, 190, 90)}
cores = {}
for k, v in amostras.items():
    par = HERA if k.startswith('hera') else MADEIRA
    t2 = tratar(np.array([[v]], float), **par)[0, 0]
    cores[k] = dict(modelo='#%02X%02X%02X' % v, tratado='#%02X%02X%02X' % tuple(int(round(x)) for x in t2))
meta['_cores'] = cores
with open(os.path.join(OUT, 'assets.json'), 'w', encoding='utf-8') as f:
    json.dump(meta, f, ensure_ascii=False, indent=2)
print(json.dumps(meta, ensure_ascii=False, indent=2))
