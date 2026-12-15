# ALEXANDRIA: lacunas do E7-5 (Q-10 a arquivo alterado, A-05 excluir destaque, A-06 nota que não salva)

**Autora:** Orochi · **Data:** 2026-12-13 · **Status: APROVADO pelo gestor em 2026-12-14** (DEC-049; respostas literais em `memory/APPROVALS.md`: "1 faixa com o livro já aberto e o X para dispensar.; 2 faixa volte em toda abertura até a pessoa dispensar, que a dispensa valha para aquela versão do arquivo e que o selo "PDF alterado" fique na Estante enquanto o arquivo for diferente.; 3 "Descartar…" no lugar de "Excluir nota", com confirmação na própria linha.; 4 janela própria pequena; …; 6 deixar como está"). Transcrito para `receitas.md`, `gosto.md` e `FLUXO.md` em 2026-12-14. Parte das decisões do gestor de 2026-12-13 (DEC-048: "1 só avisar; 2 dar desfazer de 5 s; 3 manter o texto na tela e não sair"). Estende o G3 (Rota A, dose Média), LEITOR-ERROS.md (E3-5) e BACKUP-RESTAURACAO.md (E6-5), sem alterar o que já foi aprovado. Nada foi escrito em `src/`, `tests/`, `docs/`, `memory/`, `gosto.md` ou `receitas.md`.

**Ver:** `index.html` (índice; `?s=<ID>`; `&w=&h=` fixa o tamanho) · `prints/` (22 estados × 1280×800 e 1024×700, mais `indice.png`) · `fonte/prints.sh` (Brave headless, 1×, mesmo método de busca-no-leitor) · `olhar-de-fora/caminho-1..3/` (material do Olhar de fora).

**Modo da deslop:** Fluxo (três caminhos ligados ao Leitor), com Olhar de fora por caminho.

---

## 1. Papéis

- **Arquivo alterado:** "O aviso de arquivo alterado existe para dizer, sem interromper a leitura, que o PDF deste livro não é mais o que entrou na biblioteca e que as marcas podem estar fora do lugar, com as saídas que existem hoje. Ele não é a tela de aceitar o arquivo novo nem de reposicionar destaques."
- **Excluir destaque:** "Excluir um destaque existe para tirar uma marca da página com um gesto só, sem medo de errar. Não é a tela de excluir notas."
- **Nota que não salva:** "O estado de nota não salva existe para garantir que nenhum texto se perde sem a pessoa pedir, e para dar a ela uma saída (salvar, copiar ou descartar). Não é tela de diagnóstico do banco."

Perguntas de prioridade (resumo):

| | Arquivo alterado | Excluir destaque | Nota não salva |
|---|---|---|---|
| Visita | Leitura longa; o aviso é periférico | Gesto rápido no painel | Transitória: resolver e seguir |
| Job story | Quando abro um livro cujo PDF mudou, quero saber que minhas marcas podem estar erradas, para decidir se sigo ou volto ao arquivo de antes | Quando excluo um destaque por engano, quero trazê-lo de volta na hora | Quando a nota não grava, quero não perder o texto e poder sair |
| Estado sem ler | Filete terracota na faixa; selo com ícone na Estante | O trecho some da página; a linha vira "Destaque excluído" | "Não salvo" em terracota no lugar de "✓ Salvo"; "Pronto" some |
| Ação do estado | Nenhuma obrigatória (ler); saídas fantasma | Desfazer (só durante 5 s) | Copiar o texto (a saída que sempre funciona) |

## 2. Q-10 a · Arquivo alterado

### 2.1 Onde aparece (**decidido: B, faixa com o livro aberto**; DEC-049, resposta 1)

A alternativa A (tela antes de abrir, com "Abrir assim mesmo") e o wireframe cinza que comparava A e B foram **recusados** e saíram do protótipo e dos prints; ficam registrados só nesta tabela. Texto recusado da A, para histórico: título "O PDF deste livro mudou"; "O arquivo “meditacoes.pdf” não é mais o mesmo que entrou na biblioteca em 3 dez 2026. Ele pode ter sido editado ou salvo de novo por outro programa."; ações Abrir assim mesmo (principal) · Restaurar de um backup… · Abrir a pasta do livro.

| | **B · faixa (escolhida)** | A · tela antes de abrir (recusada) |
|---|---|---|
| Forma | O livro abre como sempre; a conferência do hash corre em segundo plano; se o arquivo mudou, entra uma faixa de aviso acima da régua | Bloco de 440 no lugar da página (padrão dos erros do Leitor) com "Abrir assim mesmo" (principal, foco) |
| Por quê | É o que "só avisar" e "em segundo plano" pedem; o papel do Leitor é ler; mudança só de data (antivírus, cópia, sincronização) não atrasa nada, porque a tela não espera o hash | Diz antes de mostrar marcas possivelmente erradas; usa só peças aprovadas |
| Custo | Variante nova da faixa (2 linhas + ações) | A página espera o hash quando tamanho/data divergem (até alguns segundos em HDD); um clique a mais |

Na B, "Abrir assim mesmo" do pedido equivale a seguir lendo; dispensar a faixa (X) registra que a pessoa viu.

### 2.2 Detecção (para Hefesto/Newt)

1. Ao abrir: tamanho e data do arquivo × `size_bytes` e `file_mtime_utc` (DATA-MODEL 2.4). Iguais: nada.
2. Diferentes: o livro abre normalmente e o SHA-256 é calculado em segundo plano (estado `alterado-conferindo`, **sem nada na tela**).
3. Hash igual ao `sha256`: nada aparece; **proposta:** atualizar tamanho/data registrados para não conferir de novo a cada abertura (escrita no banco; Newt decide).
4. Hash diferente: faixa (se ainda não dispensada para este hash) e selo na Estante.
5. O viewer não consegue abrir o PDF: cai no erro A-02 aprovado (`pdf-invalido` etc.), sem mudança (`alterado-ilegivel` é cópia literal).
6. Nada é gravado sobre o arquivo novo: sem "usar o arquivo novo" (reancoragem pós-MVP). `sha256` continua o da importação.

**Persistência (decidida, DEC-049 resposta 2):** dois fatos por livro: (a) o hash atual difere do importado (e qual é); (b) a pessoa dispensou a faixa para esse hash. Onde guardar é da Hefesto/Newt; a coordenação pediu, se possível, a dispensa fora do banco (ex.: arquivo de estado na pasta de dados, chave = id do livro + hash). O selo depende de (a), que pode ser recalculado na abertura e no backup. O backup, que já calcula hashes e lista "divergentes", pode registrar (a) também.

### 2.3 Estados e textos

| ID | O que mostra |
|---|---|
| `alterado-conferindo` | Leitura normal (nota do protótipo explica; não é tela) |
| `alterado-faixa` · `alterado-faixa-painel` · `alterado-faixa-foco` | Faixa de aviso com ações acima da régua |
| `alterado-dispensado` | Reaberto depois do X: sem faixa |
| `alterado-estante` | Selo na legenda da capa |
| `alterado-ilegivel` | Erro A-02 aprovado, sem mudança |

**Faixa (variante nova da "faixa de aviso do Leitor"):** pedra, borda de cima `linha`, filete terracota 2×34, texto 12; altura 58 (uma linha de ações à direita); quando a coluna tem menos de 760 px (1024 com a gaveta aberta), as ações descem para uma 2ª linha (altura 96). Empurra a página como a faixa de 32 (o WebView2 encolhe, refaz o layout uma vez).

- Linha 1 (mármore): **Este PDF mudou desde que entrou na biblioteca.**
- Linha 2 (tinta2): **Os marcadores, destaques e notas continuam salvos, mas podem não cair mais no lugar certo da página.**
- **Restaurar de um backup…** (fantasma 28). Dica e HelpText: "Troca a biblioteca inteira pela de um backup. Antes de trocar, mostra o que muda." Ação: o padrão aprovado do Ctrl+O no Leitor: abre o seletor de arquivo do backup sem sair do livro; com arquivo escolhido, grava a posição, volta à Estante e segue no fluxo de restauração existente (`restaurar`, tabela Agora × No backup); cancelado, nada muda.
- **Abrir a pasta do livro** (fantasma 28): mesmo comportamento do A-01 (Explorer em `dados\livros\<id>\`; some se o Explorer falhar).
- **X** (ícone 28), nome "Dispensar o aviso", dica "Dispensar o aviso (ele volta se o PDF mudar de novo)". Dispensa para este hash.
- Aparece em toda abertura até ser dispensada. Não aparece junto com o erro de tela cheia.
- Convive com a faixa de 32 (marcador/anotação): a de 32 fica acima dela.

**Selo na Estante:** no lugar do autor, como "Sem o PDF": ícone novo `alterado` 14 + **PDF alterado** (12 tinta2). Nome da capa: "Meditações, Marco Aurélio, 33% lido, PDF alterado". Dica na legenda: "O PDF mudou desde que entrou na biblioteca. As marcas podem estar fora do lugar." A faixa Continuar não muda.

### 2.4 Teclado, foco, leitor de tela

- A faixa não rouba o foco; anúncio `Polite` com as duas linhas ao aparecer.
- F6: barra → página → **faixa (só quando visível)** → régua → painel. Dentro da faixa, Tab: Restaurar → Abrir a pasta → X.
- Depois do X, o foco vai para a página.

## 3. A-05 · Excluir destaque

### 3.1 O que existe (validado, sem mudança)

- Lixeira por item na aba Destaques (ícone 28 tinta3), dica "Excluir destaque", nome "Excluir destaque da página N".
- **Com nota:** confirmação na própria linha, texto atual mantido: **Este destaque tem uma nota. Se você excluir o destaque, a nota continua como nota da página N.** · Excluir (perigo-contorno) · Manter (secundário, **foco**, Esc mantém; nome "Manter o destaque"). Depois: aviso informativo no topo da lista (filete ouro): **Destaque excluído. A nota continua, agora como nota da página N.** O pino sai da página com o destaque (nota de página não tem pino). Sem desfazer (a confirmação o substitui). Estados `destaque-com-nota`, `destaque-com-nota-excluido`.
- Falha ao excluir (existente): "Não deu para excluir o destaque. Ele continua no livro."

### 3.2 Novo: sem nota, desfazer de 5 s (mesmo padrão do marcador, LEITOR-ERROS 13.2)

| Tema | Regra |
|---|---|
| Quando | Clique ou Enter/Espaço na lixeira de um destaque **sem nota**. Gravado **na hora**. |
| Página | O trecho **sai da página na hora** (o viewer remove o desenho); losango da régua sai se a página não tiver outra marca; "Destaques N" diminui. Motivo: a página mostra o que está gravado, como o marcador |
| Linha | O item vira **Destaque excluído** (13 tinta3) + **Desfazer** (fantasma 28, à direita), no mesmo lugar, sob o rótulo da página |
| Tempo | 5 s; pausa com o mouse na linha ou o foco em Desfazer (WCAG 2.2.1); recomeça com 5 s ao sair. Depois some (150 ms de opacidade só com animações ligadas) |
| Foco | Pelo teclado: foco em Desfazer. Linha some com o foco nela: próximo item; sem próximo, o anterior; sem nenhum, o cabeçalho do painel. Pelo mouse: não move |
| Desfazer | Regrava **o mesmo destaque** (mesmo id, página, retângulos, citação, prefixo/sufixo e `anchor_file_hash`; exige guardar o registro inteiro na memória e um caso de uso de reinserção, como `IReinserirMarcador`). Volta à página, à régua e ao mesmo lugar da lista; foco no item (se veio do teclado). Estado `destaque-de-volta` |
| Falha ao desfazer | Faixa de anotação: **Não deu para desfazer. O destaque da p. N continua excluído.**; a linha continua até o fim do tempo (nova tentativa possível). `destaque-desfazer-falhou` |
| Leitor de tela | Anúncio `Polite`: "Destaque da página N excluído." Botão: "Desfazer a exclusão do destaque da página N". Ao desfazer: "Destaque da página N de volta." |
| Novo destaque na mesma página durante os 5 s | Fecha a janela de desfazer dos destaques excluídos dessa página (evita duplicar ao reinserir) |
| Voltar, outro livro, fechar o painel ou o app dentro dos 5 s | A exclusão vale; sem aviso |
| Várias exclusões | Cada linha com seu tempo |

Risco já apontado pela Newt: `RemoverDestaqueAsync` com `_ =` ignora falha do viewer; se o desenho não sair, a página mente. Proposta: registrar no log e redesenhar os destaques do livro (`definirDestaques`) na falha.

## 4. A-06 · Nota que não salva

### 4.1 Rodapé (estados)

| ID | Rodapé | Abaixo |
|---|---|---|
| `nota-salvando` | Excluir nota (terracota, esq.) · **Salvando…** (12 tinta3) · Pronto | — |
| `nota-salvo` | Excluir nota · **✓ Salvo** (tinta3, não é botão) · Pronto | — |
| `nota-nao-salvo` (tentando) | **Descartar…** (terracota fantasma, esq.) · **Não salvo** (terracota) — **Pronto some** | Linha 12 tinta2 **O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos.** · Tentar de novo · Copiar o texto (fantasma) |
| `nota-nao-salvo-parou` (depois das 6 tentativas automáticas, ~30 s, ou erro que repetir não resolve) | igual | **O ALEXANDRIA parou de tentar sozinho. O texto continua aqui: tente de novo ou copie-o.** Para corpo longo/inválido vale o texto de motivo que já existe (`ApoioDoErroDeGravacao`) |
| `nota-copiado` | igual | Botão vira **✓ Copiado** por 2 s; linha: **O texto foi copiado. Cole-o em outro lugar antes de copiar outra coisa.** |
| `nota-copiar-falhou` | igual | Linha extra 12 terracota: **Não deu para copiar. Tente de novo.** |

Mudanças sobre o implementado: (1) "Pronto" some em Não salvo (hoje fica e não fecha: botão que não faz o que diz); se o foco estava nele, vai para Tentar de novo. (2) "Excluir nota" dá lugar a "Descartar…" enquanto não salvo (uma ação terracota por estado; excluir dependeria do mesmo banco que está falhando). (3) **A faixa de anotação deixa de aparecer na falha de salvar** (o texto dela, "vamos tentar de novo", repetia o bloco e ficava falso depois das 6 tentativas); ela só aparece ao tentar sair (4.2). (4) "Copiar o texto" é novo. Copiar = `Clipboard.SetDataObject(texto, copy: true)`, só o corpo da nota, para o texto continuar na área de transferência mesmo depois de o app fechar.

### 4.2 Sair com a nota não salva (o 1º e o 2º Voltar não descartam)

- **Voltar** (Biblioteca, Esc, Alt+←), **abrir outro livro** (incl. Ctrl+O com arquivos) e **editar outra nota** fazem uma última tentativa de salvar. Se salvar: seguem. Se não: **não saem**; o painel abre (ou a gaveta) na nota, rola até ela e a faixa de anotação (32, existente) mostra: **A nota da p. N não foi salva.** + **Para sair, copie o texto ou descarte-o.** O foco vai para **Copiar o texto** (`nota-voltar-bloqueado`). Repetir o Voltar dá o mesmo resultado (substitui `AvisoAoSairSemSalvar` e o descarte no 2º Voltar).
- **Depois de copiar** (e sem editar o texto depois), o próximo Voltar sai; o texto não salvo é deixado (a versão gravada no banco fica). Faixa: **A nota da p. N não foi salva.** + **O texto foi copiado; agora dá para sair.** Se a pessoa editar depois de copiar, a trava volta.
- **Salvar** (sozinho ou Tentar de novo) destrava e tira a faixa.

### 4.3 Descartar de propósito (decidido, DEC-049 resposta 3)

`nota-descartar`: **Descartar…** troca o rodapé e o bloco por uma confirmação na linha (padrão do "Excluir esta nota?"):
- **Descartar o texto que não foi salvo?** (12 mármore)
- **Perde-se o que foi escrito desde a última vez que a nota foi salva. O resto da nota fica.** (12 tinta2). Nota nova que nunca teve texto salvo: **A nota fica sem texto.**
- Descartar (perigo-contorno) · Manter (secundário, **foco**, Esc).
- Descartar: o campo volta ao texto gravado, estado ✓ Salvo, foco em Pronto, anúncio "Texto não salvo da nota da página N descartado." Nota nova vazia: o app tenta removê-la ao concluir; se não conseguir, fica "Nota sem texto" (existente). Descartar destrava a saída.

### 4.4 Fechar o app com a nota não salva (decidido, DEC-049 resposta 4: janela própria pequena)

`nota-fechar`: ao fechar a janela (X, Alt+F4, barra de tarefas), o app tenta salvar uma última vez. Falhou: cancela o fechamento e abre uma **janela própria pequena** (padrão da janela de partida: 480, pedra, faixa de 32 com a marca 16 (farol desde 2026-12-14) + ALEXANDRIA e Fechar; janela própria por causa do airspace do WebView2, sem véu):
- Título (display 20): **A nota da p. N não foi salva**
- tinta2: **O texto dela, em “Meditações”, ainda não está gravado na biblioteca.**
- mármore: **Se fechar agora, esse texto se perde.**
- Fechar sem a nota (perigo-contorno, esq.) · Copiar e fechar (secundário) · **Voltar à nota** (principal, foco, Enter; Esc e o X da janela = Voltar à nota). Copiar falhou: não fecha; linha 12 terracota "Não deu para copiar. Tente de novo."
- **O que o app não consegue (honesto):** desligar ou sair do Windows não espera janela (a sessão encerra o processo); queda do app, Gerenciador de Tarefas ou falta de energia perdem o texto não salvo. Nesses casos: última tentativa de salvar e log, sem nenhum texto prometendo o contrário.

### 4.5 Teclado e leitor de tela

- "Não salvo" anuncia `Assertive` uma vez (na 1ª falha) com a linha do bloco; a troca para "parou de tentar" anuncia `Polite`.
- Ordem de Tab na nota: campo → Descartar… → Tentar de novo → Copiar o texto. Nomes: "Descartar o texto não salvo da nota da página N", "Tentar salvar a nota de novo", "Copiar o texto da nota"; "Copiado" `Polite`.
- Faixa da saída bloqueada: `Assertive` (é resposta a um gesto da pessoa).

## 5. Olhar de fora (rodada 1, 2026-12-13)

Três agentes novos (Sonnet, sem contexto): miniatura borrada, depois prints 1280 em ordem com `index.json`. Caminhos: (1) `alterado-estante` → `alterado-faixa` → `alterado-faixa-painel` → `alterado-faixa-foco` → `alterado-dispensado` → `alterado-ilegivel`; (2) `destaque-lista` → `destaque-desfazer` → `destaque-de-volta` → `destaque-com-nota` → `destaque-com-nota-excluido`; (3) `nota-salvo` → `nota-nao-salvo` → `nota-nao-salvo-parou` → `nota-voltar-bloqueado` → `nota-copiado` → `nota-descartar` → `nota-fechar`.

**Entenderam bem:** o que mudou no PDF e o risco (marcas fora do lugar); "Destaque excluído · Desfazer" e a volta ao mesmo lugar; a pergunta só para destaque com nota e o foco em Manter; quando a nota está ou não guardada; Voltar à nota como opção segura.

**Corrigido (dentro das decisões):**
| Achado | Gravidade | Correção |
|---|---|---|
| "Tente de novo ou copie" não dizia que o app parou de tentar | Alta | "O ALEXANDRIA parou de tentar sozinho. O texto continua aqui: tente de novo ou copie-o." |
| Texto copiado: aviso fraco sobre a área de transferência | Alta | "Cole-o em outro lugar antes de copiar outra coisa." |
| Descartar não dizia o que se perde | Alta | "Perde-se o que foi escrito desde a última vez que a nota foi salva. O resto da nota fica." (+ variante de nota nova) |
| "Restaurar de um backup…" não diz que troca a biblioteca inteira | Alta | Dica e HelpText no botão; o diálogo de restaurar aprovado já mostra Agora × No backup |
| "Copiar e fechar" parecia link; dois botões iguais | Baixa | Copiar e fechar secundário; Voltar à nota principal com foco |
| X da janela de fechar sem comportamento | Média | Especificado: = Voltar à nota |

**Mantido, com motivo:**
- Depois do X, nada no Leitor lembra o arquivo alterado (achado alto, caminho 1): decidido pelo gestor (resposta 2): dispensa por versão do arquivo; o selo da Estante fica enquanto o arquivo difere.
- Texto do A-02 (`pdf-invalido`) "técnico" e sem ligação com a mudança: texto aprovado (DEC-029); não mexido.
- F6 cai primeiro em "Restaurar de um backup…": o botão só abre o seletor; nada muda sem a confirmação do diálogo de restaurar.
- Sem tempo visível no Desfazer e sem desfazer no destaque com nota: padrão aprovado do marcador e decisão do gestor (confirmação mantida).
- "Manter" curto: o nome para leitor de tela já é "Manter o destaque"; texto existente.
- Aviso informativo sem "Ver nota" (achado alto, caminho 2): sugestão S-1 abaixo, **não aplicada** (função nova).
- "entrou na biblioteca": expressão já usada no app ("Ele não entrou na biblioteca.").

## 6. Segunda checagem (minha)

- Uma ação terracota por estado na nota (Excluir nota ↔ Descartar…); nenhum botão morto (Pronto some).
- Ouro só no foco, no principal da janela de fechar e no filete do aviso informativo (existente).
- Faixa alta: texto 12, contraste mármore 12,9:1 e tinta2 7,3:1 sobre pedra (sem grão).
- Teste dos 2 s: arquivo alterado = filete terracota + 1ª linha; nota = "Não salvo" terracota e Pronto ausente.

## 7. Riscos e dependências

| ID | Risco | Proposta |
|---|---|---|
| R-L1 | Persistência do hash visto/dispensado exige mudança no banco | Newt desenha; migração com aprovação |
| R-L2 | Hash de PDF grande em HDD pode levar segundos | Na opção B não afeta a leitura; cancelar se o livro fechar |
| R-L3 | Busca e duplicata continuam com o texto/hash do arquivo antigo | Aceito no MVP (reancoragem e reindexação são pós-MVP); não prometer nada na faixa |
| R-L4 | Reinserir destaque exige o registro completo em memória e caso de uso novo | Hefesto, como `IReinserirMarcador` |
| R-L5 | Área de transferência ocupada por outro programa | Estado `nota-copiar-falhou` |
| R-L6 | Fechar pelo Windows (desligar) não pode esperar | Sem promessa; log |
| R-L7 | Viewer que não remove o desenho do destaque | Log + redesenhar (3.2) |

## 8. Sugestões não aplicadas (gestor: "6 deixar como está")

- S-1: "Ver nota" no aviso "Destaque excluído. A nota continua…" (leva à aba Notas com foco na nota).
- S-2: aviso na Estante depois de sair com texto copiado ("O texto da nota da p. N está na área de transferência").
- S-3: gravar o texto não salvo num arquivo de resgate local quando o banco falha (nova função).

## 9. Peças novas (listadas, como pede a régua)

1. **Faixa de aviso com ações (2 linhas):** variante da faixa de 32; mesmas cores; ações fantasma 28.
2. **Ícone `alterado`** (grade 18, traço 1,5): a página do `sempdf` sem o corte, com uma linha ondulada.
3. **Janela de fechar com nota não salva:** reusa a janela de partida (faixa 32 com a marca 16) com os botões de diálogo.
Todo o resto reaproveita tokens e receitas existentes (desfazer na linha, confirmação na linha, faixa de 32, selo de legenda, bloco de erro A-02).

## 10. Fonte da verdade para a Demeter: IDs

| Grupo | IDs (`index.html?s=`) |
|---|---|
| Arquivo alterado | `alterado-conferindo` · `alterado-faixa` · `alterado-faixa-painel` · `alterado-faixa-foco` · `alterado-dispensado` · `alterado-estante` · `alterado-ilegivel` |
| Excluir destaque | `destaque-lista` · `destaque-desfazer` · `destaque-de-volta` · `destaque-desfazer-falhou` · `destaque-com-nota` · `destaque-com-nota-excluido` |
| Nota não salva | `nota-salvando` · `nota-salvo` · `nota-nao-salvo` · `nota-nao-salvo-parou` · `nota-voltar-bloqueado` · `nota-copiado` · `nota-copiar-falhou` · `nota-descartar` · `nota-fechar` |

## 11. Mapa para a Demeter (aprovado, 2026-12-14)

Origem: **[existe]** já está no código; **[novo VM]** propriedade/comando novo no ViewModel (nome sugerido, a Demeter pode ajustar); **[contrato novo]** depende do que a Hefesto está fazendo (detecção por tamanho/data + hash; dispensa por versão do arquivo, fora do banco se possível; reinserção de destaque). Prints em `prints/<ID>-1280x800.png` e `-1024x700.png`.

| # | ID | Origem do estado |
|---|---|---|
| 1 | `alterado-conferindo` | **[contrato novo]** serviço de detecção roda em segundo plano depois da abertura; a tela não muda |
| 2 | `alterado-faixa` | **[contrato novo]** resultado "hash difere e não dispensado para este hash" → **[novo VM]** `LeitorViewModel.AvisoDeArquivoAlterado` (bool ou objeto com os textos), `RestaurarDeUmBackupCommand`, `AbrirPastaDoLivroCommand` (reusa o do A-01), `DispensarAvisoDeArquivoAlteradoCommand` |
| 3 | `alterado-faixa-painel` | igual ao 2, com painel fixo (1280) ou gaveta (1024: ações na 2ª linha, coluna < 760) |
| 4 | `alterado-faixa-foco` | igual ao 2; F6 inclui a faixa quando visível |
| 5 | `alterado-dispensado` | **[contrato novo]** dispensa gravada por (livro, hash); `AvisoDeArquivoAlterado` = nulo |
| 6 | `alterado-estante` | **[contrato novo]** fato "PDF difere do importado" por livro → **[novo VM]** `LivroResumo`/capa com `PdfAlterado` (selo e nome da capa) |
| 7 | `alterado-ilegivel` | **[existe]** erro A-02 (`leitor_pdf_invalido`); sem mudança |
| 8 | `destaque-lista` | **[existe]** `DestaquesNoPainel`, lixeira `ExcluirODestaque` |
| 9 | `destaque-desfazer` | **[novo VM]** no `DestaqueDoPainel`: estado de exclusão pendente + `TextoDaExclusao`; `DesfazerExclusaoDeDestaqueCommand`, `PausarDesfazer`/`RetomarDesfazer`/`DispensarDesfazeres` no mesmo molde do marcador (`TempoParaDesfazer` 5 s); viewer `removerDestaque` na hora |
| 10 | `destaque-de-volta` | **[contrato novo]** reinserção do mesmo destaque (id, retângulos, citação, prefixo/sufixo, `anchor_file_hash`) → viewer `adicionarDestaque` |
| 11 | `destaque-desfazer-falhou` | **[existe]** faixa de anotação (`AvisoDeAnotacao`) com texto novo; nova `OperacaoDeAnotacao.DesfazerExclusaoDeDestaque` |
| 12 | `destaque-com-nota` | **[existe]** `ConfirmacaoDeExclusao`, sem mudança |
| 13 | `destaque-com-nota-excluido` | **[existe]** `AvisoInformativoDoPainel`, sem mudança |
| 14 | `nota-salvando` | **[existe]** `NotaDoPainel.Estado = Salvando` |
| 15 | `nota-salvo` | **[existe]** `Estado = Salvo` |
| 16 | `nota-nao-salvo` | **[existe]** `Estado = NaoSalvo` + **[contrato novo, pequeno]** o `GravadorDeNota` dizer se ainda vai tentar sozinho (ex.: `VaiTentarDeNovo(notaId)`) → `TextoDoApoio` escolhe a linha; **[novo VM]** `CopiarTextoDaNotaCommand`; rodapé troca Excluir nota por `PedirDescarteCommand` e esconde Pronto |
| 17 | `nota-nao-salvo-parou` | igual ao 16, com "não vai tentar mais" |
| 18 | `nota-voltar-bloqueado` | **[existe, muda a regra]** `PodeSairSemPerderNotaAsync`: nunca sai por insistência; sai só com salvo, copiado (texto igual ao copiado) ou descartado; também ao abrir outro livro e editar outra nota. Faixa = `AvisoDeAnotacao` com texto novo; painel abre e rola até a nota (`PainelDeveAbrirItem`) |
| 19 | `nota-copiado` | **[novo VM]** `NotaDoPainel.TextoCopiado` (corpo no momento da cópia; vale enquanto o corpo não mudar); "✓ Copiado" 2 s na tela |
| 20 | `nota-copiar-falhou` | **[novo VM]** falha do `Clipboard.SetDataObject(texto, true)` → linha terracota |
| 21 | `nota-descartar` | **[novo VM]** `NotaDoPainel.PedindoDescarte`, `ConfirmarDescarteCommand`, `ManterTextoCommand` (Esc mantém); descartar volta ao último texto gravado (o gravador precisa expor/limpar o pendente: **[contrato novo, pequeno]**) |
| 22 | `nota-fechar` | **[existe, muda]** `MainWindow.AoFechar`: última tentativa de salvar; falhou → cancela e abre janela pequena nova (variante pequena da janela de partida); Copiar e fechar / Fechar sem a nota / Voltar à nota. `SessionEnding` do Windows: sem janela, só log |

### 11.1 Textos novos (exatos; N = página, T = título do livro)

| Onde | Texto |
|---|---|
| Faixa arquivo alterado · linha 1 | Este PDF mudou desde que entrou na biblioteca. |
| Faixa · linha 2 | Os marcadores, destaques e notas continuam salvos, mas podem não cair mais no lugar certo da página. |
| Faixa · botão | Restaurar de um backup… · dica/HelpText: Troca a biblioteca inteira pela de um backup. Antes de trocar, mostra o que muda. |
| Faixa · botão | Abrir a pasta do livro (igual ao A-01) |
| Faixa · X | nome: Dispensar o aviso · dica: Dispensar o aviso (ele volta se o PDF mudar de novo) |
| Estante · selo | PDF alterado · dica: O PDF mudou desde que entrou na biblioteca. As marcas podem estar fora do lugar. · nome da capa: "T, autor, N% lido, PDF alterado" |
| Destaque · linha | Destaque excluído · Desfazer |
| Destaque · nome do botão | Desfazer a exclusão do destaque da página N |
| Destaque · anúncios | Destaque da página N excluído. · Destaque da página N de volta. |
| Destaque · falha ao desfazer | Não deu para desfazer. · O destaque da p. N continua excluído. |
| Nota · rodapé | Descartar… (no lugar de Excluir nota enquanto Não salvo) · nome: Descartar o texto não salvo da nota da página N |
| Nota · apoio (tentando) | O texto continua aqui. O ALEXANDRIA tenta salvar de novo a cada 5 segundos. (substitui "O texto continua aqui. Vamos tentar salvar de novo.") |
| Nota · apoio (parou) | O ALEXANDRIA parou de tentar sozinho. O texto continua aqui: tente de novo ou copie-o. |
| Nota · botão | Copiar o texto · nome: Copiar o texto da nota · depois: ✓ Copiado (2 s, Polite) |
| Nota · apoio (copiado) | O texto foi copiado. Cole-o em outro lugar antes de copiar outra coisa. |
| Nota · falha ao copiar | Não deu para copiar. Tente de novo. |
| Nota · Tentar de novo · nome | Tentar salvar a nota de novo |
| Nota · confirmação | Descartar o texto que não foi salvo? / Perde-se o que foi escrito desde a última vez que a nota foi salva. O resto da nota fica. (nota nova: A nota fica sem texto.) · Descartar · Manter (nome: Manter o texto) |
| Nota · anúncio | Texto não salvo da nota da página N descartado. |
| Faixa · saída bloqueada | A nota da p. N não foi salva. · Para sair, copie o texto ou descarte-o. (substitui `AvisoAoSairSemSalvar`) |
| Faixa · depois de copiar | A nota da p. N não foi salva. · O texto foi copiado; agora dá para sair. |
| Janela de fechar | A nota da p. N não foi salva / O texto dela, em “T”, ainda não está gravado na biblioteca. / Se fechar agora, esse texto se perde. / Fechar sem a nota · Copiar e fechar · Voltar à nota |
| Removido | A faixa de anotação na falha de salvar ("Não deu para salvar a nota. O texto continua aqui; vamos tentar de novo.") não aparece mais |
| Partida (PARTIDA.md, `partida-copia-falhou`) | Não deu para proteger a biblioteca antes de atualizar / Antes de ajustar o banco de dados, o ALEXANDRIA guarda uma cópia de segurança dele, e essa cópia não pôde ser feita. Em geral falta espaço livre no disco, ou a pasta de dados não aceita gravação. / Nada foi alterado. / Libere espaço no disco e abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log. |
