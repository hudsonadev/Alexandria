using Alexandria.Domain;

namespace Alexandria.Application.Erros;

/// <summary>
/// Catalogo unico dos codigos de erro estaveis da Application (ARCHITECTURE 1.2 e 4.5). Cada codigo e um
/// <see cref="CodigoErro"/> (texto snake_case que nao muda: aparece em teste, log e na decisao da UI), agrupado por assunto.
/// Cada um tem uma mensagem padrao tecnica e SEM caminho nem conteudo de livro; o texto final para a pessoa e da UI (Orochi).
/// Um teste de reflexao garante que todo codigo declarado esta no catalogo, e unico e tem mensagem.
/// </summary>
public static class CodigosDeErro
{
    /// <summary>Copia, validacao da origem e arquivos gerenciados (<c>IArmazenamentoArquivos</c>).</summary>
    public static class Armazenamento
    {
        public static readonly CodigoErro OrigemInvalida = new("origem_invalida");
        public static readonly CodigoErro OrigemInexistente = new("origem_inexistente");
        public static readonly CodigoErro OrigemSemPermissao = new("origem_sem_permissao");
        public static readonly CodigoErro OrigemEmUso = new("origem_em_uso");
        public static readonly CodigoErro EspacoInsuficiente = new("espaco_insuficiente");
        public static readonly CodigoErro CaminhoInvalido = new("caminho_invalido");
        public static readonly CodigoErro PontoDeReanalise = new("ponto_de_reanalise");
        public static readonly CodigoErro ArquivoAusente = new("arquivo_ausente");
        public static readonly CodigoErro DestinoJaExiste = new("destino_ja_existe");
        public static readonly CodigoErro StagingInexistente = new("staging_inexistente");
        public static readonly CodigoErro LixeiraIndisponivel = new("lixeira_indisponivel");
        public static readonly CodigoErro FalhaDeEscrita = new("falha_de_arquivo");
    }

    /// <summary>Falhas do proprio extrator de PDF (nao do conteudo do PDF).</summary>
    public static class Extracao
    {
        /// <summary>O executavel nao existe, nao iniciou ou nao pode ser isolado num Job Object.</summary>
        public static readonly CodigoErro ExtratorIndisponivel = new("extrator_indisponivel");

        /// <summary>O processo terminou sem entregar o resultado (queda nativa, limite de memoria, morto de fora).</summary>
        public static readonly CodigoErro ExtratorCaiu = new("extrator_caiu");

        /// <summary>Sem resposta dentro do prazo; o processo foi morto.</summary>
        public static readonly CodigoErro ExtratorTempoEsgotado = new("extrator_tempo_esgotado");

        /// <summary>Saida fora do protocolo: JSON invalido, linha grande demais, versao ou ordem inesperadas.</summary>
        public static readonly CodigoErro ExtratorRespostaInvalida = new("extrator_resposta_invalida");

        /// <summary>O extrator recusou a entrada do cliente (comando, versao ou JSON): defeito do cliente, nao do usuario.</summary>
        public static readonly CodigoErro ExtratorRecusouEntrada = new("extrator_recusou_entrada");

        /// <summary>O extrator nao conseguiu ler o arquivo (caminho invalido, inexistente, sem permissao, em uso).</summary>
        public static readonly CodigoErro PdfInacessivel = new("pdf_inacessivel");

        /// <summary>O extrator relatou erro interno (excecao nao prevista).</summary>
        public static readonly CodigoErro ExtratorErroInterno = new("extrator_erro_interno");

        /// <summary>O PDF passa do limite de paginas da extracao (E5-1): a extracao nao comecou.</summary>
        public static readonly CodigoErro LimiteDePaginasExcedido = new("extracao_limite_de_paginas");
    }

    /// <summary>PDFs recusados na importacao (ARCHITECTURE 4.5): o livro nao entra e nada sobra em disco nem no banco.</summary>
    public static class Importacao
    {
        /// <summary>A origem nao termina em .pdf.</summary>
        public static readonly CodigoErro ExtensaoInvalida = new("extensao_invalida");

        /// <summary>Arquivo de zero byte.</summary>
        public static readonly CodigoErro ArquivoVazio = new("arquivo_vazio");

        /// <summary>Falta a assinatura <c>%PDF-</c> nos primeiros 1.024 bytes.</summary>
        public static readonly CodigoErro NaoEPdf = new("nao_e_pdf");

        /// <summary>O PDF exige senha para abrir (DEC-021, Q-04): recusado.</summary>
        public static readonly CodigoErro PdfProtegidoPorSenha = new("pdf_protegido_por_senha");

        /// <summary>Tem a assinatura, mas o PDFium nao abriu (truncado, sem trailer, corrompido) ou nao achou paginas.</summary>
        public static readonly CodigoErro PdfDanificado = new("pdf_danificado");

        /// <summary>O extrator classificou o PDF como erro inesperado.</summary>
        public static readonly CodigoErro PdfNaoInspecionavel = new("pdf_nao_inspecionavel");
    }

    /// <summary>Falhas esperadas do banco de dados (disco cheio, bloqueado, E/S). Defeitos continuam sendo excecoes.</summary>
    public static class Persistencia
    {
        /// <summary>O banco recusou a gravacao; nada foi gravado.</summary>
        public static readonly CodigoErro FalhaAoGravar = new("falha_ao_gravar");

        /// <summary>O banco recusou a leitura (listar, buscar, contar); nada foi alterado.</summary>
        public static readonly CodigoErro FalhaAoLer = new("falha_ao_ler");
    }

    /// <summary>Remocao de livro (RF-026, E2-6a).</summary>
    public static class Remocao
    {
        /// <summary>O banco recusou a remocao; o livro e o PDF ficaram como estavam.</summary>
        public static readonly CodigoErro FalhaAoRemover = new("falha_ao_remover");

        /// <summary>
        /// Aviso (nao falha): o livro ja saiu da biblioteca, mas o PDF nao foi para a Lixeira e continua na pasta.
        /// Vem em <c>RelatorioRemocao.AvisoDoPdf</c>, com a causa em <c>CausaDoAviso</c>.
        /// </summary>
        public static readonly CodigoErro PdfNaoFoiParaALixeira = new("pdf_nao_foi_para_a_lixeira");
    }

    /// <summary>Importacao em lote (E2-4): fila, pastas e decisao de duplicata. A falha de um item nunca aborta o lote.</summary>
    public static class Lote
    {
        /// <summary>Ja existe um lote em andamento; o novo foi recusado e nada foi feito.</summary>
        public static readonly CodigoErro LoteEmAndamento = new("lote_em_andamento");

        /// <summary>A pasta existe mas a lista de arquivos nao pode ser lida (permissao, E/S).</summary>
        public static readonly CodigoErro PastaIlegivel = new("pasta_ilegivel");

        /// <summary>A pergunta de duplicata falhou (excecao ou resposta invalida); o item nao entra e o lote segue.</summary>
        public static readonly CodigoErro DecisaoDeDuplicataFalhou = new("decisao_de_duplicata_falhou");

        /// <summary>Excecao nao prevista ao processar o item (defeito); o item nao entra e o lote segue.</summary>
        public static readonly CodigoErro ErroInesperado = new("erro_inesperado");
    }

    /// <summary>Edicao manual de metadados (RF-003).</summary>
    public static class Metadados
    {
        /// <summary>O titulo ficou vazio depois de limpo; o livro nao pode ficar sem titulo.</summary>
        public static readonly CodigoErro TituloVazio = new("titulo_vazio");

        public static readonly CodigoErro TituloLongoDemais = new("titulo_longo_demais");

        public static readonly CodigoErro AutorLongoDemais = new("autor_longo_demais");
    }

    /// <summary>Operacoes sobre livros ja existentes na biblioteca.</summary>
    public static class Catalogo
    {
        public static readonly CodigoErro LivroNaoEncontrado = new("livro_nao_encontrado");
    }

    /// <summary>Leitor (viewer PDF.js no WebView2, E3-1). O arquivo ausente usa <see cref="Armazenamento.ArquivoAusente"/>.</summary>
    public static class Leitor
    {
        /// <summary>O WebView2 nao iniciou, o viewer nao ficou pronto ou o leitor ja foi descartado.</summary>
        public static readonly CodigoErro ViewerIndisponivel = new("viewer_indisponivel");

        /// <summary>O viewer anunciou outra versao do protocolo host-viewer; o host aborta (ARCHITECTURE 3.1).</summary>
        public static readonly CodigoErro ViewerVersaoIncompativel = new("viewer_versao_incompativel");

        /// <summary>O viewer nao respondeu dentro do prazo.</summary>
        public static readonly CodigoErro ViewerNaoRespondeu = new("viewer_nao_respondeu");

        /// <summary>O processo do WebView2 caiu ou foi encerrado de fora.</summary>
        public static readonly CodigoErro ViewerCaiu = new("viewer_caiu");

        /// <summary>O PDF exige senha para abrir.</summary>
        public static readonly CodigoErro PdfProtegidoPorSenha = new("leitor_pdf_protegido_por_senha");

        /// <summary>O PDF esta danificado ou nao e um PDF e o viewer nao o abriu.</summary>
        public static readonly CodigoErro PdfInvalido = new("leitor_pdf_invalido");

        /// <summary>O viewer falhou ao abrir o PDF por outro motivo.</summary>
        public static readonly CodigoErro FalhaAoAbrir = new("leitor_falha_ao_abrir");

        /// <summary>Argumento fora da faixa (pagina, fracao, zoom, rotacao): defeito de quem chamou.</summary>
        public static readonly CodigoErro ComandoInvalido = new("leitor_comando_invalido");

        /// <summary>A posicao a salvar esta fora do livro (pagina maior que o total). Defeito do viewer; nada foi gravado.</summary>
        public static readonly CodigoErro PosicaoInvalida = new("leitor_posicao_invalida");

        /// <summary>O texto digitado em "ir para a pagina" nao e um numero inteiro (vazio, letras, decimal, NaN). Nada foi enviado ao viewer.</summary>
        public static readonly CodigoErro PaginaDigitadaInvalida = new("leitor_pagina_digitada_invalida");

        /// <summary>A pagina digitada e um numero, mas esta fora do livro (menor que 1 ou maior que o total). Nada foi enviado ao viewer.</summary>
        public static readonly CodigoErro PaginaForaDoLivro = new("leitor_pagina_fora_do_livro");
    }

    /// <summary>Capa do livro (1.1.0, DEC-055). Livro inexistente usa <see cref="Catalogo.LivroNaoEncontrado"/>.</summary>
    public static class Capa
    {
        /// <summary>A pagina escolhida para a capa esta fora do livro (menos de 1 ou maior que o total); a escolha nao foi alterada.</summary>
        public static readonly CodigoErro PaginaForaDoLivro = new("capa_pagina_fora_do_livro");

        /// <summary>A pagina pedida ao extrator nao existe no PDF.</summary>
        public static readonly CodigoErro PaginaInexistente = new("capa_pagina_inexistente");

        /// <summary>O PDF exige senha para abrir; nao ha imagem para a capa.</summary>
        public static readonly CodigoErro PdfProtegido = new("capa_pdf_protegido");

        /// <summary>O PDF esta danificado ou nao e um PDF; nao ha imagem para a capa.</summary>
        public static readonly CodigoErro PdfInvalido = new("capa_pdf_invalido");

        /// <summary>O arquivo do PDF esta vazio.</summary>
        public static readonly CodigoErro PdfVazio = new("capa_pdf_vazio");

        /// <summary>O PDFium abriu o PDF mas nao renderizou a pagina.</summary>
        public static readonly CodigoErro RenderFalhou = new("capa_render_falhou");

        /// <summary>A pagina e larga demais para a miniatura (limite do extrator).</summary>
        public static readonly CodigoErro LarguraExcedida = new("capa_largura_excedida");

        /// <summary>O extrator disse que gravou o bitmap, mas o arquivo falta ou nao confere com as medidas dele.</summary>
        public static readonly CodigoErro ImagemInvalida = new("capa_imagem_invalida");
    }

    /// <summary>Marcadores de pagina (RF-008, E3-3). Livro inexistente usa <see cref="Catalogo.LivroNaoEncontrado"/>.</summary>
    public static class Marcadores
    {
        /// <summary>A pagina esta fora do livro (maior que o total); o marcador nao foi alterado.</summary>
        public static readonly CodigoErro PaginaInvalida = new("marcador_pagina_invalida");
    }

    /// <summary>Destaques de trecho (RF-009, E4-2). Livro inexistente usa <see cref="Catalogo.LivroNaoEncontrado"/>.</summary>
    public static class Destaques
    {
        /// <summary>A selecao nao pode virar destaque: vazia, mais de 2 paginas, paginas nao adjacentes, retangulos ou citacao fora dos limites.</summary>
        public static readonly CodigoErro SelecaoInvalida = new("destaque_selecao_invalida");

        /// <summary>Alguma pagina da selecao esta fora do livro (maior que o total); nada foi gravado.</summary>
        public static readonly CodigoErro PaginaInvalida = new("destaque_pagina_invalida");

        /// <summary>O livro ja tem o maximo de destaques (<c>LimitesDeDestaque.PorLivro</c>); nada foi gravado.</summary>
        public static readonly CodigoErro LimiteDoLivro = new("destaque_limite_do_livro");

        /// <summary>Desfazer a exclusao (E7-5): ja existe, com o mesmo id, um destaque DIFERENTE do capturado (ou de outro livro); nada foi gravado.</summary>
        public static readonly CodigoErro JaExiste = new("destaque_ja_existe");

        /// <summary>Desfazer a exclusao (E7-5): o destaque excluido tinha uma nota (ela virou nota de pagina e nao volta a ele), entao so a exclusao vale; nada foi gravado.</summary>
        public static readonly CodigoErro DesfazerIndisponivel = new("destaque_desfazer_indisponivel");
    }

    /// <summary>Arquivo do livro diferente do importado (E7-5). Livro inexistente usa <see cref="Catalogo.LivroNaoEncontrado"/>.</summary>
    public static class Conferencia
    {
        /// <summary>A dispensa do aviso nao pode ser guardada (disco cheio, permissao, E/S em <c>avisos\</c>): o aviso volta na proxima abertura.</summary>
        public static readonly CodigoErro FalhaAoDispensar = new("arquivo_alterado_falha_ao_dispensar");
    }

    /// <summary>Notas (RF-010, E4-3). Livro inexistente usa <see cref="Catalogo.LivroNaoEncontrado"/>; selecao invalida, <see cref="Destaques.SelecaoInvalida"/>.</summary>
    public static class Notas
    {
        /// <summary>O corpo passa do limite (<c>LimitesDeNota.CaracteresDoCorpo</c>); a nota nao foi alterada.</summary>
        public static readonly CodigoErro CorpoLongoDemais = new("nota_corpo_longo_demais");

        /// <summary>O corpo tem caractere de controle (so quebra de linha e tabulacao sao aceitas); a nota nao foi alterada.</summary>
        public static readonly CodigoErro CorpoInvalido = new("nota_corpo_invalido");

        /// <summary>A pagina da nota esta fora do livro (menor que 1 ou maior que o total); nada foi gravado.</summary>
        public static readonly CodigoErro PaginaInvalida = new("nota_pagina_invalida");

        /// <summary>A nota nao existe neste livro (ja foi excluida ou o id e de outro livro); nada foi alterado.</summary>
        public static readonly CodigoErro NaoEncontrada = new("nota_nao_encontrada");

        /// <summary>O destaque a anotar nao existe neste livro; nada foi gravado.</summary>
        public static readonly CodigoErro DestaqueNaoEncontrado = new("nota_destaque_nao_encontrado");

        /// <summary>O livro ja tem o maximo de notas (<c>LimitesDeNota.PorLivro</c>); nada foi gravado.</summary>
        public static readonly CodigoErro LimiteDoLivro = new("nota_limite_do_livro");
    }

    /// <summary>Backup (RF-025, E6-1 e E6-2). Em qualquer uma destas falhas nada sobra na pasta de destino.</summary>
    public static class Backup
    {
        /// <summary>A pasta de destino nao serve: nao existe, nao e gravavel, esta dentro da biblioteca ou o sistema de arquivos nao comporta o pacote.</summary>
        public static readonly CodigoErro DestinoInvalido = new("backup_destino_invalido");

        /// <summary>Nao ha espaco livre para o pacote (verificado antes de gravar ou acusado pelo disco durante a gravacao).</summary>
        public static readonly CodigoErro SemEspaco = new("backup_sem_espaco");

        /// <summary>A copia consistente do banco falhou, ficou ocupada alem das tentativas ou nao passou nas checagens de integridade.</summary>
        public static readonly CodigoErro FalhaNoSnapshot = new("backup_falha_snapshot");

        /// <summary>Falha ao ler um PDF ou gravar o pacote (arquivo em uso, E/S, permissao).</summary>
        public static readonly CodigoErro FalhaAoEmpacotar = new("backup_falha_empacotar");

        /// <summary>
        /// A verificacao profunda recusou o pacote (E6-2): entrada ausente, sobrando, duplicada ou com tamanho/SHA-256 diferente do manifesto,
        /// manifesto invalido, nome de entrada inseguro, banco do pacote com problema de integridade. O detalhe (sem caminho absoluto) vai
        /// na mensagem do erro depois do texto padrao.
        /// </summary>
        public static readonly CodigoErro VerificacaoFalhou = new("backup_verificacao_falhou");

        /// <summary>
        /// Ja ha um backup ou uma restauracao em andamento (ou uma restauracao agendada esperando o reinicio): so uma operacao longa por vez (E6-5).
        /// Quem pediu a segunda NAO foi executado e nada mudou; a interface deve dizer o que esta em andamento.
        /// </summary>
        public static readonly CodigoErro Ocupado = new("backup_ocupado");

        /// <summary>
        /// A alteracao pedida (importar, remover, editar, ou, com restauracao agendada, qualquer gravacao) foi RECUSADA porque um backup ou uma
        /// restauracao esta em andamento (E6-5). Nada foi gravado. A mensagem do erro diz o que esta em andamento e o que fazer.
        /// </summary>
        public static readonly CodigoErro OperacaoBloqueada = new("operacao_bloqueada_pelo_backup");
    }

    /// <summary>
    /// Inspecao e preparo da restauracao (E6-3). A mensagem padrao nunca leva caminho nem nome de entrada do pacote; o detalhe (sem caminho
    /// absoluto) vai na mensagem do erro depois do texto padrao.
    /// </summary>
    public static class Restauracao
    {
        /// <summary>O arquivo escolhido nao existe, nao pode ser aberto ou lido (permissao, em uso, erro de leitura).</summary>
        public static readonly CodigoErro ArquivoInacessivel = new("restauracao_arquivo_inacessivel");

        /// <summary>O arquivo nao e um ZIP legivel (truncado, outro tipo de arquivo, diretorio central corrompido): nao e um backup do ALEXANDRIA.</summary>
        public static readonly CodigoErro NaoEBackup = new("restauracao_nao_e_backup");

        /// <summary>O arquivo tem zero bytes.</summary>
        public static readonly CodigoErro ArquivoVazio = new("restauracao_arquivo_vazio");

        /// <summary>manifesto.json ausente, ilegivel, alterado (CRC), com campos faltando ou invalidos.</summary>
        public static readonly CodigoErro ManifestoInvalido = new("restauracao_manifesto_invalido");

        /// <summary>O manifesto declara um formato de pacote que este aplicativo nao conhece.</summary>
        public static readonly CodigoErro FormatoDesconhecido = new("restauracao_formato_desconhecido");

        /// <summary>O backup foi criado por uma versao mais nova do ALEXANDRIA (esquema maior que o deste aplicativo).</summary>
        public static readonly CodigoErro BackupMaisNovo = new("restauracao_backup_mais_novo");

        /// <summary>Entradas hostis ou fora do layout: nome inseguro (path traversal, unidade, UNC, fluxo alternativo, nome reservado), duplicada, link simbolico, atributos estranhos, ZIP-bomb.</summary>
        public static readonly CodigoErro PacoteHostil = new("restauracao_pacote_hostil");

        /// <summary>O conteudo nao confere: SHA-256 ou tamanho diferente do manifesto, banco com problema de integridade ou de outro programa, PDF que o banco nao conhece, contagens falsas.</summary>
        public static readonly CodigoErro PacoteCorrompido = new("restauracao_pacote_corrompido");

        /// <summary>Nao ha espaco livre para a area de restauracao no volume dos dados (antes ou durante a extracao).</summary>
        public static readonly CodigoErro SemEspaco = new("restauracao_sem_espaco");

        /// <summary>A area de restauracao nao pode ser criada ou gravada (pasta temporaria indisponivel, sem volume comum com os dados, erro de gravacao).</summary>
        public static readonly CodigoErro FalhaNaArea = new("restauracao_falha_na_area");

        /// <summary>A migracao do banco restaurado (esquema antigo) falhou ou perdeu dados; a copia foi descartada.</summary>
        public static readonly CodigoErro MigracaoFalhou = new("restauracao_migracao_falhou");

        /// <summary>O diario da restauracao nao pode ser gravado (disco cheio, permissao, E/S): nada foi agendado e a area foi apagada.</summary>
        public static readonly CodigoErro NaoAgendada = new("restauracao_nao_agendada");

        /// <summary>Na partida, a area preparada nao confere mais com o diario (arquivo alterado, faltando ou a mais, outro volume) ou sumiu: a troca nao foi feita.</summary>
        public static readonly CodigoErro AreaAlterada = new("restauracao_area_alterada");

        /// <summary>O diario da restauracao esta ilegivel, alterado ou fora do formato: nada foi trocado.</summary>
        public static readonly CodigoErro DiarioInvalido = new("restauracao_diario_invalido");

        /// <summary>Ja existia uma copia anterior (dados.anterior) de uma tentativa que nao terminou: a restauracao nao a sobrescreve e nao foi feita.</summary>
        public static readonly CodigoErro AnteriorPendente = new("restauracao_anterior_pendente");

        /// <summary>A troca comecou mas falhou ou o banco restaurado nao passou na conferencia: a biblioteca anterior foi devolvida.</summary>
        public static readonly CodigoErro TrocaFalhou = new("restauracao_troca_falhou");

        /// <summary>A pasta de dados nao existe e nao pode ser refeita com seguranca (estado ambiguo ou falha ao devolver a copia anterior); nada foi apagado.</summary>
        public static readonly CodigoErro DadosIrrecuperaveis = new("restauracao_dados_irrecuperaveis");

        /// <summary>O estado das pastas da restauracao e ambiguo ou impossivel: nada foi trocado nem apagado.</summary>
        public static readonly CodigoErro EstadoAmbiguo = new("restauracao_estado_ambiguo");

        /// <summary>O ALEXANDRIA nao conseguiu iniciar o novo processo para concluir a restauracao (E6-5); ela continua agendada e este processo segue aberto.</summary>
        public static readonly CodigoErro ReinicioFalhou = new("restauracao_reinicio_falhou");
    }

    private static readonly IReadOnlyDictionary<CodigoErro, string> Mensagens = new Dictionary<CodigoErro, string>
    {
        [Armazenamento.OrigemInvalida] = "O caminho do arquivo de origem nao e valido.",
        [Armazenamento.OrigemInexistente] = "O arquivo de origem nao foi encontrado.",
        [Armazenamento.OrigemSemPermissao] = "Sem permissao para ler o arquivo de origem.",
        [Armazenamento.OrigemEmUso] = "O arquivo de origem esta em uso por outro programa.",
        [Armazenamento.EspacoInsuficiente] = "Nao ha espaco livre suficiente no disco.",
        [Armazenamento.CaminhoInvalido] = "O caminho do arquivo da biblioteca e invalido.",
        [Armazenamento.PontoDeReanalise] = "O caminho do arquivo passa por um atalho do sistema de arquivos e foi recusado.",
        [Armazenamento.ArquivoAusente] = "O PDF nao esta mais na pasta da biblioteca.",
        [Armazenamento.DestinoJaExiste] = "Ja existe um arquivo com esse caminho na biblioteca.",
        [Armazenamento.StagingInexistente] = "A copia temporaria do arquivo nao existe mais.",
        [Armazenamento.LixeiraIndisponivel] = "O Windows nao enviou o arquivo para a Lixeira.",
        [Armazenamento.FalhaDeEscrita] = "Nao foi possivel concluir a operacao com o arquivo.",

        [Extracao.ExtratorIndisponivel] = "O extrator de PDF nao esta disponivel.",
        [Extracao.ExtratorCaiu] = "O extrator terminou sem entregar o resultado.",
        [Extracao.ExtratorTempoEsgotado] = "O extrator nao respondeu no prazo e foi encerrado.",
        [Extracao.ExtratorRespostaInvalida] = "O extrator respondeu fora do protocolo.",
        [Extracao.ExtratorRecusouEntrada] = "O extrator recusou o comando enviado.",
        [Extracao.PdfInacessivel] = "O extrator nao conseguiu ler o arquivo PDF.",
        [Extracao.ExtratorErroInterno] = "O extrator encontrou um erro interno.",
        [Extracao.LimiteDePaginasExcedido] = "O PDF tem mais paginas que o limite da extracao.",

        [Importacao.ExtensaoInvalida] = "O arquivo nao tem a extensao .pdf.",
        [Importacao.ArquivoVazio] = "O arquivo esta vazio.",
        [Importacao.NaoEPdf] = "O arquivo nao e um PDF.",
        [Importacao.PdfProtegidoPorSenha] = "O PDF exige senha para abrir.",
        [Importacao.PdfDanificado] = "O PDF esta danificado e nao abriu.",
        [Importacao.PdfNaoInspecionavel] = "Nao foi possivel inspecionar o PDF.",

        [Metadados.TituloVazio] = "O titulo nao pode ficar vazio.",
        [Metadados.TituloLongoDemais] = "O titulo e longo demais.",
        [Metadados.AutorLongoDemais] = "O nome do autor e longo demais.",
        [Catalogo.LivroNaoEncontrado] = "O livro nao esta mais na biblioteca.",

        [Persistencia.FalhaAoGravar] = "Nao foi possivel gravar na biblioteca.",
        [Persistencia.FalhaAoLer] = "Nao foi possivel ler a biblioteca.",
        [Remocao.FalhaAoRemover] = "Nao foi possivel remover o livro da biblioteca.",
        [Remocao.PdfNaoFoiParaALixeira] = "O livro saiu da biblioteca, mas o PDF nao foi para a Lixeira e continua na pasta.",

        [Lote.LoteEmAndamento] = "Ja ha uma importacao em andamento.",
        [Lote.PastaIlegivel] = "Nao foi possivel ler a lista de arquivos da pasta.",
        [Lote.DecisaoDeDuplicataFalhou] = "Nao foi possivel perguntar o que fazer com o arquivo repetido.",
        [Lote.ErroInesperado] = "A importacao do arquivo terminou com um erro inesperado.",

        [Leitor.ViewerIndisponivel] = "O leitor de PDF nao esta disponivel.",
        [Leitor.ViewerVersaoIncompativel] = "O leitor de PDF tem uma versao incompativel com o aplicativo.",
        [Leitor.ViewerNaoRespondeu] = "O leitor de PDF nao respondeu no prazo.",
        [Leitor.ViewerCaiu] = "O leitor de PDF foi encerrado de forma inesperada.",
        [Leitor.PdfProtegidoPorSenha] = "O PDF exige senha para abrir.",
        [Leitor.PdfInvalido] = "O PDF esta danificado ou nao e um PDF valido.",
        [Leitor.FalhaAoAbrir] = "O leitor nao conseguiu abrir o PDF.",
        [Leitor.ComandoInvalido] = "O comando enviado ao leitor tem um valor invalido.",
        [Leitor.PosicaoInvalida] = "A posicao de leitura esta fora do livro e nao foi salva.",
        [Leitor.PaginaDigitadaInvalida] = "A pagina digitada nao e um numero inteiro.",
        [Leitor.PaginaForaDoLivro] = "A pagina digitada esta fora do livro.",

        [Marcadores.PaginaInvalida] = "A pagina esta fora do livro e o marcador nao foi alterado.",

        [Destaques.SelecaoInvalida] = "A selecao nao pode virar destaque.",
        [Destaques.PaginaInvalida] = "A pagina da selecao esta fora do livro e nada foi destacado.",
        [Destaques.LimiteDoLivro] = "O livro ja tem o maximo de destaques e nada foi destacado.",
        [Destaques.JaExiste] = "Ja existe outro destaque com este identificador e nada foi gravado.",
        [Destaques.DesfazerIndisponivel] = "O destaque excluido tinha uma nota e nao pode ser desfeito; a exclusao vale.",
        [Conferencia.FalhaAoDispensar] = "Nao foi possivel guardar que o aviso foi dispensado; ele volta na proxima abertura do livro.",

        [Notas.CorpoLongoDemais] = "O texto da nota e longo demais e a nota nao foi alterada.",
        [Capa.PaginaForaDoLivro] = "A pagina escolhida para a capa esta fora do livro e a escolha nao foi alterada.",
        [Capa.PaginaInexistente] = "A pagina da capa nao existe no PDF.",
        [Capa.PdfProtegido] = "O PDF exige senha para abrir e nao ha imagem para a capa.",
        [Capa.PdfInvalido] = "O PDF esta danificado e nao ha imagem para a capa.",
        [Capa.PdfVazio] = "O arquivo do PDF esta vazio e nao ha imagem para a capa.",
        [Capa.RenderFalhou] = "Nao foi possivel desenhar a pagina da capa.",
        [Capa.LarguraExcedida] = "A pagina e larga demais para a miniatura da capa.",
        [Capa.ImagemInvalida] = "O extrator entregou uma imagem de capa invalida.",

        [Notas.CorpoInvalido] = "O texto da nota tem caracteres que nao sao aceitos e a nota nao foi alterada.",
        [Notas.PaginaInvalida] = "A pagina da nota esta fora do livro e nada foi gravado.",
        [Notas.NaoEncontrada] = "A nota nao existe mais neste livro.",
        [Notas.DestaqueNaoEncontrado] = "O destaque da nota nao existe mais neste livro.",
        [Notas.LimiteDoLivro] = "O livro ja tem o maximo de notas e nada foi gravado.",

        [Backup.DestinoInvalido] = "A pasta escolhida para o backup nao pode ser usada.",
        [Backup.SemEspaco] = "Nao ha espaco livre suficiente na pasta escolhida para o backup.",
        [Backup.FalhaNoSnapshot] = "Nao foi possivel copiar o banco da biblioteca com seguranca.",
        [Backup.FalhaAoEmpacotar] = "Nao foi possivel gravar o arquivo de backup.",
        [Backup.VerificacaoFalhou] = "O arquivo de backup nao passou na verificacao e nao foi mantido.",
        [Backup.Ocupado] = "Ja ha um backup ou uma restauracao em andamento, e o novo pedido nao foi executado.",
        [Backup.OperacaoBloqueada] = "Esta alteracao foi recusada porque um backup ou uma restauracao esta em andamento, e nada foi gravado.",

        [Restauracao.ArquivoInacessivel] = "Nao foi possivel abrir o arquivo de backup para leitura.",
        [Restauracao.NaoEBackup] = "O arquivo escolhido nao e um backup do ALEXANDRIA.",
        [Restauracao.ArquivoVazio] = "O arquivo de backup esta vazio.",
        [Restauracao.ManifestoInvalido] = "O arquivo de backup nao tem um manifesto valido.",
        [Restauracao.FormatoDesconhecido] = "O arquivo de backup esta num formato que este ALEXANDRIA nao conhece.",
        [Restauracao.BackupMaisNovo] = "Este backup foi criado por uma versao mais nova do ALEXANDRIA e nao pode ser restaurado aqui.",
        [Restauracao.PacoteHostil] = "O arquivo de backup tem conteudo inseguro e foi recusado.",
        [Restauracao.PacoteCorrompido] = "O arquivo de backup esta corrompido ou inconsistente e foi recusado.",
        [Restauracao.SemEspaco] = "Nao ha espaco livre suficiente para preparar a restauracao.",
        [Restauracao.FalhaNaArea] = "Nao foi possivel preparar a area de restauracao.",
        [Restauracao.MigracaoFalhou] = "Nao foi possivel atualizar o backup para a versao atual da biblioteca.",
        [Restauracao.NaoAgendada] = "Nao foi possivel agendar a restauracao: o registro dela nao pode ser gravado.",
        [Restauracao.AreaAlterada] = "Os arquivos preparados para a restauracao mudaram ou sumiram, e a restauracao nao foi feita.",
        [Restauracao.DiarioInvalido] = "O registro da restauracao esta danificado, e a restauracao nao foi feita.",
        [Restauracao.AnteriorPendente] = "Ha uma copia anterior da biblioteca de uma tentativa que nao terminou, e a restauracao nao foi feita para nao a perder.",
        [Restauracao.TrocaFalhou] = "A restauracao nao terminou, e a biblioteca anterior foi mantida.",
        [Restauracao.DadosIrrecuperaveis] = "A pasta de dados da biblioteca nao foi encontrada e nao pode ser refeita com seguranca.",
        [Restauracao.EstadoAmbiguo] = "O estado da restauracao nao pode ser determinado, e nada foi alterado.",
        [Restauracao.ReinicioFalhou] = "Nao foi possivel reiniciar o ALEXANDRIA, e a restauracao continua agendada.",
    };

    /// <summary>Todos os codigos do catalogo.</summary>
    public static IReadOnlyCollection<CodigoErro> Todos => Mensagens.Keys.ToArray();

    /// <summary>Mensagem padrao (sem caminho) do codigo. Codigo fora do catalogo e defeito de quem o criou.</summary>
    public static string MensagemPadrao(CodigoErro codigo) =>
        Mensagens.TryGetValue(codigo, out var mensagem)
            ? mensagem
            : throw new ArgumentException($"Codigo de erro fora do catalogo: {codigo.Valor}.", nameof(codigo));

    /// <summary>O <see cref="Erro"/> com a mensagem padrao do codigo.</summary>
    public static Erro ErroPadrao(CodigoErro codigo) => new(codigo, MensagemPadrao(codigo));

    /// <summary>O <see cref="Erro"/> com a mensagem padrao do codigo e um detalhe tipado (subcausa e numeros), sem mudar o codigo.</summary>
    public static Erro ErroPadrao(CodigoErro codigo, DetalheDoErro detalhe) => new(codigo, MensagemPadrao(codigo), detalhe);
}
