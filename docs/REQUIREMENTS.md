# Requisitos

**Fonte:** `planejamento_biblioteca_digital.md` v0.1 (06/12/2026). **Rascunho G1 de 2026-12-07, aguardando aprovação.**
Convenção: **[Fato]** vem do whitepaper; **[Proposta]** é recorte ou sugestão de Shaka; **[Dúvida]** depende do gestor.

## Objetivo
[Fato] Aplicação de biblioteca digital pessoal para organizar, ler e consultar livros em PDF, com anotações, e depois consulta por IA (RAG com fontes verificáveis), exportação ao Obsidian e app Android complementar.
[Proposta] Este G1 cobre o **MVP Windows**. As demais fases (IA, Obsidian, Android, sync) ficam registradas como evolução, sem requisitos detalhados agora.

## Usuários e contexto
- [Fato] Uso pessoal, um único usuário com coleção própria de livros e materiais de estudo.
- [Fato] Plataforma principal: Windows. Android é futuro e mais enxuto.
- [Fato] Funciona offline; dados locais por padrão.

## Requisitos funcionais

### MVP (Windows)
| ID | Requisito | Origem |
|---|---|---|
| RF-001 | Importar PDFs do dispositivo | Fato |
| RF-002 | Registrar título, autor, editora, ano, descrição e outros metadados disponíveis | Fato |
| RF-003 | Corrigir metadados manualmente | Fato |
| RF-004 | Listar, abrir, ordenar e pesquisar livros | Fato |
| RF-006 | Abrir e navegar por PDFs no app | Fato |
| RF-007 | Salvar automaticamente a última posição de leitura | Fato |
| RF-008 | Marcadores de página | Fato |
| RF-009 | Destacar trechos associados à página de origem | Fato |
| RF-010 | Criar, editar e excluir anotações | Fato |
| RF-011 | Pesquisar texto dentro de um livro | Fato |
| RF-012 | Extrair texto dos PDFs para indexação, quando possível | Fato |
| RF-026 | Remover livro: opção "só da biblioteca" ou "também o arquivo" (§5, observações) | Fato, ganha ID |
| RF-027 | Mensagens claras para PDFs protegidos, danificados ou sem camada de texto (§5) | Fato, ganha ID |

### Próxima etapa (não entra no MVP)
RF-005 coleções/tags; RF-013 detecção de OCR; RF-014 busca multilivros; RF-015 a RF-018 consulta por IA e provedores; RF-019 a RF-021 exportação Markdown/Obsidian; RF-025 backup e restauração.

### Futuro
RF-022 a RF-024 sincronização e Android.

### Divergência encontrada no whitepaper
- **RF-025 (backup)** está como "Próxima etapa" (§5), mas o critério de sucesso 7 do MVP (§16) o inclui "caso entre no corte final", e RNF-012 exige estratégia de backup. [Dúvida D-07]
- **RF-005 (coleções/tags)** é "Próxima etapa", mas a entidade `Collection`/`Tag` aparece no modelo inicial. [Proposta] Manter fora do MVP e só prever no modelo.

## Requisitos não funcionais
[Fato, aplicáveis ao MVP] RNF-001 offline; RNF-002 privacidade; RNF-004 integridade; RNF-005 interface responsiva em importação/indexação; RNF-006 tarefas longas com progresso e cancelamento quando viável; RNF-007 manutenibilidade; RNF-008 testabilidade; RNF-011 acessibilidade e usabilidade; RNF-014 logs sem expor segredos.
[Fato, reservados para etapas futuras] RNF-003 credenciais (quando houver IA); RNF-010 reuso no Android; RNF-013 transparência da IA; RNF-009 portabilidade (Markdown); RNF-012 backup.
[Pendente] Metas quantitativas de desempenho só após testes com PDFs reais e o hardware-alvo (§6).

## Restrições e dependências
- [Fato] C# e .NET; WPF no Windows; SQLite local. Versões a confirmar no início da implementação.
- [Fato] Leitor PDF proposto: PDF.js em WebView2. **Risco aberto:** seleção de texto e número da página.
- [Fato] Núcleo de domínio independente de UI, banco, leitor e provedor de IA.
- [Fato] Chaves de API e envio de conteúdo a terceiros só com ação explícita.
- [Fato] A stack é proposta a validar por prova de conceito. A decisão formal é do G2/G4, não deste gate.

## Fora de escopo
- [Fato] Do produto inicial: loja de livros, formatos além de PDF, audiolivro, rede social, edição avançada de PDF, sync em nuvem completa, iOS, monetização, treino de modelos.
- [Fato] Do MVP: Android, sincronização, RAG completo, múltiplos provedores de IA, OCR avançado, Obsidian bidirecional, colaboração, nuvem própria.

## Critérios de aceite (MVP)
1. Importar um PDF e encontrá-lo na biblioteca.
2. Abrir e ler o PDF sem leitor externo.
3. Fechar e reabrir o app mantendo livro e progresso.
4. Marcadores, destaques e anotações ficam associados às páginas corretas (número de página do PDF, não posição estimada).
5. Pesquisar texto em PDFs com camada de texto.
6. Nenhum dado registrado é perdido ao reabrir.
7. Backup e restauração, se aprovado no corte do MVP (D-07).
8. PDF protegido, danificado ou sem texto gera mensagem clara e não derruba o app.
[Proposta] Cada critério ganha teste de aceite observável no G4. Metas de desempenho serão fixadas após a amostra de PDFs.

## Dúvidas em aberto
Priorizadas por risco para o MVP. As 1 a 6 bloqueiam o G2.

| # | Dúvida | Por que importa | Recomendação de Shaka |
|---|---|---|---|
| D-01 | Os PDFs são **copiados** para uma pasta gerenciada ou ficam onde estão? | Define importação, exclusão, duplicatas e backup | Copiar para pasta gerenciada (arquivo não some nem muda de lugar; backup simples). Troca: usa mais disco |
| D-02 | Política de duplicatas (hash igual, mesmo título) | Integridade do catálogo | Detectar por hash e avisar; deixar o gestor escolher importar ou pular |
| D-03 | Volume esperado: quantos livros e tamanho do maior PDF? | Dimensiona indexação e desempenho | Informar números reais (ordem de grandeza basta) |
| D-04 | Versão mínima do Windows | Afeta WebView2 e .NET | Windows 10 22H2 ou superior (você está no Windows 10 Home 19045) |
| D-05 | Você pode fornecer uma amostra de PDFs reais (texto, escaneados, grandes)? | Base da prova de conceito e dos testes | Sim, 10 a 20 arquivos variados |
| D-06 | Nome definitivo do app | Namespaces, projetos, identidade visual | Pode ficar provisório até o G3, mas o nome entra no código no G5 |
| D-07 | Backup/restauração entra no MVP? | Divergência do whitepaper (acima) | Incluir backup simples (cópia do banco e dos arquivos); restauração é o que dá valor |
| D-08 | Metadados automáticos: ler do PDF (título/autor embutidos) ou só manual no MVP? | Esforço e qualidade do catálogo | Ler o que o PDF trouxer e permitir correção (RF-003) |
| D-09 | Biblioteca de extração de texto | Licença e qualidade | Decidir no G2 com prova de conceito (não pedir agora) |
| D-10 | Estratégia de OCR, vetorial, provedores de IA, formato Obsidian, sync, autenticação | Só afetam etapas pós-MVP | Adiar; registrar para o G2 como "planejados, não decididos" |
| D-11 | Consulta global ou por livro/coleção; histórico de conversas e privacidade | Só afeta a fase de IA | Adiar |

**Status de aprovação G1:** Aprovado em 2026-12-07 ("Aprovo, adote recomendações"). Adotadas as recomendações de D-01, D-02, D-04, D-06, D-07 e D-08; D-09 a D-11 adiadas; D-03 e D-05 aguardam dados do gestor. RF-025 (backup simples) passa a fazer parte do MVP. Detalhes em `memory/APPROVALS.md` e `memory/DECISIONS.md`.
