# Receitas (RASCUNHO) — Rota B · Washi e sumi

> Rascunho da rota B. **Não é o `receitas.md` do projeto.** Só vai para `design/identidade/receitas.md` se o gestor escolher esta rota.
> Origem: `referencias/ref-b` (leitura [読], shodo, mesa-de-escritorio-japonesa, ikigai, makimono, jardim-de-pedra(s), lanterna-japonesa, ceu-azul, castelo-japones, pergaminho-japones).

## Ideia
A mesa de leitura japonesa de dia: papel washi, tinta sumi, muito espaço vazio (ma). Duas cores com papel fixo: **ai (índigo)** é o sistema (ação, busca, foco); **shu (vermelhão)** é o que **você** marcou (selo, marcador, destaque), como o carimbo e o traço vermelho (shubiki) nos textos clássicos.

## Paleta
| Papel | Nome | Hex | Contraste |
|---|---|---|---|
| Canvas | Washi | #F4F0E6 | — |
| Superfície (painel, diálogo) | Papel | #FBF9F3 | — |
| Poço (entorno da página) | Poço | #EAE4D6 | — |
| Divisória | Linha | #DCD4C2 | — |
| Texto 1 | Sumi | #1E1C19 | 14,9:1 washi |
| Texto 2 | Tinta 2 | #4F4A42 | 7,7:1 washi · 6,9:1 poço |
| Texto 3 | Tinta 3 | #665F54 | ≥5:1 washi e poço |
| Ação / busca / foco | Ai | #1F3A6B | 9,8:1 washi · branco sobre ai 11,2:1 |
| O que você marcou | Shu | #B8322A | 5,2:1 washi · branco sobre shu 6,0:1 |
| Destaque no PDF | Shubiki | traço 2 px shu + véu rgba(184,50,42,.13) | texto preto continua legível |
| Ocorrência de busca no PDF | Ai | contorno 1,5 px, atual com véu 22% | |

## Fontes (Windows 10, sem instalar nada)
- **Yu Gothic UI** (Microsoft, vem no Windows 10): títulos em Light 34/18, texto Regular 14, itens Semibold 13, meta Regular 12 tabular. Hierarquia por tamanho e espaço, sem caixa-alta.
- Selo **読** ("ler", da referência leitura.png) em Yu Gothic UI Bold, branco sobre shu.
- **Atenção:** Yu Gothic desenha a barra invertida `\` como `¥`. Caminhos de arquivo (D:\Backups) usam **Segoe UI** (classe `.caminho`). Vale também no WPF.
- Sem serifa na interface; serifa só dentro do PDF (é o livro).

## Superfícies
- Raios 2 (capa) · 3 (selo, filtro ativo) · 4 (botões, campos, menus) · 6 (diálogo).
- Sombra tingida de marrom, curta, só no que flutua: `0 10px 24px -12px rgba(60,48,30,.45)`.
- Sem prateleira: as capas pousam no papel, separadas por espaço (ma).

## Efeito temático (um só)
- **Areia rastelada** no progresso do "Continuar": a parte lida é um traço sumi; o que falta são linhas finas paralelas, como o jardim de pedras. Nas capas da grade, o progresso é um traço simples de 2 px (sumi).
- Estado vazio: arcos concêntricos finos (ondulação da areia) no lugar de ilustração.

## Componentes-base
- Botão principal: fundo ai, texto branco, 600, 36 px. Um por estado.
- Botão secundário: contorno sumi 1 px.
- Botão fantasma: texto tinta 2.
- Campo/busca: papel + linha; focado = borda ai dupla (2 px visuais).
- Capa: dado do PDF; progresso em traço sumi abaixo da capa; importando = traço tinta 3.
- Faixa Continuar: sem fundo próprio, separada por linha; capa 96×136, título Light 34, progresso "areia" 340 px.
- Painel "Nesta leitura": linhas com página à esquerda (coluna fixa, tabular), citação com sublinhado shu, nota em sumi; página atual em negrito.
- Filtros do painel: texto; ativo = fundo poço + semibold.
- Marcador: fita shu (ícone, painel e régua usam a mesma fita).
- Régua do livro: linha 1 px; lido = traço sumi 3 px; marcadores = fita shu; destaques = traço shu sob a linha; busca = tique ai; posição = barra sumi.
- Menu: papel, raio 4, "Remover…" em shu.
- Diálogo de remoção: rádios (ai) com consequência escrita; padrão = menos destrutiva.
- Aviso (toast): invertido, fundo sumi, texto washi.
- Ícones: SVG próprios, traço 1,25, pontas redondas, grade 18.

## Regras locais
- Espaçamento em 4/8/12/16/24/32/48. Margem da janela 48 (mais ma que a rota A).
- Densidade: 6 capas por fileira a 1280 px.
- Shu nunca em ação do sistema; ai nunca em marca do usuário. Exceção única: "Remover…" em shu no menu (perigo).
