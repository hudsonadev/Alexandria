using System.Buffers.Binary;
using Alexandria.Application.Capas;
using Alexandria.Application.Erros;
using Alexandria.Application.Extracao.Protocolo;
using Alexandria.Domain;

namespace Alexandria.Infrastructure.Extracao;

// Comando "capa" (1.1.0, DEC-055): renderiza uma pagina em BGRA no processo do extrator. Mesmo processo-por-chamada, Job Object e prazo da inspecao
// (OpcoesDoExtrator.TempoLimite e o prazo da chamada inteira). O bitmap volta por arquivo temporario (BMP 32 bpp top-down), nunca pelo pipe.
public sealed partial class ExtratorEmProcessoSeparado
{
    private const int TamanhoDoCabecalhoBmp = 54;

    public async Task<Resultado<PaginaRenderizada>> RenderizarAsync(string caminhoPdf, int pagina, int altura, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(caminhoPdf);
        ArgumentOutOfRangeException.ThrowIfLessThan(pagina, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(altura, ProtocoloDoExtrator.AlturaMinimaDaCapa);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(altura, ProtocoloDoExtrator.AlturaMaximaDaCapa);
        ct.ThrowIfCancellationRequested();

        var pasta = _opcoes.PastaDasCapas ?? Path.GetTempPath();
        string saida;
        try
        {
            Directory.CreateDirectory(pasta);
            saida = Path.Combine(Path.GetFullPath(pasta), $"capa-{Guid.NewGuid():N}.bmp");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Falha<PaginaRenderizada>(CodigosDeErro.Extracao.ExtratorIndisponivel, "A pasta temporaria das capas nao pode ser usada.");
        }

        try
        {
            var comando = new ComandoDoExtrator(ProtocoloDoExtrator.Versao, ProtocoloDoExtrator.Comandos.Capa, caminhoPdf, Pagina: pagina, Altura: altura, Saida: saida);
            var medidas = await ConversarAsync(
                comando, new ConversaDeCapa(altura), ProtocoloDoExtrator.LimiteDeLinhaEmBytes, renovarPrazoACadaMensagem: false, tempoTotal: null, ct).ConfigureAwait(false);
            if (medidas.Falhou)
            {
                return Resultado<PaginaRenderizada>.Falha(medidas.Erro);
            }

            return await LerBitmapAsync(saida, medidas.Valor, ct).ConfigureAwait(false);
        }
        finally
        {
            ApagarSemFalhar(saida);
        }
    }

    /// <summary>Confere o arquivo contra o que o extrator disse (cabecalho, tamanho exato) antes de entregar um so byte ao chamador.</summary>
    private static async Task<Resultado<PaginaRenderizada>> LerBitmapAsync(string caminho, MedidasDaCapaNoFio medidas, CancellationToken ct)
    {
        try
        {
            await using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan);
            var esperado = TamanhoDoCabecalhoBmp + 4L * medidas.Largura * medidas.Altura;
            if (arquivo.Length != esperado)
            {
                return ImagemInvalida();
            }

            var cabecalho = new byte[TamanhoDoCabecalhoBmp];
            await arquivo.ReadExactlyAsync(cabecalho, ct).ConfigureAwait(false);
            if (cabecalho[0] != (byte)'B' || cabecalho[1] != (byte)'M'
                || BinaryPrimitives.ReadInt32LittleEndian(cabecalho.AsSpan(10)) != TamanhoDoCabecalhoBmp
                || BinaryPrimitives.ReadInt32LittleEndian(cabecalho.AsSpan(18)) != medidas.Largura
                || BinaryPrimitives.ReadInt32LittleEndian(cabecalho.AsSpan(22)) != -medidas.Altura
                || BinaryPrimitives.ReadInt16LittleEndian(cabecalho.AsSpan(28)) != 32)
            {
                return ImagemInvalida();
            }

            var pixels = new byte[4 * medidas.Largura * medidas.Altura];
            await arquivo.ReadExactlyAsync(pixels, ct).ConfigureAwait(false);
            return Resultado<PaginaRenderizada>.Ok(new PaginaRenderizada(medidas.Largura, medidas.Altura, pixels, medidas.PixelsNaoBrancos));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ImagemInvalida();
        }
    }

    private static Resultado<PaginaRenderizada> ImagemInvalida() =>
        Falha<PaginaRenderizada>(CodigosDeErro.Capa.ImagemInvalida, "O extrator entregou uma imagem de capa que nao confere com o que informou.");

    private static void ApagarSemFalhar(string caminho)
    {
        try
        {
            File.Delete(caminho);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A pasta temporaria do aplicativo e limpa depois; nao e motivo para falhar a capa.
        }
    }

    /// <summary>Erro do extrator no comando <c>capa</c> para o codigo tipado do app.</summary>
    private static (CodigoErro Codigo, string Mensagem) MapearErroDaCapa(string? codigo) => codigo switch
    {
        ProtocoloDoExtrator.CodigosDeErro.PaginaInexistente => (CodigosDeErro.Capa.PaginaInexistente, "A pagina pedida nao existe no PDF."),
        ProtocoloDoExtrator.CodigosDeErro.PdfProtegido => (CodigosDeErro.Capa.PdfProtegido, "O PDF exige senha para abrir."),
        ProtocoloDoExtrator.CodigosDeErro.PdfInvalido => (CodigosDeErro.Capa.PdfInvalido, "O PDF esta danificado ou nao e um PDF."),
        ProtocoloDoExtrator.CodigosDeErro.PdfVazio => (CodigosDeErro.Capa.PdfVazio, "O arquivo do PDF esta vazio."),
        ProtocoloDoExtrator.CodigosDeErro.RenderFalhou => (CodigosDeErro.Capa.RenderFalhou, "O extrator nao conseguiu desenhar a pagina."),
        ProtocoloDoExtrator.CodigosDeErro.LimiteExcedido => (CodigosDeErro.Capa.LarguraExcedida, "A pagina e larga demais para a miniatura."),
        _ => MapearErroDoExtrator(codigo),
    };

    private readonly record struct MedidasDaCapaNoFio(int Largura, int Altura, long PixelsNaoBrancos);

    /// <summary>Resposta de <c>capa</c>: <c>capa</c> e <c>fim</c>, ou so <c>erro</c>. As medidas sao conferidas (altura pedida, largura dentro do limite, contagem plausivel).</summary>
    private sealed class ConversaDeCapa(int alturaPedida) : IConversa<MedidasDaCapaNoFio>
    {
        private const int MaximoDeMensagens = 4;
        private readonly List<MensagemDoExtrator> _mensagens = [];

        public bool Terminou => _mensagens.Count > 0 && _mensagens[^1].Tipo is ProtocoloDoExtrator.Mensagens.Fim or ProtocoloDoExtrator.Mensagens.Erro;

        public object? DetalheDaInterrupcao => null;

        public ValueTask<Resultado<MedidasDaCapaNoFio>?> AceitarAsync(MensagemDoExtrator mensagem, CancellationToken ct)
        {
            if (_mensagens.Count >= MaximoDeMensagens)
            {
                return ValueTask.FromResult<Resultado<MedidasDaCapaNoFio>?>(Invalida<MedidasDaCapaNoFio>("O extrator enviou mensagens demais."));
            }

            _mensagens.Add(mensagem);
            return ValueTask.FromResult<Resultado<MedidasDaCapaNoFio>?>(null);
        }

        public Resultado<MedidasDaCapaNoFio> Concluir(int codigoDeSaida)
        {
            var ultima = _mensagens.Count > 0 ? _mensagens[^1] : null;
            if (ultima?.Tipo == ProtocoloDoExtrator.Mensagens.Erro)
            {
                var (codigo, texto) = MapearErroDaCapa(ultima.Codigo);
                return Falha<MedidasDaCapaNoFio>(codigo, texto);
            }

            if (_mensagens.Count == 2 && ultima?.Tipo == ProtocoloDoExtrator.Mensagens.Fim && _mensagens[0] is { Tipo: ProtocoloDoExtrator.Mensagens.Capa } capa)
            {
                if (capa.Largura is not (>= 1 and <= ProtocoloDoExtrator.LarguraMaximaDaCapa)
                    || capa.AlturaDoBitmap != alturaPedida
                    || capa.PixelsNaoBrancos is null or < 0
                    || capa.PixelsNaoBrancos > (long)capa.Largura.Value * alturaPedida)
                {
                    return Invalida<MedidasDaCapaNoFio>("O extrator enviou medidas de capa fora dos limites.");
                }

                return codigoDeSaida == ProtocoloDoExtrator.CodigosDeSaida.Sucesso
                    ? Resultado<MedidasDaCapaNoFio>.Ok(new MedidasDaCapaNoFio(capa.Largura.Value, alturaPedida, capa.PixelsNaoBrancos.Value))
                    : Falha<MedidasDaCapaNoFio>(CodigosDeErro.Extracao.ExtratorCaiu, $"O extrator terminou com erro depois de responder (codigo de saida {FormatarSaida(codigoDeSaida)}).");
            }

            return _mensagens.Count == 0 || ultima?.Tipo == ProtocoloDoExtrator.Mensagens.Capa
                ? Falha<MedidasDaCapaNoFio>(CodigosDeErro.Extracao.ExtratorCaiu, $"O extrator terminou sem entregar o resultado (codigo de saida {FormatarSaida(codigoDeSaida)}).")
                : Invalida<MedidasDaCapaNoFio>("O extrator respondeu fora da ordem do protocolo.");
        }
    }
}
