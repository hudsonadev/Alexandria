# E4-5 - Destaque em texto inclinado e vertical: resultado das medicoes

Medido no viewer real (WebView2 + PDF.js), mouse real via CDP e Range, em 100% e 200%. Oraculo: PdfPig (caixa tipografica = linha de base +0,718 em / -0,207 em; "vidro" = BoundingBox das letras). Fixtures sinteticas geradas nos testes (sem pacote novo). Testes: `TextoInclinadoNoViewerTests`, `TextoInclinadoNosLivrosReaisTests`, helpers `OraculoInclinado`, `CasosInclinados`.

## Resultado resumido

- Selecao e citacao exatas (ordem do content stream = ordem do PDF.js) em todos os casos, por mouse e por Range, com e sem /Rotate 90/180/270.
- Retangulos sempre em [0,1], x0<x1, y0<y1, sem degenerados; uniao sempre CONTEM a caixa esperada (folga maxima de cobertura 1,5 pt de tolerancia; medido -2,2 a 0,16 pt).
- IoU texto inclinado (30, 45, 60, 135 graus; paragrafo a 30; linha mista): tipografico 0,968 a 0,991; vidro 0,903 a 0,991 (minimo 0,903). Todos >= 0,9.
- Texto alinhado aos eixos (0, 90, 270, coluna): IoU ao longo da linha 0,99 a 1,0; no eixo transversal 0,81 (100%) a 0,83 (200%). Causa estrutural: a caixa DOM da linha tem ~1,12 em e a caixa tipografica do PdfPig 0,925 em. E identico ao controle horizontal (h0), portanto nao e efeito da inclinacao e nao altera o comportamento aprovado no E4-1. Usando o vidro, 0,64 a 0,84.
- Razao de area retangulo/texto numa unica linha inclinada: 30 graus ~7,1x; 45 graus ~10,8x; 60 graus ~6,0x; 135 graus ~7,8x; paragrafo de 3 linhas a 30 graus 3,3x; alinhado ~1,24x. Limitacao da opcao aprovada (caixa alinhada aos eixos); quadrilateros exigem aprovacao do gestor.

## Correcoes no produto (dentro da opcao aprovada, sem quadrilateros)

1. `geometria.js` `separadorDaCitacao`: entre trechos girados/inclinados as caixas na tela se sobrepoem e a citacao saia colada ("paragrafosegunda", "livroRASCUNHOLinha06"). Novo separador no referencial do texto (mesma linha: |w| <= 0,5 altura; espaco se vao > 0,15 altura). Pares horizontais mantem a regra antiga.
2. `geometria.js` `mesclarPorLinha`: passa a mesclar por classe de direcao (`h`, `v`, `i<n>`); antes uma linha vertical/inclinada se fundia com linhas horizontais (margem lateral: 1 retangulo, inflacao 3,08x; agora 5 retangulos, 1,22x; marca d'agua a 45 graus: 9 retangulos, 1,09x). Mutacao verificada: sem a correcao em `selecao.js`/`geometria.js` os casos p30, marca e margem falham (citacao colada).
3. `selecao.js`: `direcaoDoSpan` (matriz do span para a classe; span + `.textLayer` para o angulo na tela, necessario com /Rotate).
- Limite de 500 retangulos por pagina, regra das 2 paginas e `incompleta` verificados com texto inclinado (30x24 trechos a 25 graus).
- `geom_version` permanece 1 (geometria continua de retangulos alinhados aos eixos). A ARCHITECTURE 3.7 cita "VersaoGeometria 2.0": divergencia de documentacao a decidir.

## Limitacoes de medida/ambiente

- O Chromium resolve o clique em texto girado pela ponta do span com vies de ate meio caractere; o mouse precisa soltar dentro do primeiro/ultimo caractere (helper `sondar`). Fora do span o offset e arbitrario. Isso e comportamento do Chromium, nao do viewer.
- Pilha de letras em pe (um span por letra): por Range exato (63 retangulos); por mouse o caret empata no meio do span de 1 caractere e perde a ultima letra (62/63), medido so por Range. A citacao dessa pilha sai com espacos entre as letras.
- Colunas mais altas que a tela so por Range.

## Desenho, descarte, clique e anotacao

Testes `Destaque_desenhado_contem_a_caixa_do_texto_inclinado_...`, `Destaque_inclinado_sobrevive_ao_descarte_...` e `Anotar_sobre_texto_inclinado_...`: o retangulo desenhado contem a caixa da camada de texto em 100% e 200%, com e sem /Rotate; sobrevive ao descarte/recriacao da pagina; o clique no texto emite `destaqueClicado`; "Anotar" sobre texto inclinado pede a acao e o pino fica na margem na altura do trecho.

## Livros reais (copias temporarias; livros/ nunca e origem; hashes conferidos antes/depois)

Varredura PdfPig de todas as paginas (`ALEXANDRIA_VARREDURA_INCLINADOS=1`). Os "itens inclinados" da amostra NAO sao texto girado: nenhuma letra tem linha de base fora do horizontal. Sao texto OBLIQUO (matriz `Tm` com cisalhamento c/a = 0,33, italico simulado), com linha de base horizontal:

| Livro | trechos obliquos | paginas | capitular | numero | ornamento | texto |
|---|---|---|---|---|---|---|
| Karamazov | 1915 | 243 | 0 | 0 | 8 | 1907 |
| Frankenstein | 112 | 58 | 0 | 0 | 3 | 109 |
| 1984 | 87 | 41 | 0 | 1 | 2 | 84 |
| Memorias do Subsolo | 40 | 14 | 0 | 0 | 0 | 40 |
| A Republica | 1 | 1 | 0 | 0 | 0 | 1 |

Trechos girados reais: 0 nos cinco livros. Selecao com mouse real e Range em 12 paginas (3 por livro, exceto A Republica: 1 trecho "Platao", curto demais para o criterio): citacao exata e retangulos conferem com o PdfPig (erro X max 1,44 pt, erro centro Y max 2,12 pt, IoU X min 0,990). Nenhum caso-problema. Detalhes: `inclinado-livros-varredura.txt` e `inclinado-livros-selecao.txt` em `ALEXANDRIA_RESULTADOS_VIEWER`.

## Recomendado, nao executado

Verificacao visual no app real (G6), mouse fisico em texto girado, selecao em todos os 2.155 trechos obliquos dos livros (so amostra de 12), PDFs reais com texto girado (a amostra nao tem).
