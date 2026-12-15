#!/bin/sh
# Prints do protótipo das lacunas do E7-5 com o Brave headless (Chromium), 1x. Mesmo método de busca-no-leitor/fonte/prints.sh.
# Uso: sh fonte/prints.sh [estado...]   Sem argumentos, gera todos os estados (lidos do index.html) nos dois tamanhos e o indice.png.
B="/c/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe"
D="$(cd "$(dirname "$0")/.." && pwd -W)"
E="$*"
[ -z "$E" ] && E="$(grep -o '^  "[a-z0-9-]*":\[' "$D/index.html" | sed 's/^  "\([a-z0-9-]*\)".*/\1/')"
for s in $E; do
  for t in 1280x800 1024x700; do
    w=${t%x*}; h=${t#*x}
    "$B" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --force-device-scale-factor=1 --window-size=$w,$h --virtual-time-budget=3000 \
      --screenshot="$D/prints/$s-$t.png" "file:///$D/index.html?limpo=1&w=$w&h=$h&s=$s" >/dev/null 2>&1
  done
  echo "$s"
done
"$B" --headless=new --disable-gpu --force-device-scale-factor=1 --window-size=1280,1400 --virtual-time-budget=3000 --screenshot="$D/prints/indice.png" "file:///$D/index.html" >/dev/null 2>&1
