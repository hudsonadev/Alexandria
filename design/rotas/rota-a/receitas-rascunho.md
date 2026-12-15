# Receitas (RASCUNHO) — Rota A · Alexandria à noite

> Rascunho da rota A. **Não é o `receitas.md` do projeto.** Só vai para `design/identidade/receitas.md` se o gestor escolher esta rota.
> Origem: `referencias/ref-a` (noite-na-grecia, biblioteca, biblioteca-de-alexandria, planetario, memento-mori, papiro1/2, zeus, farol, templo-de-artemis).

## Ideia
A sala de leitura de Alexandria à noite: céu azul-noite, pedra, e **uma luz só**, a da lâmpada (o ouro). O ouro marca o que é seu e o que é ação: progresso, marcador, destaque, botão principal. Todo o resto fica na penumbra.

## Paleta
| Papel | Nome | Hex | Contraste |
|---|---|---|---|
| Canvas | Noite | #0E1726 | — |
| Superfície | Pedra | #16213A | — |
| Poço (entorno da página, campos) | Poço | #0A111D | — |
| Divisória | Linha | #26324D | — |
| Texto 1 | Mármore | #EDE6D6 | 14,5:1 no canvas |
| Texto 2 | Tinta 2 | #B7AE9C | 8,2:1 canvas · 7,3:1 pedra |
| Texto 3 | Tinta 3 | #9A9484 | 5,9:1 canvas · 5,3:1 pedra |
| Ação / marca / progresso | Ouro de lâmpada | #D9A441 | 8,0:1 canvas · texto sobre ouro #1A1406 8,1:1 |
| Erro / apagar | Terracota | #D9785B | 5,2:1 pedra |
| Destaque no PDF | Ouro 40% | rgba(217,164,65,.40) | sobre página branca, texto preto continua >12:1 |
| Ocorrência de busca no PDF | Noite | contorno #0E1726, atual com véu 16% | ouro não é usado em busca |

## Fontes (Windows 10, sem instalar nada)
- **Bahnschrift SemiCondensed** (Microsoft, vem no Windows 10 1709+): títulos 32/400, título do leitor 17/400, rótulos 12/500 em caixa-alta com +14–16% de espaçamento (eco das inscrições e do "memento mori").
- **Segoe UI** (fonte do sistema): texto 14/400, itens 13/600, meta 12/400 com algarismos tabulares.
- Dois pesos por tela no máximo. Sem serifa na interface; serifa só dentro do PDF (é o livro).

## Superfícies
- Cantos de 2 px (pedra cortada). Um único raio na UI.
- Sombra só no que flutua (capa em destaque, menu, diálogo, barra de seleção): `0 8px 20px -6px rgba(3,6,12,.85)`, nunca glow.
- Prateleira: linha de 2 px (#26324D) sob cada fileira de capas; os rótulos ficam abaixo dela, como a plaqueta da estante.

## Efeito temático (um só)
- **Feixe de luz** na faixa "Continuar": degradê tonal de ouro a 11% → 0, a 112°, sobre a pedra. É o único degradê do app e só existe quando há livro em leitura.
- Marca: esfera armilar em traço fino (planetário / Alexandria), em ouro.

## Componentes-base
- Botão principal: fundo ouro, texto #1A1406, 600, 32 px de altura. Um por estado.
- Botão secundário: contorno ouro, texto ouro.
- Botão fantasma: texto tinta 2, sem borda.
- Campo/busca: poço + linha; focado = borda ouro.
- Capa: dado do PDF; progresso = filete ouro de 3 px na base da capa.
- Faixa Continuar: capa 100×144, título 32, autor, trilho 320 px (2 px, parte lida em ouro), "p. X de Y", "Lido ontem, 22:40".
- Painel "Nesta leitura": grupos por página (rótulo em caixa-alta), citação com filete ouro à esquerda, nota em mármore; "esta página" em ouro.
- Régua do livro: trilho 2 px; marcadores = traço ouro vertical; destaques = losango ouro; busca = tique tinta 2; posição = quadrado mármore.
- Menu do livro: pedra + linha, atalhos em tinta 3, "Remover…" em terracota.
- Diálogo de remoção: duas opções com consequência escrita; padrão = menos destrutiva.
- Aviso (toast): pedra com filete ouro à esquerda.
- Ícones: SVG próprios, traço 1,5, pontas retas, grade 18.

## Regras locais
- Espaçamento em 4/8/12/16/24/32. Margem da janela 32.
- Densidade: 7 capas por fileira a 1280 px.
- Ouro nunca em ocorrência de busca nem em decoração.
