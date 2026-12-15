#!/bin/sh
# Prints da prova do ícone com o Brave headless (Chromium), 1x. Mesmo método de e7-5-lacunas/fonte/prints.sh.
# Uso: sh fonte/prints.sh [a b c]   Sem argumentos, gera as três propostas nas três vistas e o indice.png.
B="/c/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe"
D="$(cd "$(dirname "$0")/.." && pwd -W)"
P="$*"; [ -z "$P" ] && P="a b c"
for p in $P; do
  for v in tamanhos:1280x1070 contexto:1280x620 instalador:1280x620; do
    n=${v%%:*}; t=${v#*:}; w=${t%x*}; h=${t#*x}
    "$B" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --force-device-scale-factor=1 --window-size=$w,$h --virtual-time-budget=3000 \
      --screenshot="$D/prints/$p-$n.png" "file:///$D/fonte/prova.html?p=$p&v=$n" >/dev/null 2>&1
    echo "$p-$n"
  done
done
"$B" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --force-device-scale-factor=1 --window-size=1280,2400 --virtual-time-budget=3000 --screenshot="$D/prints/indice.png" "file:///$D/index.html" >/dev/null 2>&1
