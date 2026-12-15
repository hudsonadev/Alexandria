#!/bin/sh
# Prints do protótipo com o Brave headless (Chromium), 1x. Uso: sh fonte/prints.sh [estado...]
B="/c/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe"
D="$(cd "$(dirname "$0")/.." && pwd -W)"
E="$*"
[ -z "$E" ] && E="abrindo-inicio arquivo-ausente arquivo-ausente-remover pdf-senha pdf-invalido pdf-invalido-detalhes viewer-indisponivel viewer-nao-respondeu viewer-versao viewer-caiu viewer-caiu-de-novo falha-abrir falha-ler livro-removido marcador-fora aviso-marcador pagina-erro painel-vazio regua-marcada zoom-foco pagina-foco marcador-desfazer arquivo-ausente-painel wireframe"
for s in $E; do
  for t in 1280x800 1024x700; do
    w=${t%x*}; h=${t#*x}
    "$B" --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 --window-size=$w,$h --virtual-time-budget=3000 \
      --screenshot="$D/prints/$s-$t.png" "file:///$D/index.html?limpo=1&w=$w&h=$h&s=$s" >/dev/null 2>&1
  done
  echo "$s"
done
"$B" --headless=new --disable-gpu --force-device-scale-factor=1 --window-size=1280,1100 --virtual-time-budget=3000 --screenshot="$D/prints/indice.png" "file:///$D/index.html" >/dev/null 2>&1
