# ALEXANDRIA: fluxo Estante → Leitor (G3, passos 3 a 5)

**Autora:** Orochi. **Status:** rodada 3 e respostas finais aplicadas (dose Média, decisões de 2026-12-07). **Aguardando aprovação do G3.** Identidade em `design/identidade/receitas.md`.
**Ver:** `fluxo.html` (caminhos com prints) · `prototipo.html?s=<estado>` (ao vivo) · `doses.html` (acabamento e Plano B de fonte) · `estados/index.json` (caminhos).

## 1. Papel das telas (confirmado pelo gestor)
- **Estante:** existe para levar você de volta à leitura ou ao próximo livro em segundos. Ela não é a tela de gerenciar arquivos.
- **Leitor:** existe para ler por muito tempo e marcar o que importa. Ele não é a tela de organizar a biblioteca.

## 2. Perguntas de prioridade

| | Estante | Leitor |
|---|---|---|
| Visita | Rápida: achar e abrir | Longa: a pessoa fica e explora |
| Job story | Quando abro o app, quero voltar ao livro onde parei, para continuar sem procurar | Quando leio, quero marcar e anotar sem sair da página, para reencontrar depois |
| Estado sem ler | Feixe de luz e capa grande = o livro em leitura. Filete ouro na base da capa = progresso | Ícone de marcador ouro = página marcada. Régua = posição e marcas no livro |
| Ação do estado | Uso normal: abrir o livro de Continuar. Estante vazia: Importar PDF | Nenhuma ação principal fixa. Com texto selecionado: Destacar / Anotar |
| Periferia | Menu … (backup), ordenação | Zoom, painel (recolhível) |
| Etapas da mesma tarefa | Importar → (duplicata?) → aparece na grade | Selecionar → Destacar → (Anotar) é uma sequência só na barra de seleção |

## 3. Estados (todos desenhados em `estados/`, dose Média)

| Estado (`?s=`) | Quando | O que muda |
|---|---|---|
| `estante-vazia` | Primeiro uso | Só marca e menu …; área de soltar arquivos e Importar PDF como ação principal |
| `estante-importando` | Importação em lote | O botão Importar PDF dá lugar a "Importando 2 de 5", trilho e "Parar importação" (os que já entraram ficam). O % aparece só na capa que está entrando; a próxima diz "Na fila" |
| `estante-duplicata` | Hash repetido (DEC-003), ainda faltam 2 ou mais arquivos para copiar | Diálogo. Padrão = Pular. "Os outros arquivos esperam sua resposta." Caixa "Fazer o mesmo com os próximos repetidos desta importação", sem contagem nem nomes: a repetição só é descoberta ao copiar cada arquivo (DEC-023). Marcada, a escolha vale até o fim desta importação; os pulados aparecem com nome no resumo final |
| `estante-duplicata-ultimo` | Hash repetido no último arquivo da importação | Mesmo diálogo, sem a caixa e sem "Os outros arquivos esperam sua resposta." (não há outros). **Regra:** com 0 arquivos faltando, sem frase e sem caixa; com 1 faltando, só a frase (a caixa pouparia no máximo uma pergunta, o mesmo esforço que marcá-la); com 2 ou mais, frase e caixa. "Faltando" = arquivos desta importação ainda não copiados depois do atual |
| `estante-sem-texto` | PDF digitalizado entrou | Aviso à direita: "entrou como PDF digitalizado. Dá para ler, marcar e anotar a página; só não dá para buscar nem destacar trechos." A capa citada recebe foco e a estante rola para ela ficar acima do aviso |
| `estante-importado` | Fim da importação | 13 livros; os novos (Política e a apostila) no fim. Como houve pulados, aviso "Importação concluída: 2 entraram, 3 pulados" com os nomes; fica até ser fechado. Sem pulados nem falhas, não há aviso |
| `estante-problema` / `estante-protegido` | Danificado / com senha (RF-027) | "Não deu para importar “x”", causa, "Ele não entrou na biblioteca.", o que fazer; Mostrar na pasta · OK |
| `estante` | Uso normal | Continuar + grade |
| `estante-foco` | Navegação por teclado | Contorno ouro de 2 px |
| `estante-busca` / `estante-busca-vazia` | Digitou na busca | Continuar some; cabeçalho "N livro(s) com “x” no título ou autor"; sem resultado: "Nenhum livro com “x” no título ou autor." + "Para buscar dentro de um livro, abra-o e use Ctrl+F." Limpar pelo X do campo ou Esc. Busca ignora acentos e maiúsculas |
| `estante-menu` → `estante-editar` | Clique direito ou … no livro | Menu (Abrir · Editar informações · Remover…) → diálogo de edição. Ao salvar, a legenda da capa muda; sem aviso |
| `estante-remover` → `estante-removido` | Remover… (padrão) | Rádio "Só da biblioteca" marcado; a perda das anotações vem antes, em mármore, e vale para as duas opções; botão "Remover" em perigo-contorno. Aviso com ícone de lixeira: "3 destaques e 1 nota apagados. O PDF continua na pasta da biblioteca." |
| `estante-remover-arquivo` → `estante-removido-arquivo` | Escolheu apagar o PDF | Botão vira "Remover e apagar o PDF" (perigo cheio). Aviso: "O PDF foi para a Lixeira do Windows." Sem desfazer (fora do MVP) |
| `estante-menu-geral` → `estante-backup` → `estante-backup-ok` (**substituídos em 2026-12-12**, ver backup-restauracao) | Menu … | Menu mostra "Último backup: 5 dez, 09:30 / D:\Backups". Progresso com destino, tamanho e Cancelar (apaga o arquivo incompleto). Aviso com caminho completo e Mostrar na pasta |
| `estante-restaurar` (**substituído em 2026-12-12** por `restaurar`/`restaurar-avisos`) | Restaurar backup… (depois de escolher o arquivo) | Caminho, contagens atual × backup, "Isso não pode ser desfeito." em linha própria; Fazer backup antes (faz e volta à pergunta) · Cancelar (foco) · Restaurar (perigo-contorno) |
| `estante-retorno` | Voltou do Leitor | Continuar atualizado ("Lido hoje, 15:12") |
| `leitor-abrindo` | Abriu o livro | Página-esqueleto com "Abrindo na p. 112"; painel já vem do banco |
| `leitor` | Lendo | Página, régua, painel (Marcadores 1 · Destaques 3 · Notas 2) |
| `leitor-marcado` | Ctrl+D | Ícone ouro cheio; marca na régua; item no painel; Marcadores 2 |
| `leitor-regua-dica` | Mouse ou foco numa marca da régua | Dica "p. 103 · Destaque · clique para ir" |
| `leitor-selecao` | Selecionou texto | Barra Destacar / Anotar com atalhos |
| `leitor-nota` | Anotar a seleção | A seleção vira destaque (pino na margem), item novo no painel em edição; Destaques 4 · Notas 3. Rodapé: Excluir nota · ✓ Salvo (estado, não botão) · Pronto |
| `leitor-nota-excluir` | Clicou Excluir nota | O rodapé vira "Excluir esta nota?" Excluir (perigo-contorno) · Manter (foco; Esc também mantém) |
| `leitor-busca` | Ctrl+F | "3 de 7 neste livro"; ocorrências contornadas em azul-noite (atual com fundo); tiques na régua; painel com abas "Resultados 7" e "Marcas e notas" |
| `leitor-painel-fechado` | F9 | Página centralizada na largura toda; busca continua pelas setas |
| `leitor-sem-texto` | PDF só imagem | Campo "Sem busca: PDF digitalizado" (Ctrl+F leva a ele e a dica explica); painel sem Destaques, com aviso; marcadores e notas de página funcionam |

**Backup e restauração (E6-5, aprovado em 2026-12-12; atualizado em 2026-12-12).** Os estados que faltavam aqui (seletor de arquivo, seletor de pasta, erro de backup) agora existem em `backup-restauracao/` (`index.html?s=<ID>`, prints `backup-restauracao/prints/<ID>-1280x800.png` e `-1024x700.png`, textos em `BACKUP-RESTAURACAO.md`). Eles **substituem** `estante-menu-geral`, `estante-backup`, `estante-backup-ok` e `estante-restaurar` da tabela acima, que ficam como histórico do G3 (o backup não é mais modal: resposta 1A).

| Grupo | IDs |
|---|---|
| Menu e começo | `menu-primeira` · `seletor-pasta` · `menu-lembrada` · `menu-importando` · `menu-depois` |
| Backup em andamento | `backup-preparando` · `backup-andamento` · `backup-verificando` · `backup-concluindo` |
| Bloqueio | `backup-bloqueio-geral` · `backup-bloqueio-livro` · `backup-bloqueio-arrastar` |
| Fim | `backup-ok` · `backup-ok-ausentes` · `backup-ausentes-lista` |
| Erro de backup | `backup-erro-espaco` · `-indisponivel` · `-permissao` · `-app` · `-fat32` · `-copia` · `-gravacao` · `-verificacao` |
| Restaurar | `seletor-arquivo` · `restaurar-conferindo` · `restaurar` · `restaurar-avisos` · `restaurar-backup-antes` · `restaurar-backup-feito` |
| Recusas | `recusa-nao-e-backup` · `-vazio` · `-danificado` · `-mais-novo` · `-suspeito` · `-ilegivel` · `-anterior` |
| Preparo | `preparando-verif` · `preparando-extr` · `preparando-conf` · `preparo-erro-espaco` · `-danificado` · `-area` · `-migracao` · `-agendar` |
| Reinício | `reiniciando` · `reinicio-falhou` · `reinicio-cancelado` |
| Volta | `volta-restaurado` · `volta-restaurado-ausentes` · `volta-falhou` · `volta-nao-feita` · `volta-ambiguo` · `volta-anterior-pendente` |
| Partida | `partida-irrecuperavel` |

Ainda **não** desenhados: nenhum estado de backup ou restauração pendente.

**Busca no Leitor (E5-4, APROVADO pelo gestor em 2026-12-12; DEC-042).** Estende `leitor-busca`, `leitor-painel-fechado` e `leitor-sem-texto` da tabela acima (que continuam valendo). Protótipo `busca-no-leitor/index.html?s=<ID>`, prints `busca-no-leitor/prints/<ID>-1280x800.png` e `-1024x700.png`, textos e regras em `busca-no-leitor/BUSCA-NO-LEITOR.md` (fonte da verdade da Demeter: seção 15). Busca ao digitar (250 ms) com prefixo no último termo; N = ocorrências; gaveta não abre sozinha; lista com as primeiras 200; tiques de todas as páginas com ocorrência.

| Grupo | IDs |
|---|---|
| Campo e digitação | `vazio-foco` · `digitando` · `buscando` |
| Resultados | `resultados` · `resultados-proxima` · `resultados-lista-foco` · `resultados-painel-fechado` · `resultados-gaveta` |
| Sem resultado e consulta | `sem-resultado` · `sem-resultado-varias` · `consulta-vazia` · `consulta-truncada` |
| Palavra muito frequente | `lista-truncada` · `lista-truncada-fim` |
| Páginas sem texto e R-11 | `parcial` · `marcacao-nao-achada` · `marcacao-nao-achada-fechado` |
| Livro sem busca (A-07) | `sem-busca-preparando` · `sem-busca-falhou` · `sem-busca-digitalizado` · (`sem-busca-falhou-futuro`: referência do E5-5, não implementar) |
| Erros | `banco-indisponivel` · `banco-indisponivel-fechado` · `livro-nao-encontrado` |
| Acessibilidade | `a11y` |

**Lacunas do E7-5 (APROVADO pelo gestor em 2026-12-14; DEC-049).** Arquivo alterado (Q-10 a), excluir destaque com desfazer (A-05) e nota que não salva (A-06). Protótipo `e7-5-lacunas/index.html?s=<ID>`, prints `e7-5-lacunas/prints/<ID>-1280x800.png` e `-1024x700.png`, especificação `e7-5-lacunas/E7-5-LACUNAS.md` (seção 11 = mapa para a Demeter). A janela de partida `partida-copia-falhou` entrou em `partida/` (PARTIDA.md).

| Grupo | IDs |
|---|---|
| Arquivo alterado | `alterado-conferindo` · `alterado-faixa` · `alterado-faixa-painel` · `alterado-faixa-foco` · `alterado-dispensado` · `alterado-estante` · `alterado-ilegivel` |
| Excluir destaque | `destaque-lista` · `destaque-desfazer` · `destaque-de-volta` · `destaque-desfazer-falhou` · `destaque-com-nota` · `destaque-com-nota-excluido` |
| Nota não salva | `nota-salvando` · `nota-salvo` · `nota-nao-salvo` · `nota-nao-salvo-parou` · `nota-voltar-bloqueado` · `nota-copiado` · `nota-copiar-falhou` · `nota-descartar` · `nota-fechar` |
| Partida | `partida-copia-falhou` (em `partida/`) |

## 4. Responsividade (janela WPF)
- **Tamanho mínimo:** 1024×700. Abaixo disso a janela não encolhe.
- **Estante:** colunas de capa = ⌊(largura − 64 + 52) / 172⌋ abaixo de 1200 px; com a estante de madeira (DEC-025), a partir de 1200 px, ⌊(largura − 200 + 52) / 172⌋: 6 em 1280, 7 em 1366, 10 em 1920 (especificação em `estante-madeira/ESTANTE-MADEIRA.md`). A grade rola na vertical; a barra e a faixa Continuar ficam fixas.
- **Leitor:**
  - Com 1180 px ou mais, o painel é coluna fixa de 340.
  - Abaixo de 1180, o painel vira gaveta que **empurra** a página (DEC-026): a coluna do WebView2 encolhe 340, a página refaz o layout uma vez e fica na mesma posição (página e fração). Abre e fecha **sem animação** (ou com animação curta e o reflow só no fim; com reflow contínuo o spike mediu 28 fps). Fecha com X, F9 ou Esc; o zoom sai da barra (Ctrl+ e Ctrl− continuam).
  - A página se ajusta à altura disponível, com escala máxima de 125% no "ajustar".
- **Escala do Windows (DPI 125%/150%):** o layout é em unidades independentes de dispositivo do WPF. Prints em 1366×768 cobrem o caso comum de notebook a 125%.
- Prints: `responsivo/` (1024×700, 1366×768, 1920×1080; também `estante-importando-1024x700` e `leitor-nota-1024x700`).

## 5. Acessibilidade (RNF-011)
- **Contraste:** sem acabamento, o texto mais fraco (tinta3) tem 5,3:1 sobre a pedra; texto sobre ouro tem 8,1:1; terracota tem 5,2:1.
- **Contraste com a dose Média (verificado por cálculo no pior pixel):**
  - Painel (grão sobre noite): tinta3 5,20 · terracota 5,08.
  - Grão sobre pedra: tinta3 4,66 · terracota 4,56.
  - Faixa Continuar (feixe + grão): tinta3 cairia a 3,91. Por isso o rótulo e "Lido ontem…" passaram a tinta2 (5,38).
  - Diálogos, menus, avisos e página do PDF não têm grão.
  - A página do Leitor não muda: o grão e as sombras ficam fora dela.
  - Tabela completa em `receitas.md`.
- **Foco visível:** contorno ouro de 2 px com afastamento de 2 px em tudo que é focável (`estante-foco`).
- **Ordem de tabulação:** barra (marca → busca → ordenar → Importar → …) → Continuar → grade (setas navegam entre capas) → aviso. No Leitor: barra → página → régua → painel. F6 alterna entre as regiões.
- **Leitor de tela (AutomationProperties):**
  - Capa: "Meditações, Marco Aurélio, 33% lido".
  - Régua: "Posição: página 112 de 340". Cada marca é focável (Tab entra, setas andam) e lê o texto da dica ("p. 103, Destaque"); Enter vai à página.
  - Botões só com ícone têm nome (Marcar página, Painel, Mais opções).
  - Botão de marcador usa estado alternado (pressionado/não).
  - Diálogos modais prendem o foco; o padrão (Enter) é a opção menos destrutiva; Esc cancela.
- **Sem depender só de cor:**
  - Marcador tem forma de fita; destaque e nota são losango; busca é tique.
  - A ocorrência atual da busca tem véu, as outras só contorno.
  - "Digitalizado · sem busca" é texto escrito, com ícone.
- **Movimento:** nenhuma animação obrigatória. Trocas de visão em ≤ 200 ms ease-out. Respeitar "Mostrar animações" desligado no Windows.
- **Alto contraste do Windows:** usar `SystemColors` quando `SystemParameters.HighContrast` estiver ligado. A identidade se desliga nesse modo, sem tentar manter o ouro.
- **Leitura longa:**
  - A página é o único bloco claro.
  - A interface não tem texto corrido; o texto longo é o do PDF.
  - Zoom de 50% a 400%.
  - O tom papiro e a inversão da página ficam fora do MVP (registrados em `gosto.md`).

## 6. Teclado (proposta)

| Onde | Tecla | Ação |
|---|---|---|
| Global | Ctrl+O | Importar PDF |
| Estante | Ctrl+F | Busca por título/autor; Esc limpa |
| Estante | Enter · F2 · Del · Shift+F10 | Abrir · Editar informações · Remover… · Menu do livro |
| Leitor | Esc ou Alt+← | Voltar à Estante (Esc fecha antes a busca ou a gaveta) |
| Leitor | PageUp/PageDown, setas, Home/End, Ctrl+G | Navegar; ir para a página |
| Leitor | Ctrl+F; Enter / Shift+Enter | Buscar no livro; próxima/anterior (detalhes e Esc da busca: `busca-no-leitor/BUSCA-NO-LEITOR.md` seções 6 e 7) |
| Leitor | Ctrl+D | Marcar/desmarcar página |
| Leitor (com seleção) | Ctrl+H · Ctrl+J | Destacar · Anotar |
| Leitor | Ctrl+ / Ctrl− / Ctrl+0 | Zoom / ajustar |
| Leitor | F9 · F6 | Painel · Alternar região |

## 7. Viabilidade técnica (para Demeter e Hefesto, a validar na PoC-1 e no G4)
- A página, os destaques, as ocorrências de busca e a seleção ficam dentro do WebView2 (PDF.js).
- **Airspace do WebView2:** o controle `WebView2` comum é desenhado por cima de qualquer elemento WPF. A barra de seleção, o pino de nota e a dica da régua sobre a página precisam ser HTML dentro do WebView. A outra saída é usar `WebView2CompositionControl`, que aceita sobreposição WPF mas é mais lento.
- A gaveta do painel (abaixo de 1180 px) **empurra** a página (DEC-026, spike E3-S1 3.5): o WebView2 comum é encolhido; sem `WebView2CompositionControl` e sem `Popup`. Medido: 80 a 130 ms até o layout novo ao abrir, posição preservada (desvio ≤ 0,03% da página). O protótipo do G3 (`prototipo.html`, estados da gaveta) ainda desenha a gaveta por cima; vale este texto.
- **Dose Média no WPF (nota honesta):**
  - O grão é viável e barato como PNG de ruído 180×180 num `ImageBrush` em ladrilho com opacidade 0,05.
  - As sombras são o ponto de cuidado. `DropShadowEffect` força renderização por software do subárvore e desliga o ClearType do texto que estiver dentro dele. Ele deve ficar num `Border` irmão atrás da capa, do diálogo ou da página, nunca no contêiner com texto.
  - Com 50+ capas visíveis, 50 efeitos podem pesar na rolagem. A alternativa segura é um PNG de sombra em 9 partes.
  - A sombra da página é um `Border` WPF atrás do WebView2.
  - Se a PoC-1 mostrar rolagem lenta, a saída é a dose Leve só nas capas da grade. Isso seria levado de volta ao gestor, sem trocar por conta própria.
- A régua precisa do total de páginas e das páginas das marcas. As marcas vêm do banco; as ocorrências de busca vêm do FTS5 (PoC-2).
- Fontes: Plano B da Bahnschrift em `receitas.md`. Caminhos em Segoe UI.
