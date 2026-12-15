#!/bin/sh
# Gera os prints do protótipo com o Brave em modo headless (Chromium). Uso: sh fonte/prints.sh
B="/c/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe"
D="$(cd "$(dirname "$0")/.." && pwd -W)"
p(){ # nome largura altura query
  "$B" --headless=new --disable-gpu --hide-scrollbars=false --force-device-scale-factor=1 --window-size=$2,$3 --virtual-time-budget=4000 \
    --screenshot="$D/prints/$1.png" "file:///$D/index.html?limpo=1&$4" >/dev/null 2>&1
  echo "$D/prints/$1.png"
}
for v in inteira tabuas g3; do
  p "$v-varias" 1280 800 "s=varias&v=$v"
done
p inteira-vazia 1280 800 "s=vazia&v=inteira"
p g3-vazia 1280 800 "s=vazia&v=g3"
p inteira-uma 1280 800 "s=uma&v=inteira"
p inteira-varias-fim 1280 800 "s=varias&v=inteira&rolar=fim"
p inteira-busca 1280 800 "s=busca&v=inteira"
p inteira-busca-vazia 1280 800 "s=busca-vazia&v=inteira"
p inteira-importando 1280 800 "s=importando&v=inteira&rolar=fim"
p inteira-arrastar 1280 800 "s=arrastar&v=inteira"
p inteira-foco 1280 800 "s=foco&v=inteira"
p inteira-estreita 1100 760 "s=varias&v=inteira"
p inteira-estreita-vazia 1100 760 "s=vazia&v=inteira"
p inteira-1920 1920 1080 "s=varias&v=inteira"
p inteira-1366 1366 768 "s=varias&v=inteira"
p inteira-resumo 1280 800 "s=resumo&v=inteira"
p inteira-erro-carga 1280 800 "s=erro-carga&v=inteira"
