<div align="center">

<img src="design/alexandria/icone/final/png/alexandria-icone-256.png" alt="Ícone do ALEXANDRIA" width="128" height="128">

# ALEXANDRIA

**Sua biblioteca digital pessoal de PDFs, no Windows. Local, privada e feita para ler.**

![Versão](https://img.shields.io/badge/vers%C3%A3o-1.0.0-8a6d3b)
![Plataforma](https://img.shields.io/badge/plataforma-Windows%2010%2F11-2b2b2b)
![.NET](https://img.shields.io/badge/.NET-10-512bd4)
![Uso](https://img.shields.io/badge/uso-pessoal-555555)

</div>

---

## O que é

ALEXANDRIA organiza, abre e consulta a sua coleção de livros em PDF. Os livros ficam no seu computador, os dados também, e **nada sai da sua máquina**. Depois de instalado, funciona sem internet.

O visual segue a ideia de "Alexandria à noite": uma estante escura de madeira, luz quente e foco total na leitura.

## Objetivo

Transformar uma pasta bagunçada de PDFs em uma biblioteca de verdade: achar o livro, voltar exatamente onde parou, marcar, anotar e buscar uma frase dentro dele, sem depender de nuvem, conta ou assinatura.

## O que ela faz

| Área | Recursos |
|---|---|
| **Importar** | Adiciona PDFs por Ctrl+O ou arrastando. Detecta duplicatas e lê título e autor do arquivo quando existem. |
| **Estante** | Grade de livros, busca e ordenação, progresso de leitura, "Continuar" no último livro, edição de título e autor, remoção com envio do PDF à Lixeira. |
| **Leitor** | Leitor de PDF (PDF.js em WebView2), zoom, ir para a página, lembra a última posição de cada livro. |
| **Anotar** | Marcadores de página, destaques de trecho e notas ligadas à página de origem. |
| **Buscar** | Busca de texto dentro do livro, com ou sem acento, indicando as ocorrências por página. |
| **Backup** | Um único arquivo `.alexandria-backup` com o banco e os PDFs, e restauração com reinício automático do app. |
| **Proteção** | Se o PDF original for alterado, o app avisa e mantém os seus destaques. |

## Como instalar

**Requisitos**
- Windows 10 ou 11, 64 bits.
- Microsoft Edge WebView2 Runtime. Já vem no Windows 11 e em quase todo Windows 10 atualizado. Se faltar, o instalador avisa onde baixar (ele não baixa nada sozinho).

**Passo a passo**
1. Gere o instalador (veja abaixo) ou use o `Alexandria-1.0.0-Setup.exe` que você recebeu.
2. Dê duplo clique. A instalação é **por usuário** e não pede administrador.
3. O Windows pode mostrar o aviso do SmartScreen, porque o instalador **não é assinado**. É esperado: escolha "Mais informações" e depois "Executar assim mesmo", se você confia na origem.
4. Abra o ALEXANDRIA pelo menu Iniciar.

**Onde ficam os seus dados:** `%LocalAppData%\ALEXANDRIA\`. Para desinstalar, use Configurações > Aplicativos. O Windows pergunta se você quer apagar também os dados, e **o padrão é manter**.

Instruções de uso do dia a dia, backup, restauração e solução de problemas: [docs/OPERACAO.md](docs/OPERACAO.md).

## Como compilar e gerar o instalador

Requisitos: Windows, [.NET SDK](https://dotnet.microsoft.com/download) conforme o `global.json`, PowerShell e [Inno Setup 6](https://jrsoftware.org/isinfo.php) (só para o instalador).

```powershell
# Compilar e rodar todos os testes
dotnet build Alexandria.sln -c Release
dotnet test Alexandria.sln -c Release

# Publicar o app autocontido (win-x64) e conferir a publicação
.\tools\publicar.ps1

# Gerar o Setup a partir da pasta publicada
.\tools\gerar-instalador.ps1 -Pasta artefatos\publicacao\<pasta-publicada>
```

O Setup sai em `artefatos\instalador\`, com o arquivo `.sha256` ao lado.

## Como é feito

| Camada | Tecnologia |
|---|---|
| Interface | C# 14 / .NET 10, WPF |
| Leitura de PDF | PDF.js dentro do WebView2 |
| Dados | SQLite com busca de texto FTS5 (Dapper) |
| Extração de texto | PDFium, em processo separado do app |
| Instalador | Inno Setup, instalação por usuário |

Projetos em `src/`: `Alexandria.Domain`, `Alexandria.Application`, `Alexandria.Infrastructure`, `Alexandria.Desktop` e `Alexandria.Extractor`. Os testes ficam em `tests/` (mais de 4.500 testes automáticos).

## Documentação

| Documento | Para quê |
|---|---|
| [docs/OPERACAO.md](docs/OPERACAO.md) | Instalar, desinstalar, backup, restauração, logs e limitações |
| [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) | Requisitos |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Arquitetura e decisões técnicas |
| [docs/DATA-MODEL.md](docs/DATA-MODEL.md) | Modelo de dados |
| [docs/G6-RELATORIO.md](docs/G6-RELATORIO.md) | Relatório de validação: o que foi testado e o que não foi |
| [CHANGELOG.md](CHANGELOG.md) | Histórico de versões |
| [design/identidade/](design/identidade/) | Identidade visual ("Alexandria à noite") |

## Estado e limitações

A versão **1.0.0** passou por uma validação real (G6) com importação, estante, leitor, busca, backup e restauração, **com ressalvas declaradas**. O que **não** foi testado:

- Acessibilidade: leitor de tela, escalas de tela (DPI) e alto contraste.
- Atalhos de teclado conferidos fisicamente, e uso com uma biblioteca grande de verdade.
- PDFs escaneados e de várias colunas; livros com cerca de 3.000 páginas.
- Casos extremos de restauração (pacote adulterado, interrupção no reinício, destino em rede ou pen drive).

A lista completa está em [docs/G6-RELATORIO.md](docs/G6-RELATORIO.md). O instalador não é assinado e a distribuição prevista é para **uso pessoal**.

## Como este projeto foi feito

O ALEXANDRIA foi desenvolvido com o auxílio da equipe de agentes **HUDSON** (coordenação, engenharia, frontend, design, dados e documentação), trabalhando com um gestor humano que aprovou cada fase (requisitos, planejamento, design, arquitetura, implementação, validação e entrega).

## Licença

Projeto de uso pessoal; sem licença de redistribuição definida. Os componentes de terceiros e suas licenças estão em [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
