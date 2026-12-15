# Marca do ALEXANDRIA: o farol, uma luz só

> G6 · 2026-12-14 · Orochi. Decisão do gestor: proposta **B (farol)** e **trocar a esfera armilar pela nova marca em todos os lugares do app** (resposta literal "B e trocar a esfera", registrada em `memory/APPROVALS.md`).
> Este arquivo é a especificação para a Demeter (troca dentro do app) e para a Hefesto (.ico e instalador). Só design: nada aqui altera `src/`, `tests/` ou `instalador/`.

## 1. Papel

"A marca existe para achar o ALEXANDRIA num relance entre outras janelas e atalhos, e para dizer que é a biblioteca da noite. Ela não é ilustração nem lugar para escrever o nome." O farol de Alexandria em três andares de pedra, com **a única luz acesa no alto** (a lâmpada da Rota A).

## 2. Arquivos (fonte = SVG)

Pasta `design/alexandria/icone/final/`:

| Arquivo | Uso |
|---|---|
| `svg/alexandria-icone-256.svg` | Mestre do ícone do sistema (placa + torre). |
| `svg/alexandria-icone-{64,48,40,32,24,20,16}.svg` | Um desenho por tamanho, na grade de pixels do próprio tamanho. Nenhum tamanho sai de outro redimensionado. |
| `svg/alexandria-simbolo.svg` | Torre sem placa, grade 256, só sobre azul-noite (usos grandes). |
| `svg/alexandria-marca-24.svg` · `alexandria-marca-16.svg` · `alexandria-marca-16-inativa.svg` | Marca **dentro do app**: torre sem placa, só cores da paleta. |
| `svg/inno-assistente-grande.svg` · `svg/inno-assistente-pequena.svg` | Imagens do assistente do Inno (164 × 314 e 58 × 58). |
| `png/alexandria-icone-{256,64,48,40,32,24,20,16}.png` | PNG RGBA 32 bits, renderizados de cada SVG no tamanho exato (fundo transparente). Entrada do .ico. |
| `png/inno-assistente-grande-164x314.png` · `-328x628.png` | Imagem grande do assistente, 1x e 2x (opaca, fundo `noite`). |
| `png/inno-assistente-pequena-58.png` · `-116.png` | Imagem pequena do assistente, 1x e 2x (fundo transparente). |
| `fonte/renderizar-png.js` | Gera todos os PNG a partir dos SVG com o Brave headless (Node, sem pacote). `node design/alexandria/icone/final/fonte/renderizar-png.js` |
| `index.html` · `prints/final.png` | Prova: tamanhos 1x claro/escuro, ampliação ×6, marca no app (ativa/inativa) e o assistente. |

Convenção de nome: `alexandria-icone-<px>` = ícone do sistema com placa; `alexandria-marca-<px>[-inativa]` = marca dentro do app, sem placa; `alexandria-simbolo` = torre sem placa em grade grande; `inno-assistente-<grande|pequena>[-<tamanho>]` = imagens do instalador.

### Cores

| Peça | Ícone do sistema | Marca no app (ativa) | Marca no app (janela inativa) |
|---|---|---|---|
| Placa | `#0E1726` (noite) + filete `#33405F` 1 px por dentro | sem placa | sem placa |
| Base, andar de baixo | `#B7AE9C` (tinta2) | tinta2 | tinta3 |
| Cornijas, lanterna, telhado | `#EDE6D6` (mármore) | mármore | tinta3 |
| Andar do meio | `#D3CBB9` de 32 para cima (tom de volume na direção da luz); tinta2 em 24, 20 e 16 | tinta2 | tinta3 |
| Porta (32 para cima) | noite | não existe em 24/16 | — |
| **Janela da lanterna** | `#D9A441` (ouro) | ouro | **pedra** (a luz apaga; a janela fica da cor do fundo) |

Ajuste de acabamento em relação à proposta mostrada: em 24 e 16 o andar do meio passou de `#D3CBB9` para tinta2, porque `#D3CBB9` encostado no mármore da lanterna sumia nesses tamanhos. O desenho e as proporções não mudaram. Entraram 20, 40, 48 e 64 com desenho próprio (antes 64 e 48 eram o mestre reduzido).

## 3. Onde a esfera aparece hoje (varredura de 2026-12-14)

### No código (troca pela Demeter)

| # | Lugar | Arquivo:linha | Hoje |
|---|---|---|---|
| C1 | Recurso da marca | `src/Alexandria.Desktop/Tema/Icones.xaml:33-48` | `GeometryGroup x:Key="IcEsfera"` (grade 24, traço). |
| C2 | Barra da Estante (56), à esquerda | `src/Alexandria.Desktop/Views/EstanteView.xaml:400-405` | `Path` IcEsfera 24 × 24, traço Ouro 1,2 + "ALEXANDRIA" (display 15, mármore). `StackPanel` com `AutomationProperties.Name="ALEXANDRIA"`. |
| C3 | Faixa de 32 das janelas pequenas (partida, segunda instância, nota não salva ao fechar) | `src/Alexandria.Desktop/Tema/Janela.xaml:101-107` e gatilhos `:169-174` | `Path x:Name="Esfera"` 16 × 16, traço Ouro 1,4; janela inativa → traço Tinta3. Visível com `MostrarMarca=True` (estilo `EstiloDeJanelaPequena`, `JanelaDePartida`, `JanelaDeNotaNaoSalva`). |
| C4 | Comentário | `src/Alexandria.Desktop/Janelas/JanelaAlexandria.cs:130` | "Esfera de 16 e ALEXANDRIA na faixa". Atualizar o texto do comentário. |
| C5 | Ícone do executável e das janelas | `.csproj` do Desktop, `MainWindow.xaml`, janelas pequenas | **Não existe hoje** (sem `ApplicationIcon`, sem `Window.Icon`): o Windows mostra o ícone genérico. Entra com o .ico (seção 5). |
| C6 | Instalador | `instalador/Alexandria.iss:57` | `UninstallDisplayIcon={app}\Alexandria.exe` já herda o ícone do exe. Faltam `SetupIconFile`, `WizardImageFile`, `WizardSmallImageFile` (seção 5). |

Não encontrei a esfera em: Leitor (barra, viewer web/PDF.js, avisos), estante vazia do app (DEC-025 tirou a esfera grande), diálogos, menus, avisos. Títulos de janela não têm marca: `MainWindow` usa `Title="Alexandria"`, as pequenas `Title="ALEXANDRIA"` (ver dúvida D3).

### No design (protótipos)

| Arquivo | O que mostrava | O que fiz |
|---|---|---|
| `design/alexandria/prototipo.html` | barra da Estante | trocado para o farol 24 |
| `design/alexandria/estante-madeira/index.html` | barra da Estante | trocado; prints refeitos |
| `design/alexandria/partida/index.html` | faixa das janelas pequenas (e inativa) | trocado para o farol 16 (inativa com a luz apagada); prints refeitos |
| `design/alexandria/e7-5-lacunas/index.html` | barra da Estante e janela de nota não salva | trocado; prints refeitos |
| `design/alexandria/backup-restauracao/index.html` | barra da Estante e janela de partida da restauração | trocado; prints refeitos |
| `prototipo.html` (estado `estante-vazia` do G3) e `estante-madeira` variante `g3` | esfera grande na estante vazia | **mantido** como histórico: o estado vazio aprovado (DEC-025) não tem marca nenhuma. O `<symbol id="i-esfera">` continua nos arquivos só para isso. |
| `design/alexandria/estados/*.png` | prints do G3 | **não refeitos** (histórico do G3; a fonte da verdade da Estante é `estante-madeira/`). |
| `design/rotas/rota-a/` | rota A original | não mexido (histórico). |

## 4. Especificação da troca dentro do app (Demeter)

### 4.1 Recurso (substitui `IcEsfera`)

Desenho exato dos SVG `alexandria-marca-24.svg` e `alexandria-marca-16.svg`. Sugestão: `DrawingBrush` (o elemento que o usa fica fora da árvore de automação, ver 4.5). Colocar num dicionário que veja `Cores.xaml` (os pincéis são `StaticResource`).

```xml
<!-- Marca do ALEXANDRIA: o farol, uma luz so (design/alexandria/icone/MARCA.md). Desenho na grade de pixels: nao esticar. -->
<DrawingBrush x:Key="MarcaFarol24" Stretch="None" ViewboxUnits="Absolute" Viewbox="0,0,24,24" ViewportUnits="Absolute" Viewport="0,0,24,24">
  <DrawingBrush.Drawing>
    <DrawingGroup>
      <GeometryDrawing Brush="{StaticResource Tinta2}"  Geometry="F1 M5,20 H19 V21 H5 Z M7,20 L8,14 H16 L17,20 Z M9,9 H15 V12 H9 Z"/>
      <GeometryDrawing Brush="{StaticResource Marmore}" Geometry="F1 M7,12 H17 V14 H7 Z M9,5 H15 V9 H9 Z M9,5 L12,2.5 L15,5 Z"/>
      <GeometryDrawing Brush="{StaticResource Ouro}"    Geometry="F1 M10,6 H14 V8 H10 Z"/>
    </DrawingGroup>
  </DrawingBrush.Drawing>
</DrawingBrush>
<DrawingBrush x:Key="MarcaFarol16" Stretch="None" ViewboxUnits="Absolute" Viewbox="0,0,16,16" ViewportUnits="Absolute" Viewport="0,0,16,16">
  <DrawingBrush.Drawing>
    <DrawingGroup>
      <GeometryDrawing Brush="{StaticResource Tinta2}"  Geometry="F1 M3,13 H13 V14 H3 Z M5,9 H11 V13 H5 Z M6,6 H10 V8 H6 Z"/>
      <GeometryDrawing Brush="{StaticResource Marmore}" Geometry="F1 M4,8 H12 V9 H4 Z M6,3 H10 V6 H6 Z M7,2 H9 V3 H7 Z"/>
      <GeometryDrawing Brush="{StaticResource Ouro}"    Geometry="F1 M7,4 H9 V6 H7 Z"/>
    </DrawingGroup>
  </DrawingBrush.Drawing>
</DrawingBrush>
<!-- Janela inativa: a pedra em Tinta3 e a luz apagada (Pedra, a cor do fundo da janela pequena). -->
<DrawingBrush x:Key="MarcaFarol16Inativa" Stretch="None" ViewboxUnits="Absolute" Viewbox="0,0,16,16" ViewportUnits="Absolute" Viewport="0,0,16,16">
  <DrawingBrush.Drawing>
    <DrawingGroup>
      <GeometryDrawing Brush="{StaticResource Tinta3}" Geometry="F1 M3,13 H13 V14 H3 Z M5,9 H11 V13 H5 Z M6,6 H10 V8 H6 Z M4,8 H12 V9 H4 Z M6,3 H10 V6 H6 Z M7,2 H9 V3 H7 Z"/>
      <GeometryDrawing Brush="{StaticResource Pedra}"  Geometry="F1 M7,4 H9 V6 H7 Z"/>
    </DrawingGroup>
  </DrawingBrush.Drawing>
</DrawingBrush>
```

`IcEsfera` sai de `Icones.xaml` quando não houver mais uso (confirmar com busca; os testes não o citam).

### 4.2 Barra da Estante (C2)

- Trocar o `Path` por `Border Width="24" Height="24" Background="{StaticResource MarcaFarol24}"`, mesmo lugar, mesmo `Margin` do texto (12 até "ALEXANDRIA"), centralizado na vertical da barra de 56. O texto "ALEXANDRIA" não muda (display 15, SemiBold, espaçamento 0,14, mármore).
- **Não muda com a janela inativa** (como hoje).
- Sem hover, sem clique, sem foco (como hoje).

### 4.3 Faixa das janelas pequenas (C3)

- Trocar `Path x:Name="Esfera"` por `Border x:Name="Farol" Width="16" Height="16" Background="{StaticResource MarcaFarol16}"`. Rótulo "ALEXANDRIA" (12, tinta3, margem 8) não muda. `IsHitTestVisible="False"` continua.
- Gatilho `IsActive=False`: `Background` → `MarcaFarol16Inativa` (no lugar do traço Tinta3 de hoje). É troca de estado, **sem transição nem animação**.
- `MostrarMarca` e quem a liga não mudam.

### 4.4 Tamanho, nitidez e escala

- **Só dois tamanhos dentro do app: 24 (barra da Estante) e 16 (janelas pequenas).** Nunca esticar um no outro; nunca abaixo de 16.
- O desenho é feito na grade de pixels: posição inteira em DIP, `UseLayoutRounding="True"` no elemento (ou herdado), `Stretch="None"`. Em 100% deve ficar igual, pixel a pixel, a `final/prints/final.png` (seção "Dentro do app"). Em 125% e 150% o WPF escala o vetor; um leve amaciamento é aceito (critério: a janela de ouro continua visível e separada do telhado).
- Não usar `RenderOptions.EdgeMode="Aliased"` (o telhado e o andar de baixo têm diagonais).

### 4.5 Acessibilidade

- A marca é **decorativa**: o nome do app já está escrito ao lado e no título da janela. Ela não entra na árvore de automação: usar `Border`/`Rectangle` com o pincel (sem par de automação). **Não usar `Image`** (criaria um item "imagem" sem nome no Narrador).
- Manter `AutomationProperties.Name="ALEXANDRIA"` no `StackPanel` da barra da Estante como está; não acrescentar nome nem `HelpText` ao farol.
- Não é focável e não entra no Tab nem no F6 (como hoje).
- Contraste (WCAG 1.4.11, gráfico 3:1): torre tinta2 sobre noite 8,17:1 e sobre pedra 7,27:1; mármore sobre pedra 12,87:1; ouro sobre pedra 7,11:1; inativa tinta3 sobre pedra 5,29:1. A janela de ouro contra o mármore em volta é 1,81:1: ela se separa pela cor, não pelo brilho, e isso é aceito porque é detalhe de um gráfico decorativo, não informação.
- Alto contraste do Windows: o app não troca as cores hoje; a marca segue o resto (sem regra nova).

### 4.6 Ícone do app nas janelas (C5, junto com o .ico da Hefesto)

- `<ApplicationIcon>` no .csproj do Desktop apontando para o `Alexandria.ico`.
- `Window.Icon` no estilo `EstiloDeJanela` (vale para a principal e as pequenas) com o mesmo .ico como `Resource`, para a barra de tarefas e o Alt+Tab pegarem 16/24/32 certos. A faixa de título própria **continua sem desenhar o ícone** do sistema (aprovado em 2026-12-08: a faixa não é lugar de marca, só as janelas pequenas mostram a marca do app).

### 4.7 O que NÃO muda

- Barra de título de 32 da janela principal: vazia à esquerda, sem marca.
- Textos, tamanhos, espaçamentos, ordem de foco e cores de tudo em volta da marca.
- Estante vazia: continua sem marca (DEC-025).
- Leitor: continua sem marca (o título do livro ocupa a barra).
- Feixe de luz, grão, madeira: sem mudança. **Nenhuma animação nova** (nem brilho na lanterna, nem acender ao ativar a janela).
- `MostrarMarca`, testes que a usam, textos de partida.

### 4.8 Critérios de aceite (Demeter)

1. Nenhum uso de `IcEsfera` no app; a busca por "Esfera" só acha histórico.
2. Barra da Estante a 100%: farol 24 + ALEXANDRIA, igual a `final/prints/final.png` e a `estante-madeira/prints/inteira-varias.png`.
3. Janela de partida e janela de nota não salva: farol 16 + ALEXANDRIA; ao clicar em outra janela, a torre fica tinta3 e a luz apaga; ao voltar, acende (sem transição).
4. Narrador/Accessibility Insights: nenhum item novo de imagem na barra da Estante nem na faixa.
5. 125% e 150%: a janela de ouro continua visível nos dois tamanhos.

## 5. Ícone do sistema e instalador (Hefesto)

- **.ico:** 16, 20, 24, 32, 40, 48, 64 e 256, cada um do PNG correspondente em `final/png/` (RGBA 32 bits, sem redimensionar). Sem os tamanhos 20 e 40, o Windows a 125% reduz o 24 e o 48 e o farol borra.
- **Inno Setup 6.7** (o instalado em `%LOCALAPPDATA%\Programs\Inno Setup 6`; o `whatsnew` dele diz que `WizardImageFile` e `WizardSmallImageFile` aceitam PNG desde 6.5.2 e que a área pequena passou a 58 × 58):
  - `SetupIconFile` = o mesmo .ico.
  - `WizardImageFile=…\inno-assistente-grande-164x314.png,…\inno-assistente-grande-328x628.png` (o Inno escolhe pela escala; com `WizardSizePercent` padrão de 120 ele já usa a imagem maior a 100%).
  - `WizardSmallImageFile=…\inno-assistente-pequena-58.png,…\inno-assistente-pequena-116.png`.
  - `WizardImageBackColor=#0E1726`, para a sobra, se houver, ser azul-noite e não branca.
  - A imagem grande não tem o nome escrito (a página ao lado já diz ALEXANDRIA). A pequena tem fundo transparente: a placa aparece sobre o cabeçalho branco.
- Teste: o Windows guarda ícones em cache; conferir em 100%, 125% e 150%, barra de tarefas clara e escura, Explorer, menu Iniciar, Área de Trabalho e Aplicativos e recursos.

## 6. Regra de uso da marca

Ver `design/identidade/receitas.md` (Marca) e `gosto.md` (2026-12-14). Resumo: ouro só na janela da lanterna; mínimo 16 px; placa só no ícone do sistema; dentro do app, só sobre noite ou pedra; sobre fundo claro, só o ícone com placa.
