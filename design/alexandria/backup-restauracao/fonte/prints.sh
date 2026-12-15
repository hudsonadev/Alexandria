#!/bin/sh
# Prints do protótipo com o Brave headless (Chromium), 1x. Uso: sh fonte/prints.sh [estado...]
# Sem argumentos, gera todos os estados listados no índice (lidos do próprio index.html) e o indice.png.
B="/c/Program Files/BraveSoftware/Brave-Browser/Application/brave.exe"
D="$(cd "$(dirname "$0")/.." && pwd -W)"
E="$*"
[ -z "$E" ] && E="wireframe menu-primeira seletor-pasta menu-lembrada backup-preparando backup-andamento backup-verificando backup-concluindo backup-bloqueio-geral backup-bloqueio-livro backup-bloqueio-arrastar menu-importando backup-ok backup-ok-ausentes backup-ausentes-lista menu-depois backup-erro-espaco backup-erro-indisponivel backup-erro-permissao backup-erro-app backup-erro-fat32 backup-erro-copia backup-erro-gravacao backup-erro-verificacao seletor-arquivo restaurar-conferindo restaurar restaurar-avisos restaurar-backup-antes restaurar-backup-feito recusa-nao-e-backup recusa-vazio recusa-danificado recusa-mais-novo recusa-suspeito recusa-ilegivel recusa-anterior preparando-verif preparando-extr preparando-conf preparo-erro-espaco preparo-erro-danificado preparo-erro-area preparo-erro-migracao preparo-erro-agendar reiniciando reinicio-falhou reinicio-cancelado volta-restaurado volta-restaurado-ausentes volta-falhou volta-nao-feita volta-ambiguo volta-anterior-pendente partida-irrecuperavel"
for s in $E; do
  for t in 1280x800 1024x700; do
    w=${t%x*}; h=${t#*x}
    "$B" --headless=new --disable-gpu --hide-scrollbars --allow-file-access-from-files --force-device-scale-factor=1 --window-size=$w,$h --virtual-time-budget=3000 \
      --screenshot="$D/prints/$s-$t.png" "file:///$D/index.html?limpo=1&w=$w&h=$h&s=$s" >/dev/null 2>&1
  done
  echo "$s"
done
"$B" --headless=new --disable-gpu --force-device-scale-factor=1 --window-size=1280,1600 --virtual-time-budget=3000 --screenshot="$D/prints/indice.png" "file:///$D/index.html" >/dev/null 2>&1
