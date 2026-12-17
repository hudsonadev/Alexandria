# Gosto do gestor — ALEXANDRIA

> Arquivo do projeto (copiado do modelo da skill deslop em 2026-12-07). Escolhas, recusas e exceções. Leia antes de qualquer tela.

## Papel das telas (confirmado pelo gestor em 2026-12-07)

- **Estante:** "A Estante existe para levar você de volta à leitura ou ao próximo livro em segundos. Ela não é a tela de gerenciar arquivos."
- **Leitor:** "O Leitor existe para ler por muito tempo e marcar o que importa. Ele não é a tela de organizar a biblioteca."

## Escolhas

- 2026-12-07 · **Nome do sistema: ALEXANDRIA** (definido pelo gestor ao escolher a rota A). Substitui o nome provisório "Biblioteca Digital Pessoal" nas telas. A entrada no código segue DEC-007 (G5).
- 2026-12-07 · **Identidade: Rota A, "Alexandria à noite"** (ref-a). Escura, uma luz só (ouro de lâmpada). Receita em `receitas.md`.
- 2026-12-07 · **Rota B, "Washi e sumi"** (ref-b): o gestor quer guardar como **tema possível no futuro**. Ela fica em `design/rotas/rota-b/` como histórico. Troca de tema **não** faz parte do MVP e não foi desenhada.
- 2026-12-07 · **Organização:** o Leitor é uma segunda visão que ocupa a janela. Não fica lado a lado com a Estante.
- 2026-12-07 · **Tamanho do pedido:** Fluxo (Estante e Leitor ligados, com Olhar de fora por caminho).
- 2026-12-07 · **Dose de acabamento: Média** (escolha do gestor; a recomendação era Leve). Grão de papiro e sombra das capas. Para manter o contraste AA, o grão ficou com alfa 0,05 e só na faixa Continuar e no painel (não em diálogos, menus nem texto corrido). Receita em `receitas.md`.
- 2026-12-07 · **Régua do Leitor:** dica ao passar o mouse em cada marca ("p. 103 · Destaque · clique para ir"). Sem legenda fixa.
- 2026-12-07 · **Diálogos que apagam:** aplicar tudo. Dizer o que se perde antes do botão; padrão na opção segura; botão destrutivo em terracota com texto que nomeia a ação; restaurar com "Fazer backup antes" e foco em Cancelar.
- 2026-12-07 · **Desfazer remoção:** não entra no MVP.
- 2026-12-07 · **Importação:** progresso na barra do topo, avisos no canto inferior direito. Quando o aviso cobriria o livro citado, a estante rola para deixar o livro à vista.
- 2026-12-07 · **Busca no Leitor:** campo "Buscar neste livro" e aba Resultados no painel. A busca da Estante diz sempre "no título ou autor".
- 2026-12-07 · **Textos e formas:** aplicar todas as correções do Olhar de fora (rodada 1).
- 2026-12-07 · **Faixa Continuar em 1920:** fica como está.
- 2026-12-07 · **Fim de importação:** aviso de resumo só quando houve pulados ou falhas ("Importação concluída: 2 entraram, 3 pulados" + nomes).
- 2026-12-07 · **Excluir nota:** confirmação na própria linha ("Excluir esta nota?" Excluir · Manter, foco em Manter).
- 2026-12-07 · **Aviso de remoção:** ícone de lixeira no lugar do X.
- 2026-12-08 · **Partida, falhas e barra de título** (aprovado pelo gestor: "Aprovar como está" e "Aplicar os quatro"). Desenho em `design/alexandria/partida/` (PARTIDA.md, index.html, prints/).
  - Papel: "As janelas de partida existem para dizer, em uma leitura, por que o ALEXANDRIA não abriu, que nada se perdeu e qual é o próximo passo. Elas não são telas de diagnóstico técnico." · "A barra de título existe para mover, redimensionar e fechar a janela sem quebrar a noite da Rota A. Ela não é lugar de marca nem de informação."
  - Barra de título em **faixa própria de 32 px** acima das barras do G3 (recusada: botões dentro da barra do app).
  - Erro de partida em **janela própria e pequena**; a principal não abre (recusada: janela principal vazia com diálogo).
  - **Terracota no Fechar com o mouse em cima** (recusado: vermelho do Windows).
  - Textos honestos e com o próximo passo; "Nada foi alterado." em mármore, em linha própria. Na janela do WebView2 só se copia o endereço (sem abrir navegador). Segunda instância só com Fechar. Falha fatal fora da interface: só log.
  - Mantidos de propósito: linha do caminho do log junto do botão "Abrir pasta de logs"; faixa de título vazia à esquerda na janela principal; caminho do log só nas janelas de partida.
  - Olhar de fora (rodada 2): aplicar os quatro ajustes de texto (menu de três pontos, "voltou a ser como era antes", aviso da nota em digitação na segunda instância e no "precisa fechar").
- 2026-12-08 · **Diálogo de duplicata, caixa sem contagem nem nomes** (DEC-023, gestor: "Sim, mudar e seguir"). Antes: "Fazer o mesmo com os outros 2 repetidos desta importação (republica.pdf e odisseia-trad.pdf)". Agora: "Fazer o mesmo com os próximos repetidos desta importação". Motivo: o fluxo só descobre a repetição ao copiar cada arquivo, então não sabe antes quantos nem quais serão; prometer contagem e nomes seria texto desonesto. Os nomes dos pulados continuam no resumo do fim. Regra: com 0 arquivos faltando, sem a caixa e sem "Os outros arquivos esperam sua resposta."; com 1 faltando, só a frase; com 2 ou mais, frase e caixa. Novo estado `estante-duplicata-ultimo`.
- 2026-12-08 · **Pós-MVP:** "Restaurar backup" direto na janela de banco danificado (a partida não restaura).
- 2026-12-09 · **Estante de madeira, opção A "Estante inteira"** (DEC-024 direção, DEC-025 aprovação; gestor: "Adote tudo"). Modelo: `design/alexandria/estante-com-lira.jpeg`, de autoria do gestor ("é minha"; pode mandar versão maior, sem bloquear). Desenho: `design/alexandria/estante-madeira/`.
  - Escolhido: cornija, lira de cada lado em cada fileira, tábuas, base, hera nos dois cantos; tratamento de cor "noite"; mísulas fora; abaixo de 1200 px só tábuas e base; estante vazia = o móvel com a mensagem no vão (sem a esfera).
  - Recusado: opção B "Só tábuas" (do modelo sobrava só a madeira); cores do modelo sem tratamento (a madeira competiria com o ouro); liras na janela estreita.
  - Aceito pelo gestor: a opção A tira uma capa por fileira em 1280, 1440 e 1600.
  - Revisão da Estante implementada: aplicar todas as correções e textos (cor da capa por Id, capa pendente neutra, hover de capa, realce em mármore, "Solte para importar", sombra de capa em bitmap). Textos em `receitas.md`.
  - Olhar de fora (2026-12-09): lira e hera ficaram um degrau mais escuras e o véu de arrastar mais forte; o resto foi mantido por decisão já tomada (ver ESTANTE-MADEIRA.md seção 9).
- 2026-12-09 · **Gaveta do Leitor empurra a página** (DEC-026, spike E3-S1). Barra de título: margem de maximizada 2× `WindowResizeBorderThickness`, `GlassFrameThickness=1`, WebView2 a 6 px da borda, glifos retos como retângulos de 1 DIP; plano B DWM descartado.
- 2026-12-10 · **Erros do Leitor e pendências do Leitor (E3-5)** (gestor: "Adote tudo", DEC-029). Desenho em `design/alexandria/leitor-erros/` (LEITOR-ERROS.md, index.html, prints/).
  - Papel: "Os estados de erro do Leitor existem para dizer, numa leitura, por que este livro não abriu ou parou, que as marcas dele continuam salvas, e qual é a próxima saída. Eles não são telas de diagnóstico técnico nem de organizar a biblioteca."
  - Escolhido: erro como **bloco de texto de 440 no lugar da página**, com filete terracota (recusada: silhueta da página com a mensagem dentro). Título pela causa; linha firme em mármore; Detalhes recolhido só quando o próximo passo pode ser relatar; "Voltar à biblioteca" no corpo só quando é a única saída.
  - **Desfazer ao excluir marcador:** na própria linha, 5 s (recusados: sem desfazer; confirmar na linha).
  - **Ctrl+O no Leitor:** seletor sem sair do livro; com arquivos, volta à Estante e importa lá; cancelado, nada muda.
  - **Diálogo de remover conta marcadores, destaques e notas** (Estante e Leitor).
  - **Painel só de leitura** nos erros em que o livro existe (PDF sumido, com senha, inválido), a partir do E4.
  - Respostas de design: "Abrindo do início"; anel de foco da página mantido (`:focus-visible`); quadrado de posição da régua cheio de ouro quando a página atual tem marca; vão de 4 no zoom; F6 entra na barra pelo campo da página.
- 2026-12-12 · **Backup e restauração (E6-5)** (gestor: respostas 1A, 2A, 3A, 4A e "Contagem, aprovo"). Desenho em `design/alexandria/backup-restauracao/` (BACKUP-RESTAURACAO.md, index.html, prints/).
  - Papel: "O backup e a restauração existem para guardar a biblioteca inteira (livros, marcadores, destaques e notas) num arquivo fora do computador e trazê-la de volta sem surpresa. Eles não são telas de gerenciar arquivos nem de diagnóstico técnico."
  - Escolhido (1A): backup começa pelo menu … com o destino lembrado e corre **na barra**, com a biblioteca usável e o bloqueio visível. Recusado: diálogo de confirmação e progresso modal (o `estante-backup` do G3 fica só como histórico).
  - Escolhido (2A): antes de reiniciar, "Reiniciando para concluir a restauração"; "Restaurado" só na volta, quando é verdade.
  - Escolhido (3A): a pasta `dados.anterior` pendente é checada **logo ao escolher o arquivo**, antes de preparar.
  - Escolhido (4A): a falha de partida da restauração tem "Abrir a pasta do ALEXANDRIA".
  - Escolhido (T-4): na inspeção, **só a contagem** dos livros sem PDF, sem mudar o formato do backup; os títulos aparecem na volta.
  - Olhar de fora (2026-12-12): etapas viraram "Copiando/Conferindo N de M arquivos"; `dados.anterior` se **move**, nunca se apaga; a falha de partida diz a pasta e o passo; "menu de três pontos, no alto da biblioteca"; sem a frase "o que for anotado agora se perde". Mantidos por decisão: Cancelar o backup sem confirmação; lista de ausentes sem ação (Localizar o PDF é pós-MVP).
  - Revisão na implementação (2026-12-12, gestor: "Sim, aplicar e iniciar E5-1"): **Editar informações fica bloqueado** durante backup, preparo e restauração agendada (o desenho dizia "continua"; a lógica manda). Textos novos da Demeter **aprovados**, registrados em BACKUP-RESTAURACAO.md seção 17, com revisão final no G6 (sugestões R-1 a R-6 lá, não aplicadas).
  - Escolhido (2026-12-12): **item desabilitado de menu = cor tinta3, nunca opacidade .45.** Motivo: contraste do texto (tinta3 sobre pedra 5,29:1; a .45 cairia para 2,05–3,70:1). Vale para todos os menus do app.
- 2026-12-12 · **Busca no Leitor (E5-4)** (gestor: DEC-042 "1-A;2-ocorrências;3-não;4-primeiras 200" e depois "1 A, 2 A, aprovo o desenho"). Desenho em `design/alexandria/busca-no-leitor/` (BUSCA-NO-LEITOR.md, index.html, prints/).
  - Papel: "A busca no Leitor existe para levar você, em segundos, a cada lugar deste livro onde uma palavra aparece, e para dizer com franqueza quando não dá para buscar. Ela não é a tela de pesquisar a biblioteca nem de diagnosticar o PDF."
  - Escolhido (Q-03): busca **ao digitar**, 250 ms depois da última tecla, com **prefixo no último termo também no Enter** (substitui em parte a DEC-021). Recusados: prefixo só enquanto digita (a contagem mudaria no Enter) e só no Enter com palavra exata.
  - Escolhido (Q-08): o N conta **ocorrências**.
  - Escolhido: abaixo de 1180 px a gaveta **não abre sozinha** com a busca.
  - Escolhido (contra a recomendação de 500): a lista mostra **as primeiras 200**; a contagem é do livro inteiro.
  - Escolhido: a régua mostra **tiques de todas as páginas com ocorrência**, mesmo com a lista cortada (recusado: trilho tracejado depois da última página listada).
  - Escolhido: livro sem busca (A-07) **não promete** nova tentativa no E5-4; a frase entra com o E5-5. "Tentar de novo" manual é futuro.
  - Olhar de fora (2026-12-12): textos mais simples ("preparar a busca" no lugar de "ler o texto"; "não deu para mostrar onde"; "Nenhuma ocorrência"; alcance das setas no fim da lista; saída "importe outra cópia"; "Falhou" no campo). Mantidos por decisão: prefixo sem aviso, 1º Enter a partir da página atual, abas do G3 durante a busca, contorno e véu sutis (ouro nunca na busca).
  - Não aprovado: F3/Shift+F3 como próxima/anterior (proposta opcional R-B6).
- 2026-12-14 · **Lacunas do E7-5: arquivo alterado, excluir destaque, nota não salva** (gestor, DEC-049: "1 faixa com o livro já aberto e o X para dispensar.; 2 faixa volte em toda abertura até a pessoa dispensar, que a dispensa valha para aquela versão do arquivo e que o selo "PDF alterado" fique na Estante enquanto o arquivo for diferente.; 3 "Descartar…" no lugar de "Excluir nota", com confirmação na própria linha.; 4 janela própria pequena; 5 aprovar; 6 deixar como está"). Desenho em `design/alexandria/e7-5-lacunas/` (E7-5-LACUNAS.md, index.html, prints/).
  - Papéis: "O aviso de arquivo alterado existe para dizer, sem interromper a leitura, que o PDF deste livro não é mais o que entrou na biblioteca e que as marcas podem estar fora do lugar, com as saídas que existem hoje. Ele não é a tela de aceitar o arquivo novo nem de reposicionar destaques." · "O estado de nota não salva existe para garantir que nenhum texto se perde sem a pessoa pedir, e para dar a ela uma saída (salvar, copiar ou descartar). Não é tela de diagnóstico do banco."
  - Escolhido: faixa com o livro aberto (recusada: tela antes de abrir com "Abrir assim mesmo"); faixa volta até o X, dispensa por versão do arquivo; selo "PDF alterado" enquanto o arquivo difere; desfazer de 5 s no destaque sem nota (o trecho sai da página na hora); "Descartar…" no lugar de "Excluir nota" enquanto não salvo, com confirmação na linha; Pronto some no Não salvo; janela própria pequena ao fechar o app.
  - Mantido por decisão: texto do A-02; Desfazer sem tempo visível (padrão do marcador); destaque com nota sem desfazer.
  - Não aplicado ("deixar como está"): "Ver nota" no aviso de destaque excluído com nota; aviso na Estante depois de sair com texto copiado; arquivo de resgate da nota.
  - Partida: estado `partida-copia-falhou` aprovado (texto da Newt), em `partida/PARTIDA.md`.
- 2026-12-14 · **Marca e ícone do app: o farol, uma luz só** (G6, pedido do gestor; resposta literal "B e trocar a esfera", em `memory/APPROVALS.md`). Desenho em `design/alexandria/icone/` (index.html com as três propostas, `MARCA.md` com a especificação, `final/` com SVG, PNG e prova).
  - Papel: "A marca existe para achar o ALEXANDRIA num relance entre outras janelas e atalhos, e para dizer que é a biblioteca da noite. Ela não é ilustração nem lugar para escrever o nome."
  - Escolhido: proposta B, o Farol de Alexandria em três andares de pedra com a única luz acesa no alto. **A esfera armilar sai de todo lugar** (barra da Estante, faixa das janelas pequenas); um símbolo só dentro e fora do app.
  - Recusados: A, esfera armilar (em 16 e 24 lia como globo/"internet"); C, frontão sobre lombadas (no pequeno virava pictograma de banco). Lira da Estante como marca: descartada (é cenário, sem ouro; vira ruído abaixo de 48).
  - Acabamento na finalização (sem mudar o desenho): andar do meio em tinta2 em 24/20/16; 20, 40, 48 e 64 com desenho próprio; imagem pequena do Inno 58 × 58 com fundo transparente (Inno 6.7).
  - Janela pequena inativa: a torre fica tinta3 e **a luz apaga** (a janela da lanterna vira a cor da pedra). Troca de estado, sem animação.
- **Layout do G3: aguardando aprovação do G3** (a aprovação formal será pedida ao gestor pela coordenação).

- 2026-12-17 · **Capa do livro na Estante (1.1.0, DEC-055): escolhas do gestor.** Respostas de 2026-12-16 e aprovação "Aprovo tudo" de 2026-12-17 (`memory/APPROVALS.md`). Especificação: `design/alexandria/capa-do-livro/CAPA-DO-LIVRO.md`.
  - Papel: o livro se reconhece antes de ler o título. A imagem da página leva de volta à leitura; a legenda continua com título e autor.
  - Largura (resposta 1): altura fixa 168; largura pela proporção da página, entre 100 e 132; página inteira, sem recorte. Escolhido a opção (b), contra a recomendação (a).
  - Legenda sob a capa (resposta 2): como hoje.
  - Página 1 só com texto ou em branco (resposta 3): mostrar a página assim mesmo. Sem regra automática de "página sem capa". Escolhido contra a recomendação (a).
  - Tom (resposta 4): véu de noite de 8% sobre a imagem. Escolhido contra a recomendação (a).
  - Outra página (resposta 5): menu "Usar esta página como capa" no Leitor e seção Capa em Editar informações (Página 1, Página N, Capa desenhada). Escolhida a tela do print, opção (a). A opção de só digitar o número em Editar informações não foi escolhida.
  - Alto contraste da capa (resposta 6): fora da 1.1.0.

## Pós-MVP registrado (não desenhar sem novo pedido)

- Página papiro / página invertida para leitura noturna.
- OCR para PDF digitalizado.
- Busca dentro de todos os livros.
- Histórico de importações.
- Desfazer remoção.
- Lembrete de backup.
- Pedir a senha do PDF protegido na hora de importar.
- Listar no diálogo de restaurar quais livros e notas se perdem (só contagens no MVP). *Sugestão do Olhar de fora, não aprovada pelo gestor.*
- Contador de marcas e notas na capa da Estante. *Sugestão do Olhar de fora, não aprovada pelo gestor.*
- "Desfazer" depois de marcar ou destacar no Leitor. *Sugestão, não aprovada pelo gestor.*
- Exportar anotações antes de remover um livro. *Sugestão, não aprovada pelo gestor.*
- **"Localizar o PDF…"** no erro de arquivo ausente (A-01): escolher o arquivo, conferir o hash e recolocá-lo, mantendo as anotações. *Registrado como pós-MVP pelo gestor em 2026-12-10 (DEC-029).*

## Recusas / vetos

- Vetos de partida da skill: interruptor decorativo, card com informação demais, rótulo redundante, texto de enchimento, duas ações equivalentes lado a lado, sombra exagerada, blob por blur, layout de card genérico.
- Não misturar rotas: nada de vermelhão, washi ou selo 読 da rota B na ALEXANDRIA.

- Capa do livro (1.1.0, 2026-12-17): recorte central fixo de 120 × 168; legenda só no foco; imagem sem véu; regra automática de "página sem capa" (só texto ou em branco); tela de alto contraste nesta versão. Descartados no desenho da Orochi (2026-12-16); prints em `design/alexandria/capa-do-livro/prints/descartado/`.

## Exceções ao checklist

- **Ilustração / segundo elemento temático (madeira da estante):** a estante de madeira com lira e hera na Estante é **cenário**, não efeito. Alcance: só a grade da Estante e a estante vazia. Condições: sem brilho, sem movimento, sem ouro, nenhum texto sobre ela. Fora disso, ilustração e ornamento voltam a contar como sinal. Motivo: pedido do gestor (DEC-024/025).
- **Ouro fora de ação/progresso/foco/marcas do usuário (marca do app, 2026-12-14):** a janela da lanterna do farol é ouro. Alcance: só a marca (barra da Estante, faixa das janelas pequenas, ícone do sistema e imagens do instalador), e só aquela janela; o resto da torre é pedra (tinta2/mármore). Motivo: é a "uma luz só" da Rota A em forma de objeto, aprovada pelo gestor. Fora da marca, ouro decorativo volta a contar como sinal.
- **Degradê (estetica-ia #1):** um único degradê tonal de ouro (o "feixe de luz"), só na faixa "Continuar" da Estante. Motivo: é o efeito temático (a luz do planetário/Alexandria) e marca o único livro em leitura. Fora dessa faixa, o sinal volta a contar.

## Referências que trouxe

- `referencias/ref-a` (10 imagens: biblioteca de Alexandria, biblioteca, farol, memento mori, noite na Grécia, papiro 1 e 2, planetário, templo de Ártemis, Zeus). A noite na Grécia, a biblioteca e o planetário deram a paleta (azul-noite e luz dourada). O memento mori deu a caixa-alta condensada.
- `referencias/ref-b` (11 imagens, tema japonês): rota B, guardada.
