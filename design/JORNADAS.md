# Jornadas e arquitetura de informação (MVP Windows)

**Autora:** Orochi (G3). **Base:** `docs/REQUIREMENTS.md` (G1 aprovado), `docs/PLANNING.md` (G2 aprovado), `planejamento_biblioteca_digital.md` §3, §4.1, §8.1, `memory/DECISIONS.md` (DEC-001 a DEC-008).
**Status:** rascunho, aguardando validação do gestor. Nada aqui altera requisito; onde há suposição, está marcado **[Suposição]**.

## 1. Arquitetura de informação

O app tem **duas visões principais na mesma janela** e um punhado de diálogos. Não há barra lateral de navegação no MVP: sem coleções/tags (DEC-001), uma sidebar seria um controle que não controla nada.

```
Janela
├── Estante (visão inicial)
│   ├── Barra: marca · busca (título/autor) · ordenação · Importar PDF · menu (…)
│   ├── Continuar: o último livro aberto, com página e progresso
│   ├── Livros: grade de capas (contagem, ordenação ativa)
│   │   └── Menu do livro (clique direito ou …): Abrir · Editar informações · Remover
│   ├── Estados: vazia · importando (progresso por arquivo) · busca sem resultado
│   └── Menu (…): Fazer backup · Restaurar backup · Pasta da biblioteca
├── Leitor (segunda visão, abre por cima da Estante; Esc ou "Biblioteca" volta)
│   ├── Barra: voltar · título · página atual/total · zoom · buscar no livro · marcar página · painel
│   ├── Página do PDF (área principal, a maior da tela)
│   │   └── Barra de seleção sobre o texto selecionado: Destacar · Anotar
│   ├── Régua do livro (rodapé): posição atual + marcas de marcadores e destaques
│   └── Painel "Nesta leitura" (recolhível): marcadores, destaques e notas por página
└── Diálogos
    ├── Editar informações (título, autor, editora, ano, descrição)
    ├── Duplicata encontrada (importar mesmo assim · pular) — DEC-003
    ├── Remover livro (só da biblioteca · também o arquivo) — RF-026
    ├── Problema no PDF (protegido · danificado · sem texto) — RF-027
    └── Backup / restauração (progresso, cancelar quando viável) — RNF-006
```

**Por que o leitor é uma segunda visão e não um painel ao lado da estante:** leitura longa precisa de largura (página inteira legível sem rolagem lateral, painel de notas aberto ao mesmo tempo). Dividir a janela com a estante tiraria ~40% da largura da página para mostrar capas que não importam enquanto se lê. A estante é transitória (achar e abrir); o leitor é soberano (ficar). [Suposição a confirmar com o gestor: ver pergunta no relatório da Orochi.]

## 2. Jornadas principais

Cada jornada: gatilho → passos → o que o app mostra → requisito.

### J1. Importar e achar um livro (RF-001 a RF-004, RF-027, DEC-002/003/006)
1. Na Estante, **Importar PDF** (ou arrastar arquivos para a janela).
2. O app copia para a pasta gerenciada, calcula o hash e lê os metadados do PDF.
3. O livro aparece na grade na hora, com progresso de importação por arquivo; a janela continua utilizável (RNF-005).
4. Se o hash já existe: diálogo **Duplicata** (importar mesmo assim · pular).
5. Se o PDF é protegido, danificado ou sem texto: o livro entra (quando possível) com um aviso curto no próprio item ("Sem texto pesquisável") e o diálogo explica a causa e o efeito. O app não cai.
6. Para achar: digitar na busca filtra a grade por título e autor; ordenação por *Lidos recentemente* (padrão), *Título*, *Autor*, *Adicionados*.
7. Metadado errado: menu do livro → **Editar informações** (RF-003).

### J2. Retomar leitura (RF-006, RF-007; critério de aceite 3)
1. Abrir o app: a Estante mostra no topo o último livro com "p. 112 de 340".
2. Um clique abre o Leitor **na página salva**. Não há botão "retomar" separado do livro: o próprio item é a ação.
3. A posição é salva sozinha ao virar página e ao fechar. Sem botão "Salvar".

### J3. Marcar, destacar e anotar (RF-008 a RF-010; critério 4)
1. **Marcar página:** ícone de marcador na barra (ou Ctrl+D). O ícone muda de estado; a marca aparece na régua do livro e no painel.
2. **Destacar:** selecionar texto na página → barra de seleção → **Destacar**. O trecho ganha a cor de destaque.
3. **Anotar:** mesma barra → **Anotar**, ou clicar num destaque existente. A nota fica ligada ao trecho e à página do PDF (número real, não estimado).
4. **Revisitar:** painel "Nesta leitura" lista tudo em ordem de página; clicar leva à página. Editar e excluir ficam no próprio item (excluir pede confirmação só para nota com texto).

### J4. Buscar dentro do livro (RF-011, RF-012; critério 5)
1. No Leitor, **Ctrl+F** ou campo de busca na barra.
2. O campo mostra "3 de 14"; setas ou Enter navegam; as ocorrências ficam marcadas na página e como pontos na régua do livro.
3. Livro sem camada de texto: o campo fica desabilitado com o motivo ("Este PDF não tem texto pesquisável"), não uma busca que devolve zero.
4. Busca em vários livros é pós-MVP (RF-014); a busca da Estante é só por título/autor.

### J5. Remover um livro (RF-026)
1. Menu do livro → **Remover**.
2. Diálogo com duas saídas e a consequência escrita em cada uma: **Remover da biblioteca** (mantém o PDF na pasta) · **Remover e apagar o arquivo**. Avisa quantos destaques/notas serão perdidos.
3. A ação padrão (Enter) é a menos destrutiva.

### J6. Backup e restauração (RF-025, DEC-005)
1. Menu (…) → **Fazer backup** → escolher pasta → progresso com cancelar → resultado com data, tamanho e local.
2. Menu (…) → **Restaurar backup** → escolher arquivo → resumo do que será substituído (nº de livros, data do backup) → confirmar → reiniciar a biblioteca.
3. A Estante mostra discretamente no menu a data do último backup. [Suposição: sem lembrete automático no MVP.]

## 3. Estados que mudam a Estante

| Estado | O que muda |
|---|---|
| Vazia (primeiro uso) | Sem "Continuar". Centro: uma frase e **Importar PDF** como ação principal; aceita arrastar |
| Com livros, nunca abriu nenhum | Sem "Continuar"; grade ordenada por *Adicionados* |
| Uso normal | "Continuar" no topo é a ação principal; Importar vira secundária |
| Importando | Item com progresso no lugar do autor; resto utilizável |
| Busca sem resultado | "Nada com 'x' no título ou autor" + limpar busca |
| PDF com problema | Aviso curto no item; detalhe no diálogo |

## 4. Fora do MVP (não desenhar agora)
Coleções/tags, busca em vários livros, IA, exportação Obsidian, Android, sync. A estrutura acima deixa espaço para uma barra lateral de coleções e um painel de IA sem refazer as duas visões.
