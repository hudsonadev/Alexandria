#!/bin/sh
# Prints do protótipo (Brave headless, 1x). Uso: sh fonte/prints.sh
# prints/ fica fora do git (capas de editoras). Os prints das opções descartadas ficam em prints/descartado/.
B="/c/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe"
D="$(cd "$(dirname "$0")/.." && pwd -W)"
p(){ # nome largura altura query
  "$B" --headless=new --disable-gpu --hide-scrollbars=false --force-device-scale-factor=1 --window-size=$2,$3 --virtual-time-budget=4000 \
    --screenshot="$D/prints/$1.png" "file:///$D/index.html?limpo=1&$4" >/dev/null 2>&1
  echo "$D/prints/$1.png"
}
p estante-1280x720 1280 720 "s=estante"
p estante-1024x700 1024 700 "s=estante"
p estante-rolada-1280x720 1280 720 "s=estante&rolar=300"
p estante-rolada-1024x700 1024 700 "s=estante&rolar=300"
p estante-foco-1280x720 1280 720 "s=estante&foco=1"
p estante-continuar-domcasmurro-1280x720 1280 720 "s=estante&cont=1"
p fileira-2x-1280x720 1280 720 "s=fileira&foco=1"
p estados-1280x1200 1280 1200 "s=estados"
p leitor-menu-1280x720 1280 720 "s=leitor-menu"
p leitor-aviso-1280x720 1280 720 "s=leitor-aviso"
p editar-1280x720 1280 720 "s=editar"
p editar-sem-escolha-1280x720 1280 720 "s=editar&ed=p1"
p editar-desenhada-1280x720 1280 720 "s=editar&ed=des"
