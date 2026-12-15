# Biblioteca Digital Pessoal

## Documento inicial de concepção e planejamento

**Versão:** 0.1 --- Documento de discussão\
**Data:** 06/12/2026\
**Status:** Proposta inicial; decisões ainda sujeitas à validação
durante o detalhamento técnico.

------------------------------------------------------------------------

## 1. Resumo executivo

A proposta é desenvolver uma biblioteca digital pessoal para organizar,
ler e consultar livros em PDF, com recursos de anotação e assistência
por inteligência artificial. A aplicação terá como plataforma principal
o Windows e, futuramente, contará com um aplicativo Android mais enxuto,
voltado à leitura, consulta e anotações.

O sistema deverá funcionar como uma ferramenta independente: seus
recursos centrais não dependerão do Obsidian nem de um fornecedor
específico de inteligência artificial. A integração com o Obsidian será
uma capacidade adicional, planejada para exportar e, em uma etapa
posterior, sincronizar conhecimento em arquivos Markdown.

A solução será desenvolvida principalmente em C# e .NET, com uma
arquitetura modular que permita compartilhar regras de negócio entre as
plataformas e manter interfaces específicas para Windows e Android.

### Visão do produto

Uma biblioteca pessoal na qual o usuário possa:

-   armazenar e organizar seus livros digitais;
-   ler PDFs em um leitor integrado;
-   destacar trechos, registrar comentários e acompanhar o progresso;
-   pesquisar o conteúdo dos livros;
-   fazer perguntas à biblioteca e receber respostas fundamentadas em
    trechos e páginas;
-   transformar leituras e anotações em conhecimento reutilizável;
-   levar esse conhecimento ao Obsidian;
-   acessar livros e anotações selecionados no Android.

------------------------------------------------------------------------

## 2. Objetivos

### 2.1 Objetivo geral

Construir uma aplicação multiplataforma de biblioteca digital pessoal,
centrada na leitura e na consulta inteligente de documentos PDF, com
armazenamento local, recursos de anotação, IA híbrida e integração
futura com o Obsidian.

### 2.2 Objetivos específicos

1.  Permitir importar, catalogar, organizar e remover livros em PDF.
2.  Oferecer uma experiência de leitura integrada e confortável.
3.  Registrar progresso de leitura, marcadores, destaques e anotações.
4.  Permitir busca textual no conteúdo dos livros.
5.  Implementar consulta inteligente baseada no conteúdo importado, com
    referências verificáveis às fontes.
6.  Suportar provedores de IA locais e remotos por meio de uma camada de
    abstração.
7.  Exportar anotações e conhecimento em Markdown, preservando
    referências ao livro e à página.
8.  Preparar a arquitetura para uma aplicação Android complementar.
9.  Prever sincronização futura entre Windows e Android, sem tornar a
    nuvem obrigatória para o funcionamento básico.
10. Preservar a propriedade e a portabilidade dos dados do usuário.

### 2.3 Fora do objetivo inicial

Não fazem parte do primeiro MVP:

-   loja de livros ou distribuição comercial de e-books;
-   suporte garantido a todos os formatos de documentos;
-   leitura em voz alta ou audiolivros;
-   rede social, compartilhamento público ou recursos comunitários;
-   edição avançada de PDFs;
-   sincronização em nuvem completa;
-   aplicativo iOS;
-   sistema de assinatura ou monetização;
-   treinamento de modelos próprios de IA.

Esses itens podem ser reavaliados futuramente, mas não devem aumentar o
escopo inicial sem justificativa.

------------------------------------------------------------------------

## 3. Público e cenários de uso

O produto é inicialmente destinado ao uso pessoal, com foco em uma
pessoa que mantém uma coleção própria de livros e materiais de estudo.

### Cenários principais

**Organizar a biblioteca:** o usuário importa PDFs, informa ou corrige
metadados e organiza os títulos por categorias, tags ou coleções.

**Retomar uma leitura:** o usuário abre um livro e continua da última
página lida.

**Registrar conhecimento:** durante a leitura, seleciona um trecho, cria
um destaque e adiciona uma anotação própria.

**Pesquisar um conceito:** pesquisa uma palavra ou expressão na
biblioteca e encontra ocorrências nos documentos.

**Consultar um livro com IA:** pergunta sobre um conceito, capítulo ou
argumento e recebe uma resposta acompanhada de referências ao livro e às
páginas utilizadas.

**Consolidar aprendizados:** exporta notas e destaques para Markdown e
os organiza posteriormente no Obsidian.

**Continuar no celular:** abre um livro sincronizado no Android,
consulta o conteúdo e registra novas anotações.

------------------------------------------------------------------------

## 4. Escopo funcional por plataforma

### 4.1 Windows --- aplicação principal

A versão Windows será a experiência mais completa e o centro de
gerenciamento da biblioteca.

Responsabilidades previstas:

-   importar, organizar e gerenciar PDFs;
-   editar metadados dos livros;
-   criar coleções, categorias e tags;
-   ler PDFs;
-   controlar progresso de leitura e marcadores;
-   criar destaques e anotações;
-   pesquisar em títulos, metadados e texto extraído;
-   indexar documentos para consultas inteligentes;
-   conversar com os livros por IA;
-   selecionar e configurar provedores de IA;
-   gerenciar exportação Markdown e integração com Obsidian;
-   administrar preferências, armazenamento e cópias de segurança.

### 4.2 Android --- aplicação complementar futura

A versão Android será deliberadamente mais enxuta. Não deverá replicar
toda a administração da biblioteca Windows.

Responsabilidades previstas:

-   visualizar livros disponíveis e sincronizados;
-   baixar livros para leitura offline;
-   abrir e ler PDFs;
-   manter o progresso de leitura;
-   consultar a IA sobre livros disponíveis;
-   criar e consultar destaques e anotações;
-   sincronizar alterações quando houver conexão.

A administração avançada da biblioteca, configurações técnicas e gestão
dos provedores de IA permanecerão prioritariamente no Windows, salvo
necessidade identificada posteriormente.

------------------------------------------------------------------------

## 5. Requisitos funcionais

Os requisitos abaixo descrevem capacidades desejadas. A prioridade
indica a importância para o planejamento, não uma garantia de
implementação no primeiro lançamento.

  -----------------------------------------------------------------------
  ID                      Requisito               Prioridade
  ----------------------- ----------------------- -----------------------
  RF-001                  Importar arquivos PDF   MVP
                          do dispositivo.         

  RF-002                  Registrar título,       MVP
                          autor, editora, ano,    
                          descrição e outros      
                          metadados disponíveis.  

  RF-003                  Permitir corrigir       MVP
                          manualmente metadados.  

  RF-004                  Listar, abrir, ordenar  MVP
                          e pesquisar livros da   
                          biblioteca.             

  RF-005                  Organizar livros por    Próxima etapa
                          coleções, categorias ou 
                          tags.                   

  RF-006                  Abrir e navegar por     MVP
                          PDFs dentro do          
                          aplicativo.             

  RF-007                  Salvar automaticamente  MVP
                          a última posição de     
                          leitura.                

  RF-008                  Criar marcadores de     MVP
                          página.                 

  RF-009                  Destacar trechos e      MVP
                          associá-los à página de 
                          origem.                 

  RF-010                  Criar, editar e excluir MVP
                          anotações pessoais.     

  RF-011                  Pesquisar texto dentro  MVP
                          de um livro.            

  RF-012                  Extrair texto dos PDFs  MVP
                          para indexação, quando  
                          tecnicamente possível.  

  RF-013                  Identificar documentos  Próxima etapa
                          digitalizados que       
                          necessitem de OCR.      

  RF-014                  Pesquisar conteúdo em   Próxima etapa
                          vários livros.          

  RF-015                  Fazer perguntas sobre o Próxima etapa
                          conteúdo dos livros.    

  RF-016                  Apresentar respostas da Próxima etapa
                          IA com referências ao   
                          documento e às páginas. 

  RF-017                  Permitir selecionar um  Próxima etapa
                          provedor de IA local ou 
                          remoto.                 

  RF-018                  Configurar modelo,      Próxima etapa
                          endpoint e credenciais  
                          de provedores           
                          compatíveis.            

  RF-019                  Exportar destaques e    Próxima etapa
                          anotações para arquivos 
                          Markdown.               

  RF-020                  Preservar links e       Próxima etapa
                          metadados que permitam  
                          relacionar notas a      
                          livros e páginas.       

  RF-021                  Permitir definir um     Próxima etapa
                          diretório de exportação 
                          compatível com um vault 
                          do Obsidian.            

  RF-022                  Sincronizar livros e    Futuro
                          dados selecionados com  
                          Android.                

  RF-023                  Permitir leitura,       Futuro
                          consulta e anotações no 
                          Android.                

  RF-024                  Detectar e resolver     Futuro
                          conflitos de            
                          sincronização sem perda 
                          silenciosa de dados.    

  RF-025                  Criar e restaurar       Próxima etapa
                          cópias de segurança dos 
                          dados da biblioteca.    
  -----------------------------------------------------------------------

### Observações funcionais

-   O sistema deverá manter a origem de cada destaque, anotação e
    resposta da IA.
-   Uma referência de página deve representar a página do PDF, e não
    apenas uma posição visual estimada.
-   PDFs protegidos, danificados, sem camada de texto ou com restrições
    de extração devem gerar mensagens claras.
-   O sistema não deve afirmar que consultou o conteúdo integral quando
    apenas parte dele foi extraída ou indexada.
-   A exclusão de um registro da biblioteca deverá ter comportamento
    claramente definido em relação ao arquivo físico. O padrão
    recomendado é oferecer opções distintas: remover apenas da
    biblioteca ou excluir também o arquivo.

------------------------------------------------------------------------

## 6. Requisitos não funcionais

  -----------------------------------------------------------------------
  ID                      Requisito               Critério ou orientação
  ----------------------- ----------------------- -----------------------
  RNF-001                 Uso offline             Biblioteca, leitura e
                                                  anotações locais devem
                                                  funcionar sem internet.

  RNF-002                 Privacidade             PDFs e anotações não
                                                  devem ser enviados a
                                                  serviços externos sem
                                                  ação ou configuração
                                                  explícita do usuário.

  RNF-003                 Segurança de            Chaves de API não devem
                          credenciais             ser armazenadas em
                                                  texto puro.

  RNF-004                 Integridade             Operações no banco
                                                  devem evitar registros
                                                  inconsistentes e perda
                                                  de dados.

  RNF-005                 Desempenho              A interface deve
                                                  permanecer responsiva
                                                  durante importação e
                                                  indexação.

  RNF-006                 Processamento em        Tarefas demoradas devem
                          segundo plano           permitir indicação de
                                                  progresso e
                                                  cancelamento quando
                                                  viável.

  RNF-007                 Manutenibilidade        Código organizado por
                                                  responsabilidades, com
                                                  baixo acoplamento.

  RNF-008                 Testabilidade           Regras de negócio devem
                                                  poder ser testadas sem
                                                  depender da interface.

  RNF-009                 Portabilidade dos dados Anotações e exportações
                                                  devem utilizar formatos
                                                  abertos, especialmente
                                                  Markdown.

  RNF-010                 Evolução                O núcleo de domínio e
                          multiplataforma         aplicação deve permitir
                                                  reutilização no
                                                  Android.

  RNF-011                 Acessibilidade e        Interface com navegação
                          usabilidade             clara, contraste
                                                  adequado e atalhos
                                                  úteis.

  RNF-012                 Recuperação             Deve existir estratégia
                                                  de backup e
                                                  restauração.

  RNF-013                 Transparência da IA     Respostas devem indicar
                                                  fontes recuperadas e
                                                  limitações relevantes.

  RNF-014                 Observabilidade         Erros de importação,
                                                  indexação,
                                                  sincronização e
                                                  integração devem ser
                                                  registrados sem expor
                                                  segredos.
  -----------------------------------------------------------------------

Os critérios quantitativos de desempenho, como tempo máximo para abrir
um livro ou pesquisar uma coleção, deverão ser definidos após testes com
uma amostra representativa de PDFs e com o hardware-alvo.

------------------------------------------------------------------------

## 7. Arquitetura proposta

### 7.1 Diretrizes

A arquitetura deverá seguir princípios de separação de
responsabilidades, dependências direcionadas para o núcleo e isolamento
de infraestrutura.

A proposta utiliza uma organização inspirada em Clean Architecture, sem
exigir abstrações desnecessárias. O objetivo é manter regras de negócio
independentes da interface, do banco de dados, do leitor de PDF e dos
fornecedores de IA.

### 7.2 Visão em camadas

1.  **Apresentação:** telas, navegação, comandos e estado visual.
2.  **Aplicação:** casos de uso, orquestração e validações de fluxo.
3.  **Domínio:** entidades, regras e conceitos centrais.
4.  **Infraestrutura:** SQLite, sistema de arquivos, PDF, indexação, IA
    e integrações externas.

A camada de domínio não deve depender de WPF, MAUI, SQLite, PDF.js,
Ollama ou APIs comerciais.

### 7.3 Projetos sugeridos para a solução .NET

Uma organização inicial possível:

``` text
BibliotecaDigital/
├── src/
│   ├── BibliotecaDigital.Domain/
│   ├── BibliotecaDigital.Application/
│   ├── BibliotecaDigital.Infrastructure/
│   ├── BibliotecaDigital.Contracts/
│   ├── BibliotecaDigital.Desktop/
│   └── BibliotecaDigital.Mobile/          # etapa futura
├── tests/
│   ├── BibliotecaDigital.Domain.Tests/
│   ├── BibliotecaDigital.Application.Tests/
│   └── BibliotecaDigital.Infrastructure.Tests/
├── docs/
└── README.md
```

Responsabilidades:

-   **Domain:** entidades, objetos de valor e regras de negócio.
-   **Application:** casos de uso e interfaces para serviços externos.
-   **Infrastructure:** implementações de persistência, arquivos, PDF,
    IA, busca e integração.
-   **Contracts:** contratos de comunicação compartilhados quando
    necessários, especialmente para sincronização futura.
-   **Desktop:** interface Windows em WPF.
-   **Mobile:** interface Android em .NET MAUI, desenvolvida
    posteriormente.

A estrutura poderá ser ajustada quando os primeiros casos de uso forem
detalhados. Não é necessário criar projetos vazios para todos os módulos
desde o primeiro dia.

### 7.4 Módulos de negócio

**Biblioteca e catálogo** - cadastro de livros; - metadados; - coleções
e tags; - localização dos arquivos; - estado de disponibilidade.

**Leitura** - abertura e navegação de PDFs; - progresso; - marcadores; -
seleção de texto; - destaques.

**Anotações** - notas vinculadas a livros; - notas vinculadas a páginas
e trechos; - edição e histórico, se necessário; - exportação.

**Extração e indexação** - extração de texto; - preservação da relação
entre texto e página; - divisão em fragmentos; - atualização e
reindexação; - identificação de PDFs que exijam OCR.

**Consulta inteligente** - recuperação de trechos relevantes; - montagem
do contexto; - chamada ao modelo; - resposta com fontes; - registro do
histórico de consultas, se habilitado.

**Provedores de IA** - adaptador para modelos locais; - adaptadores para
APIs remotas; - seleção e configuração de modelos; - tratamento de
indisponibilidade, limites e erros.

**Integração com Obsidian** - exportação Markdown; - organização de
pastas; - propriedades YAML; - links internos; - referências ao livro,
página e trecho.

**Sincronização futura** - identidade dos registros; - transferência de
arquivos e metadados; - sincronização incremental; - controle de versões
e conflitos; - autenticação e segurança de transporte.

------------------------------------------------------------------------

## 8. Stack tecnológica proposta

  -----------------------------------------------------------------------
  Área                    Tecnologia proposta     Justificativa
  ----------------------- ----------------------- -----------------------
  Linguagem               C#                      Linguagem principal
                                                  compartilhada.

  Plataforma              .NET 10 LTS             Base moderna com
                                                  suporte de longo prazo.

  Desktop                 WPF                     Aplicação Windows
                                                  madura e adequada ao
                                                  primeiro produto.

  Android                 .NET MAUI               Interface mobile futura
                                                  com C#.

  Arquitetura             Clean Architecture,     Separação de regras e
                          aplicada                infraestrutura.
                          pragmaticamente         

  Banco local             SQLite                  Simples, embarcado e
                                                  adequado ao uso
                                                  individual.

  Acesso a dados          Entity Framework Core,  Mapeamento e migrações;
                          se justificar           SQL direto pode ser
                                                  usado onde for melhor.

  Leitor PDF Windows      PDF.js incorporado via  Leitor integrado com
                          WebView2                recursos de navegação e
                                                  seleção.

  Leitor PDF Android      Componente compatível   A implementação e a
                          com MAUI/Android a ser  experiência precisam
                          avaliado                ser validadas em
                                                  dispositivo real.

  Busca textual           SQLite FTS5, sujeito à  Pesquisa textual
                          validação de integração eficiente no conteúdo
                                                  indexado.

  IA local                Ollama como primeira    Execução de modelos
                          integração a avaliar    locais por serviço
                                                  local.

  IA remota               Adaptadores para APIs   Acesso a modelos
                          de provedores           hospedados.

  RAG                     Pipeline próprio com    Controle sobre
                          interfaces desacopladas extração, fragmentação,
                                                  recuperação e fontes.

  Embeddings              Modelo local ou serviço Independência entre
                          remoto configurável     embeddings e modelo de
                                                  linguagem.

  Exportação              Markdown e YAML         Portabilidade e
                                                  compatibilidade com
                                                  Obsidian.

  Sincronização futura    ASP.NET Core Web API    Serviço de comunicação
                                                  entre dispositivos, se
                                                  necessário.

  Versionamento           Git e GitHub            Histórico e
                                                  colaboração.

  Testes                  xUnit                   Testes automatizados de
                                                  domínio e aplicação.
  -----------------------------------------------------------------------

**Nota sobre versões:** a versão exata do SDK, dos pacotes e das
bibliotecas deverá ser confirmada no início da implementação,
considerando compatibilidade, suporte vigente e requisitos do ambiente.
A escolha do .NET 10 LTS é uma direção inicial, não substitui essa
verificação.

### 8.1 Observações sobre WPF e MAUI

WPF e .NET MAUI não compartilham a mesma interface. O compartilhamento
ocorrerá principalmente no domínio, nos casos de uso, nos serviços e nos
contratos.

A interface mobile deverá ser desenhada para o uso em telas menores. Não
se deve tentar reproduzir a experiência desktop em formato reduzido.

------------------------------------------------------------------------

## 9. Inteligência artificial híbrida e RAG

### 9.1 Princípio

O sistema deverá suportar modelos locais e modelos acessados por API. O
restante da aplicação não deverá depender diretamente de um fornecedor.

Uma interface interna de abstração poderá definir operações como geração
de resposta e geração de embeddings. Adaptadores específicos
implementarão a comunicação com cada provedor.

### 9.2 Fluxo RAG proposto

1.  O usuário importa um PDF.
2.  O sistema extrai texto e identifica as páginas de origem.
3.  O conteúdo é dividido em fragmentos (*chunks*), preservando livro,
    página e posição.
4.  O sistema gera embeddings para os fragmentos.
5.  Os fragmentos e seus metadados são armazenados e indexados.
6.  O usuário envia uma pergunta.
7.  O mecanismo recupera fragmentos relevantes.
8.  O aplicativo envia a pergunta e o contexto recuperado ao modelo
    selecionado.
9.  A resposta é apresentada com referências às fontes utilizadas.

### 9.3 Separação de componentes

-   **Extração:** obtém o texto do documento.
-   **Fragmentação:** divide o texto em unidades adequadas à
    recuperação.
-   **Embeddings:** representa semanticamente os fragmentos.
-   **Recuperação:** encontra conteúdo relevante para a pergunta.
-   **Modelo de linguagem:** redige a resposta com base no contexto
    fornecido.
-   **Apresentação de fontes:** mostra livro, página e trecho de origem.

Embeddings e modelos de linguagem devem ser componentes independentes.
Por exemplo, o aplicativo poderá gerar embeddings localmente e utilizar
um modelo remoto para formular a resposta.

### 9.4 Regras de confiabilidade

-   A IA deve distinguir conteúdo encontrado nos livros de conhecimento
    externo.
-   Respostas sobre os livros devem apresentar referências verificáveis.
-   Quando não houver evidência suficiente, o sistema deverá informar
    isso em vez de inventar uma resposta.
-   O usuário deve poder abrir a página ou o trecho citado.
-   A aplicação deve informar quando um PDF não pôde ser completamente
    extraído.
-   O envio de conteúdo a um provedor remoto deve ser transparente e
    configurável.
-   Chaves de API devem ser protegidas pelo mecanismo seguro apropriado
    ao sistema operacional.

### 9.5 Limitações e custos

Modelos locais reduzem a necessidade de enviar documentos a terceiros,
mas dependem de memória, processador, eventualmente GPU e espaço em
disco. Modelos remotos podem oferecer maior capacidade, mas dependem de
internet, políticas do fornecedor e custos por uso.

O projeto não deve presumir que qualquer modelo local terá desempenho
satisfatório em qualquer computador ou celular. A seleção deverá ser
testada com os dispositivos e documentos reais.

------------------------------------------------------------------------

## 10. Modelo inicial de dados

O modelo definitivo será desenvolvido após detalhamento dos casos de
uso. Como ponto de partida, são previstas as seguintes entidades:

  -----------------------------------------------------------------------
  Entidade                            Finalidade
  ----------------------------------- -----------------------------------
  Book                                Dados bibliográficos e
                                      identificação do livro.

  BookFile                            Caminho, formato, tamanho e hash do
                                      arquivo.

  Collection                          Agrupamento personalizado de
                                      livros.

  Tag                                 Classificação flexível.

  BookTag                             Associação entre livros e tags.

  ReadingProgress                     Página e posição de leitura.

  Bookmark                            Marcadores de páginas.

  Highlight                           Trechos destacados e suas
                                      referências.

  Note                                Anotações do usuário.

  DocumentPage                        Texto extraído e metadados por
                                      página, quando necessário.

  TextChunk                           Fragmento indexado e sua origem.

  EmbeddingRecord                     Referência ao vetor e ao modelo
                                      utilizado.

  AIProviderConfig                    Configuração não secreta do
                                      provedor.

  QueryHistory                        Histórico de consultas, se
                                      habilitado.

  ExportRecord                        Controle de exportações e arquivos
                                      gerados.
  -----------------------------------------------------------------------

### Regras de modelagem

-   Cada livro deverá possuir identificador estável, independente do
    nome do arquivo.
-   O arquivo deverá ter hash para detectar substituições ou duplicatas.
-   Destaques e anotações deverão manter referências à página e, quando
    possível, à posição no documento.
-   O sistema deverá distinguir página física do PDF e numeração
    impressa no livro, quando esta puder ser identificada.
-   O modelo deverá permitir reindexação quando mudar o extrator, o
    algoritmo de fragmentação ou o modelo de embeddings.
-   Vetores não devem ser tratados como fonte original do conteúdo; o
    texto e os metadados de origem devem permanecer recuperáveis.

------------------------------------------------------------------------

## 11. Integração futura com Obsidian

### 11.1 Filosofia

O Obsidian será um destino de integração e organização do conhecimento,
não uma dependência do aplicativo.

A biblioteca continuará funcionando mesmo que o usuário não tenha o
Obsidian instalado.

### 11.2 Formato de exportação

As anotações poderão ser exportadas como arquivos Markdown, contendo:

-   título da nota;
-   livro de origem;
-   autor, quando disponível;
-   página;
-   trecho destacado;
-   comentário pessoal;
-   data de criação e atualização;
-   tags;
-   links internos para outras notas, quando configurados.

Exemplo ilustrativo:

``` markdown
---
type: reading-note
book_id: "identificador-do-livro"
title: "Nome do livro"
page: 42
tags:
  - leitura
  - arquitetura
---

# Minha anotação

Trecho destacado do livro...

## Reflexão

Meu comentário pessoal...

## Fonte

Livro: Nome do livro  
Página: 42
```

### 11.3 Evolução da integração

**Primeira etapa:** exportação manual para uma pasta escolhida pelo
usuário.

**Etapa posterior:** exportação incremental, atualização controlada de
notas e detecção de alterações externas.

**Etapa avançada:** links entre conceitos, notas relacionadas e
integração mais profunda com a organização do vault.

É necessário definir como lidar com edições feitas diretamente no
Obsidian para evitar sobrescrever alterações do usuário. A sincronização
bidirecional não deve ser presumida na primeira implementação.

------------------------------------------------------------------------

## 12. Sincronização entre Windows e Android

A sincronização será planejada como etapa futura e não é requisito para
o funcionamento do primeiro MVP.

### 12.1 Dados candidatos à sincronização

-   metadados dos livros;
-   PDFs selecionados pelo usuário;
-   progresso de leitura;
-   marcadores;
-   destaques;
-   anotações;
-   preferências relevantes.

A sincronização de índices vetoriais e históricos extensos de IA deverá
ser avaliada separadamente, pois pode aumentar o custo de armazenamento
e transferência.

### 12.2 Princípios

-   O usuário escolhe quais livros ficam disponíveis no celular.
-   Livros baixados podem ser lidos offline.
-   Alterações locais são mantidas até a próxima sincronização.
-   O sistema identifica conflitos e não descarta alterações
    silenciosamente.
-   A sincronização utiliza identificadores estáveis e controle de
    versão.
-   O serviço remoto, se adotado, deve autenticar dispositivos e
    proteger dados em trânsito e em repouso.

### 12.3 Decisão ainda pendente

A arquitetura final de sincronização depende de uma escolha futura entre
serviço próprio, armazenamento em nuvem ou integração com uma solução
existente. Essa decisão deverá considerar custo, privacidade,
complexidade operacional e facilidade de manutenção.

------------------------------------------------------------------------

## 13. Segurança, privacidade e propriedade dos dados

Como a biblioteca poderá conter livros, documentos e anotações pessoais,
privacidade deve ser considerada desde o início.

Requisitos e diretrizes:

1.  Armazenar os arquivos localmente por padrão.
2.  Não enviar PDFs ou trechos a serviços externos sem configuração e
    informação claras.
3.  Proteger credenciais e chaves de API usando armazenamento seguro do
    sistema operacional.
4.  Evitar incluir conteúdo de livros, chaves ou dados sensíveis em
    logs.
5.  Permitir exportar os dados do usuário em formatos abertos.
6.  Documentar o que é enviado a cada provedor de IA.
7.  Oferecer mecanismo de backup e restauração.
8.  Considerar criptografia para backups e sincronização.
9.  Respeitar direitos autorais e termos de uso dos livros e dos
    provedores utilizados.

A integração com serviços de IA deve enviar apenas o contexto necessário
à consulta, sempre que tecnicamente possível.

------------------------------------------------------------------------

## 14. Estratégia de testes e qualidade

### Testes de unidade

-   regras de cadastro e organização de livros;
-   validações de metadados;
-   progresso de leitura;
-   criação e edição de destaques e notas;
-   regras de exportação;
-   seleção de provedor de IA.

### Testes de integração

-   persistência SQLite;
-   importação e identificação de PDFs;
-   extração de texto e referências de páginas;
-   indexação e recuperação de fragmentos;
-   comunicação com provedores de IA;
-   geração de Markdown.

### Testes de interface

-   navegação da biblioteca;
-   abertura de PDFs;
-   seleção e destaque de texto;
-   comportamento em diferentes tamanhos de janela;
-   fluxos de erro e cancelamento.

### Testes com documentos reais

A validação deverá utilizar PDFs variados:

-   PDFs digitais com texto selecionável;
-   PDFs digitalizados;
-   livros com sumário;
-   documentos com muitas páginas;
-   arquivos grandes;
-   PDFs com páginas rotacionadas ou layouts complexos;
-   arquivos protegidos ou danificados.

### Testes de aceitação

Cada funcionalidade deverá possuir critérios observáveis de conclusão,
definidos antes de ser considerada pronta.

------------------------------------------------------------------------

## 15. Roadmap proposto

### Fase 0 --- Descoberta e especificação

-   validar objetivos e escopo;
-   identificar perfil dos PDFs;
-   definir requisitos do MVP;
-   detalhar casos de uso;
-   validar riscos e decisões técnicas;
-   elaborar protótipo das principais telas.

**Entrega:** especificação funcional e técnica revisada.

### Fase 1 --- Fundação técnica

-   criar solução .NET;
-   configurar projetos e dependências;
-   definir entidades iniciais;
-   configurar SQLite e migrações;
-   estabelecer testes automatizados;
-   implementar tratamento de erros e logs.

**Entrega:** aplicação inicial executável e persistência básica.

### Fase 2 --- Biblioteca e leitor Windows

-   importar PDFs;
-   cadastrar metadados;
-   listar e pesquisar livros;
-   abrir PDFs;
-   salvar progresso;
-   criar marcadores.

**Entrega:** primeira versão utilizável para organizar e ler livros.

### Fase 3 --- Destaques e anotações

-   selecionar trechos;
-   registrar destaques;
-   associar notas a páginas e trechos;
-   editar e excluir anotações;
-   implementar busca textual inicial.

**Entrega:** fluxo completo de leitura e registro de conhecimento.

### Fase 4 --- Consulta inteligente

-   extrair texto;
-   indexar páginas e fragmentos;
-   implementar recuperação;
-   integrar primeiro provedor de IA;
-   adicionar segundo tipo de provedor, local ou remoto;
-   apresentar referências verificáveis.

**Entrega:** consulta inteligente funcional com arquitetura híbrida
demonstrada.

### Fase 5 --- Obsidian

-   exportar Markdown;
-   definir estrutura de pastas;
-   gerar metadados e links;
-   testar exportações repetidas;
-   documentar limites da integração.

**Entrega:** exportação confiável para um vault.

### Fase 6 --- Android

-   criar interface MAUI;
-   implementar biblioteca sincronizada;
-   leitor mobile;
-   consulta;
-   destaques e anotações;
-   funcionamento offline para conteúdo baixado.

**Entrega:** aplicativo Android complementar.

### Fase 7 --- Sincronização e amadurecimento

-   escolher infraestrutura;
-   implementar autenticação;
-   sincronizar dados e arquivos;
-   tratar conflitos;
-   implementar backup e restauração;
-   reforçar segurança e monitoramento.

**Entrega:** ecossistema Windows + Android sincronizado.

As fases são uma sequência de planejamento, não uma estimativa de prazo.
A duração deverá ser estimada após a definição detalhada do escopo e a
validação técnica.

------------------------------------------------------------------------

## 16. Definição proposta do MVP

O MVP deverá comprovar que a biblioteca resolve o problema central sem
antecipar toda a complexidade do produto final.

### Incluído no MVP

-   aplicação Windows em C#/.NET;
-   interface WPF;
-   importação e catálogo de PDFs;
-   metadados básicos;
-   leitor integrado;
-   salvamento do progresso;
-   marcadores;
-   destaques e anotações;
-   busca textual em documentos com texto extraível;
-   persistência local em SQLite;
-   testes das regras principais.

### Fora do MVP

-   aplicativo Android;
-   sincronização entre dispositivos;
-   RAG completo;
-   múltiplos provedores de IA;
-   OCR avançado;
-   integração bidirecional com Obsidian;
-   colaboração ou compartilhamento;
-   serviço de nuvem próprio.

A arquitetura deve prever a evolução, mas o MVP não deve implementar
antecipadamente todos esses componentes.

### Critérios de sucesso do MVP

O MVP será considerado bem-sucedido quando o usuário conseguir:

1.  Importar um PDF e encontrá-lo na biblioteca.
2.  Abrir e ler o documento sem depender de um leitor externo.
3.  Fechar e reabrir o aplicativo, mantendo o livro e o progresso.
4.  Criar marcadores, destaques e anotações associados às páginas
    corretas.
5.  Pesquisar texto em documentos compatíveis.
6.  Fechar e reabrir a aplicação sem perder os dados registrados.
7.  Realizar backup e restaurar a biblioteca, caso esse recurso seja
    incluído no corte final do MVP.

------------------------------------------------------------------------

## 17. Riscos e pontos de atenção

  ------------------------------------------------------------------------
  Risco                   Impacto                 Mitigação proposta
  ----------------------- ----------------------- ------------------------
  PDFs digitalizados sem  Busca e RAG não         Identificar esses
  texto                   funcionam sem OCR.      arquivos e planejar OCR
                                                  como módulo separado.

  Seleção de texto no     Pode ser difícil        Fazer prova de conceito
  leitor                  preservar coordenadas e com PDF.js e WebView2.
                          página.                 

  Referências incorretas  Usuário pode confiar em Preservar metadados de
  da IA                   resposta sem fonte      página e validar
                          válida.                 citações.

  Consumo de recursos da  Modelos podem ser       Permitir escolha de
  IA local                lentos ou inviáveis em  modelos e testar
                          alguns dispositivos.    hardware-alvo.

  Custos de APIs          Uso frequente pode      Exibir provedor
                          gerar despesas.         utilizado e permitir
                                                  limites/configurações.

  Mudanças nos provedores APIs e modelos podem    Adaptadores isolados e
                          mudar.                  testes de contrato.

  Complexidade da         Conflitos podem causar  Adiar implementação e
  sincronização           perda de dados.         projetar
                                                  IDs/versionamento desde
                                                  cedo.

  Integração com Obsidian Alterações externas     Começar com exportação
                          podem conflitar com     controlada e documentar
                          exportações.            propriedade dos
                                                  arquivos.

  Escopo excessivo        Atraso e dificuldade de Proteger o MVP e exigir
                          concluir.               justificativa para novas
                                                  funcionalidades.

  Bibliotecas de          Licenças ou             Avaliar manutenção,
  terceiros               compatibilidade podem   licença, segurança e
                          limitar uso.            compatibilidade antes de
                                                  adotar.
  ------------------------------------------------------------------------

------------------------------------------------------------------------

## 18. Decisões já tomadas

As decisões abaixo representam o direcionamento acordado até o momento:

1.  O produto será uma biblioteca digital pessoal de PDFs.
2.  O Windows será a plataforma principal.
3.  O Android será uma aplicação complementar e mais enxuta, focada em
    leitura, consulta e anotações.
4.  A linguagem principal será C#.
5.  A plataforma de desenvolvimento será .NET.
6.  WPF é a opção inicial para a interface Windows.
7.  .NET MAUI é a opção inicial para Android.
8.  O núcleo de negócio deverá ser compartilhado entre plataformas
    sempre que possível.
9.  O armazenamento local será priorizado.
10. A inteligência artificial deverá ter arquitetura híbrida, suportando
    modelos locais e provedores via API.
11. A consulta inteligente deverá utilizar RAG e apresentar referências
    aos livros e páginas.
12. O Obsidian será um destino de integração, não uma dependência.
13. Markdown será o formato principal de intercâmbio de anotações.
14. A sincronização entre dispositivos será planejada para uma fase
    posterior.
15. O projeto deverá priorizar independência de fornecedores,
    portabilidade de dados e manutenibilidade.

------------------------------------------------------------------------

## 19. Decisões ainda pendentes

Antes da implementação, será necessário responder às seguintes questões:

-   Qual será o nome definitivo do aplicativo?
-   Qual versão do Windows será suportada?
-   Qual volume de livros e tamanho máximo de PDF devemos considerar?
-   Os PDFs serão copiados para uma pasta gerenciada pelo aplicativo ou
    poderão permanecer em seus diretórios originais?
-   Qual será a política de duplicatas e substituição de arquivos?
-   Quais metadados serão preenchidos automaticamente?
-   Qual biblioteca ou mecanismo será usado para extração de texto?
-   Qual será a estratégia de OCR?
-   Qual mecanismo de armazenamento vetorial será adotado?
-   Quais provedores e modelos de IA serão suportados inicialmente?
-   O aplicativo permitirá consulta global entre todos os livros ou
    exigirá selecionar um livro/coleção?
-   Como serão tratados histórico de conversas e privacidade?
-   Qual será o formato exato de exportação para Obsidian?
-   A sincronização futura utilizará servidor próprio ou serviço de
    terceiros?
-   Qual será a estratégia de autenticação e backup?

Essas perguntas não precisam ser respondidas todas antes de qualquer
protótipo. Devem ser priorizadas conforme o risco e a fase do projeto.

------------------------------------------------------------------------

## 20. Próximas atividades recomendadas

1.  Revisar este documento e corrigir qualquer requisito que não
    represente a intenção do produto.
2.  Definir os requisitos obrigatórios do MVP.
3.  Criar casos de uso e fluxos de navegação.
4.  Elaborar um protótipo das telas principais do Windows.
5.  Fazer uma prova de conceito do leitor PDF, especialmente seleção de
    texto e obtenção de página.
6.  Fazer uma prova de conceito de extração de texto e persistência das
    referências de página.
7.  Definir o modelo inicial de dados.
8.  Criar a solução .NET e iniciar a implementação somente após validar
    os riscos técnicos mais importantes.

------------------------------------------------------------------------

## 21. Princípios orientadores do projeto

-   **Utilidade antes de quantidade:** funcionalidades devem resolver
    problemas reais de leitura e organização.
-   **Independência:** o sistema não deve depender do Obsidian ou de um
    fornecedor de IA.
-   **Dados do usuário em primeiro lugar:** priorizar armazenamento
    local, exportação e backup.
-   **Fontes verificáveis:** respostas da IA devem apontar para o
    conteúdo que as fundamenta.
-   **Evolução gradual:** preparar a arquitetura para o futuro sem
    implementar tudo no MVP.
-   **Simplicidade consciente:** evitar abstrações e infraestrutura que
    não tragam benefício proporcional.
-   **Qualidade acima de pressa:** validar bibliotecas, licenças,
    desempenho e experiência antes de consolidar decisões.

------------------------------------------------------------------------

**Nota final:** este documento é uma proposta inicial de concepção e
planejamento, não uma especificação técnica definitiva. As escolhas de
bibliotecas, componentes de PDF, indexação vetorial, OCR e sincronização
deverão ser confirmadas por provas de conceito e avaliação de custo,
desempenho, licença e manutenção.
