# Planejamento (G2)

**Rascunho de 2026-12-07, aguardando aprovação do gestor.**
Base: `docs/REQUIREMENTS.md` (G1 aprovado) e `planejamento_biblioteca_digital.md`.
Convenção: **[Fato]** vem de documento aprovado; **[Proposta]** é recomendação de Shaka; **[Hipótese]** precisa de validação.
Nenhuma estimativa de prazo, pois o whitepaper pede estimar só após a validação técnica.

## 1. Entregas do MVP

| # | Entrega | Requisitos | Prioridade |
|---|---|---|---|
| E1 | Fundação: solução .NET, banco SQLite com migrações, logs, testes | RNF-004, 007, 008, 014 | Alta |
| E2 | Importação e catálogo: copiar PDF, hash, duplicatas, metadados automáticos e manuais, remover livro | RF-001 a 004, 026, 027 | Alta |
| E3 | Leitor: abrir e navegar, última posição, marcadores | RF-006 a 008 | Alta |
| E4 | Destaques e anotações ligados à página | RF-009, 010 | Alta |
| E5 | Extração de texto e busca dentro do livro | RF-011, 012 | Média (depende da PoC-2) |
| E6 | Backup e restauração simples | RF-025 (DEC-005) | Média |
| E7 | Acabamento: acessibilidade, responsividade da UI, tratamento de erros, empacotamento | RNF-005, 006, 011 | Média |

[Proposta] Ordem: E1, E2, E3, E4, E5, E6, E7. O leitor vem antes da busca porque destaque e anotação dependem dele. A PoC-1 vem antes de tudo, pois pode mudar o desenho de E3 e E4.

## 2. Provas de conceito (antes do G4)

Os dois riscos que o whitepaper manda validar. Rodam como protótipos descartáveis, **fora do código do produto**.

| PoC | Pergunta a responder | Critério de sucesso |
|---|---|---|
| PoC-1 | PDF.js em WebView2 consegue selecionar texto, devolver o **número da página do PDF** e a posição, e redesenhar destaques salvos? | Destaque criado, app fechado e reaberto, destaque reaparece na página e no trecho corretos, em PDFs variados |
| PoC-2 | Uma biblioteca .NET extrai texto **por página** com qualidade, e o SQLite FTS5 busca com referência de página? | Busca de uma palavra devolve as páginas certas em PDFs textuais; PDF escaneado é detectado como "sem texto" |

Dependem de **D-05** (amostra de PDFs reais), ainda pendente. Sem ela, uso PDFs públicos de teste, o que fica mais fraco.

## 3. Roadmap do MVP (sequência, sem prazos)

Reorganiza as fases 0 a 3 do whitepaper, com backup e extração de texto dentro do MVP.

1. **Fase A. Descoberta técnica:** PoC-1, PoC-2, amostra de PDFs. *Saída:* relatório de PoC e decisão de stack final.
2. **Fase B. Design (G3) e arquitetura (G4):** identidade visual, telas, módulos, modelo de dados, plano de testes. As referências em `referencias/` entram aqui.
3. **Fase C. Fundação e catálogo (E1, E2).**
4. **Fase D. Leitura (E3, E4).**
5. **Fase E. Busca, backup e acabamento (E5, E6, E7).**
6. **Fase F. Validação (G6) e entrega (G7).**

[Proposta] A Fase A pode rodar em paralelo ao início da B (design), pois não dependem entre si.

## 4. Stack proposta, com alternativas

Nada abaixo foi adicionado ao projeto. Cada dependência precisa de sua aprovação (nova dependência exige aval do gestor). Versões e licenças serão confirmadas na PoC e no G4, conforme o whitepaper.

| Área | Recomendação | Alternativas | Observação |
|---|---|---|---|
| Plataforma e linguagem | C# em .NET 10 LTS **[Fato, direção do whitepaper]** | .NET 8 LTS | Confirmar o SDK instalado e o suporte vigente |
| UI Windows | WPF **[Fato]** | WinUI 3 | WPF já decidido pelo gestor; maduro e com WebView2 |
| Leitor PDF | PDF.js em WebView2 **[Fato, a validar na PoC-1]** | PDFium via wrapper nativo; componente comercial | Se a PoC-1 falhar, a alternativa é PDFium. Componente comercial só com aprovação por causa de custo e licença |
| Extração de texto | PdfPig (Apache 2.0) **[Hipótese, PoC-2]** | PDFium; MuPDF (licença AGPL/comercial, exige cuidado) | Escolha final na PoC-2, que também mede qualidade com PDFs reais |
| Banco | SQLite **[Fato]** com `Microsoft.Data.Sqlite` | — | Já decidido |
| Acesso a dados | SQL direto com Dapper **[Proposta]** | EF Core (whitepaper: "se justificar") | Modelo pequeno e busca FTS5 favorecem SQL direto. EF Core ajuda nas migrações. Decidir no G4 com Newt |
| Busca textual | SQLite FTS5 **[Fato, a validar]** | Lucene.NET | Validar na PoC-2 |
| Padrão de UI | MVVM com CommunityToolkit.Mvvm **[Proposta]** | Prism; ReactiveUI | Menos dependência e mais simples |
| Logs | Microsoft.Extensions.Logging com Serilog em arquivo **[Proposta]** | Só logging padrão | Sem segredos nem conteúdo de livros nos logs (RNF-014) |
| Testes | xUnit **[Fato]** | NUnit | Já decidido |
| Versionamento | Git e GitHub **[Fato]** | — | O projeto ainda não é repositório git; criar no G5 com aprovação |

### Estrutura da solução (proposta)
`Domain`, `Application`, `Infrastructure`, `Desktop` e três projetos de teste. `Contracts` e `Mobile` só quando forem necessários (o whitepaper diz que não é preciso criar projetos vazios). Detalhamento no G4.

## 5. Planejado, mas não decidido (pós-MVP)

[Fato, D-09 a D-11 adiadas] OCR, armazenamento vetorial, provedores de IA, consulta global ou por livro, histórico de conversas, formato de exportação Obsidian, servidor de sincronização, autenticação. [Proposta] Revisitar no G2 de cada etapa pós-MVP. No MVP, só garantir que o modelo de dados use IDs estáveis (e preveja coleções/tags e reindexação) para não travar essas etapas.

## 6. Riscos do planejamento

| Risco | Mitigação |
|---|---|
| PoC-1 mostra que PDF.js não dá página/posição confiáveis | Alternativa PDFium; replanejar E3 e E4 |
| Qualidade de extração ruim em PDFs reais | Testar 2 bibliotecas na PoC-2; mensagens claras para PDFs sem texto (RF-027) |
| Sem a amostra real (D-05), a PoC fica fraca | Gestor fornecer 10 a 20 PDFs |
| Escopo crescer (IA, Obsidian) | Qualquer inclusão passa por aprovação do gestor |
| Licença de bibliotecas | Checar licença de cada dependência antes de aprovar |
| Volume desconhecido (D-03) | Dimensionar índice e testes de desempenho quando o gestor informar |

## 7. Pendências para o gestor

- D-03 (volume de livros e maior PDF) e D-05 (amostra de PDFs): ainda abertas.
- Decidir se a Fase A (PoCs) já pode começar após o G2, em paralelo ao G3.

**Status de aprovação G2:** Pendente.
