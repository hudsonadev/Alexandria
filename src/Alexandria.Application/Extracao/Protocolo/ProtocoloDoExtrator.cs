namespace Alexandria.Application.Extracao.Protocolo;

/// <summary>
/// Contrato NDJSON entre o app e o <c>Alexandria.Extractor</c> (ARCHITECTURE 4.3). Uma mensagem JSON por linha (UTF-8, LF).
/// Entrada (stdin): <c>{"v":1,"cmd":"inspecionar","pdf":"C:\...\livro.pdf"}</c>; depois, opcionalmente, <c>{"v":1,"cmd":"cancelar"}</c>.
/// Comando <c>extrair</c> (E5-1): <c>{"v":1,"cmd":"extrair","pdf":"...","de":1,"ignorar":[7]}</c> (<c>de</c> e <c>ignorar</c> opcionais).
/// Comando <c>capa</c> (1.1.0, aditivo: os comandos acima nao mudam): <c>{"v":1,"cmd":"capa","pdf":"...","pagina":1,"altura":336,"saida":"C:\...\temp\capa-x.bmp"}</c>.
/// Saida de <c>capa</c>: <c>capa</c> (<c>w</c>, <c>h</c>, <c>nb</c> = pixels nao brancos) seguida de <c>fim</c>, ou so <c>erro</c>. O bitmap NAO vai pelo pipe: o extrator o grava em <c>saida</c>
/// (BMP 32 bpp BGRA, top-down, cabecalho de 54 bytes; arquivo novo, nunca sobrescreve) e o app o le e apaga.
/// Saida de <c>inspecionar</c>: <c>inspecao</c> seguida de <c>fim</c>, ou so <c>erro</c>.
/// Saida de <c>extrair</c>: <c>inspecao</c> (com <c>motor</c>), depois uma mensagem <c>pagina</c> por pagina entregue, em ordem crescente, e <c>fim</c> com <c>paginas</c> = quantas
/// foram entregues; ou <c>erro</c> em qualquer ponto (e entao e sempre a ultima). Documento que nao abre: <c>inspecao</c> com a classe e <c>fim</c> com zero paginas.
/// Regra geral da saida (stdout): so linhas do protocolo; nada mais vai ao stdout. O caminho vai por stdin (nao pela linha de
/// comando) para a tabela de processos nao exibir o caminho do livro. Erros e stderr levam so codigos fixos.
/// </summary>
public static class ProtocoloDoExtrator
{
    /// <summary>Versao do protocolo. Mensagem com outra versao e recusada.</summary>
    public const int Versao = 1;

    /// <summary>Tamanho maximo de uma linha, em bytes, nos dois sentidos. Linha maior e erro, nunca truncada em silencio.</summary>
    public const int LimiteDeLinhaEmBytes = 64 * 1024;

    /// <summary>
    /// Tamanho maximo de uma linha de SAIDA do comando <c>extrair</c>, em bytes. Uma pagina cheia (100.000 caracteres) escapada no pior caso
    /// (controle em <c>\u00XX</c>, 6 bytes por caractere) ocupa cerca de 600 KB; o resto da linha e fixo e pequeno.
    /// O limite de 64 KiB (<see cref="LimiteDeLinhaEmBytes"/>) continua valendo para todo comando e para a saida de <c>inspecionar</c>.
    /// </summary>
    public const int LimiteDeLinhaDaPaginaEmBytes = 1024 * 1024;

    /// <summary>Caracteres (unidades UTF-16) de texto por pagina. Mais que isto e cortado no limite e a pagina sobe o indicador <c>trunc</c>. Pagina real: ~2.000 em media, 100 vezes menos.</summary>
    public const int LimiteDeCaracteresPorPagina = 100_000;

    /// <summary>Paginas por documento no comando <c>extrair</c> (proposta; D-03 sem resposta). Documento maior e recusado com <see cref="CodigosDeErro.LimiteExcedido"/> depois da inspecao.</summary>
    public const int LimiteDePaginas = 20_000;

    /// <summary>Quantas paginas o comando pode pedir para ignorar (o reinicio apos queda ignora 1 por reinicio, no maximo 3: ARCHITECTURE 4.3).</summary>
    public const int LimiteDePaginasAIgnorar = 64;

    public static class Comandos
    {
        public const string Inspecionar = "inspecionar";
        public const string Extrair = "extrair";
        public const string Cancelar = "cancelar";

        /// <summary>Renderiza uma pagina em BGRA para a capa do livro (1.1.0).</summary>
        public const string Capa = "capa";
    }

    public static class Mensagens
    {
        public const string Inspecao = "inspecao";
        public const string Pagina = "pagina";
        public const string Fim = "fim";
        public const string Erro = "erro";

        /// <summary>Resposta de <c>capa</c>: largura, altura e pixels nao brancos do bitmap gravado.</summary>
        public const string Capa = "capa";
    }

    /// <summary>Valores do campo <c>s</c> da mensagem <c>pagina</c>.</summary>
    public static class SituacoesDaPagina
    {
        public const string Ok = "ok";
        public const string Falhou = "falhou";
    }

    /// <summary>Codigos de saida do processo. Qualquer outro valor (ex.: 0xC0000005) e queda.</summary>
    public static class CodigosDeSaida
    {
        public const int Sucesso = 0;
        public const int EntradaInvalida = 2;
        public const int CaminhoInvalido = 3;
        public const int ErroInterno = 4;
        public const int Cancelado = 5;

        /// <summary>O documento passa de <see cref="LimiteDePaginas"/> paginas: nada foi extraido.</summary>
        public const int LimiteExcedido = 6;

        /// <summary>O comando <c>capa</c> foi entendido, mas o documento ou a pagina nao permitem a imagem (senha, formato, vazio, pagina inexistente, falha ao renderizar).</summary>
        public const int CapaRecusada = 7;
    }

    /// <summary>Valores do campo <c>codigo</c> da mensagem <c>erro</c>. Fixos; nunca carregam texto do livro nem caminho.</summary>
    public static class CodigosDeErro
    {
        public const string SemComando = "sem_comando";
        public const string JsonInvalido = "json_invalido";
        public const string LinhaGrandeDemais = "linha_grande_demais";
        public const string VersaoNaoSuportada = "versao_nao_suportada";
        public const string ComandoDesconhecido = "comando_desconhecido";
        public const string CaminhoInvalido = "caminho_invalido";
        public const string ArquivoIlegivel = "arquivo_ilegivel";
        public const string Cancelado = "cancelado";
        public const string ErroInterno = "erro_interno";

        /// <summary>Parametro do comando fora do intervalo (<c>de</c> depois da ultima pagina, <c>ignorar</c> invalido ou grande demais).</summary>
        public const string ParametroInvalido = "parametro_invalido";

        /// <summary>O documento tem mais paginas que <see cref="LimiteDePaginas"/>.</summary>
        public const string LimiteExcedido = "limite_excedido";

        // Comando capa (1.1.0). Fixos, sem texto do livro nem caminho.

        /// <summary>A pagina pedida nao existe no documento.</summary>
        public const string PaginaInexistente = "pagina_inexistente";

        /// <summary>O PDF exige senha para abrir.</summary>
        public const string PdfProtegido = "pdf_protegido";

        /// <summary>O PDF nao e um PDF, esta danificado ou nao abre por formato.</summary>
        public const string PdfInvalido = "pdf_invalido";

        /// <summary>Arquivo de zero byte.</summary>
        public const string PdfVazio = "pdf_vazio";

        /// <summary>O PDFium abriu o documento mas nao conseguiu carregar ou renderizar a pagina.</summary>
        public const string RenderFalhou = "render_falhou";
    }

    /// <summary>Altura minima e maxima aceitas por <c>capa</c>, em pixels (parametro fora disto e <c>parametro_invalido</c>).</summary>
    public const int AlturaMinimaDaCapa = 16;

    public const int AlturaMaximaDaCapa = 1024;

    /// <summary>Largura maxima do bitmap de <c>capa</c> (pagina muito larga e <c>limite_excedido</c>).</summary>
    public const int LarguraMaximaDaCapa = 2000;

    /// <summary>Nomes de <see cref="ClasseDoPdf"/> no fio (estaveis; o enum pode mudar de nome sem quebrar o protocolo).</summary>
    public static string NomeNoFio(ClasseDoPdf classe) => classe switch
    {
        ClasseDoPdf.Ok => "ok",
        ClasseDoPdf.ProtegidoPorSenha => "protegido_com_senha_para_abrir",
        ClasseDoPdf.Danificado => "danificado",
        ClasseDoPdf.NaoEPdf => "nao_e_pdf",
        ClasseDoPdf.Vazio => "vazio",
        ClasseDoPdf.ErroInesperado => "erro_inesperado",
        _ => throw new ArgumentOutOfRangeException(nameof(classe)),
    };

    public static bool TentarLerClasse(string? nome, out ClasseDoPdf classe)
    {
        foreach (var candidata in Enum.GetValues<ClasseDoPdf>())
        {
            if (NomeNoFio(candidata) == nome)
            {
                classe = candidata;
                return true;
            }
        }

        classe = default;
        return false;
    }
}
