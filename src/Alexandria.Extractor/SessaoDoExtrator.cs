using System.Security;
using System.Text;
using System.Text.Json;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;

namespace Alexandria.Extractor;

/// <summary>Extracao de paginas (E5-1): emite a inspecao e as paginas por <paramref name="emitir"/> e devolve como terminou.</summary>
internal delegate DesfechoDaExtracao ExtrairPaginas(string caminho, OpcoesDeExtracao opcoes, Action<MensagemDoExtrator> emitir, out int paginasEntregues, CancellationToken ct);

/// <summary>Renderizacao de uma pagina para a capa (1.1.0): grava o BMP em <paramref name="saida"/> e devolve as medidas em <paramref name="capa"/>.</summary>
internal delegate DesfechoDaCapa RenderizarCapaDaPagina(string caminho, int pagina, int altura, string saida, CancellationToken ct, out CapaRenderizada capa);

/// <summary>
/// Uma execucao do extrator: le um comando de stdin, responde em NDJSON por stdout e devolve o codigo de saida
/// (ProtocoloDoExtrator.CodigosDeSaida). Nenhuma entrada o derruba; toda recusa e uma mensagem <c>erro</c> com codigo fixo.
/// stdout e stderr nunca levam o caminho, o texto do comando nem conteudo de livro: so codigos.
/// </summary>
internal sealed class SessaoDoExtrator
{
    private readonly Stream _entrada;
    private readonly Stream _saida;
    private readonly Stream _erro;
    private readonly Func<string, CancellationToken, InspecaoPdf> _inspecionar;
    private readonly ExtrairPaginas _extrair;
    private readonly RenderizarCapaDaPagina? _renderizarCapa;

    public SessaoDoExtrator(
        Stream entrada, Stream saida, Stream erro, Func<string, CancellationToken, InspecaoPdf> inspecionar, ExtrairPaginas extrair, RenderizarCapaDaPagina? renderizarCapa = null)
    {
        _renderizarCapa = renderizarCapa;
        _entrada = entrada;
        _saida = saida;
        _erro = erro;
        _inspecionar = inspecionar;
        _extrair = extrair;
    }

    public int Executar()
    {
        try
        {
            return ExecutarComando();
        }
        catch (SaidaFechadaException)
        {
            // O app fechou o pipe (cancelou ou caiu): nao ha para quem escrever. Sai com codigo de erro, em silencio.
            return ProtocoloDoExtrator.CodigosDeSaida.ErroInterno;
        }
        catch (Exception e)
        {
            // Defeito do proprio extrator: so o NOME do tipo vai ao stderr (sem mensagem, que costuma trazer caminho).
            try
            {
                return Recusar(ProtocoloDoExtrator.CodigosDeErro.ErroInterno, ProtocoloDoExtrator.CodigosDeSaida.ErroInterno, e.GetType().Name);
            }
            catch (SaidaFechadaException)
            {
                return ProtocoloDoExtrator.CodigosDeSaida.ErroInterno;
            }
        }
    }

    private int ExecutarComando()
    {
        var leitor = new LeitorDeLinhas(_entrada, ProtocoloDoExtrator.LimiteDeLinhaEmBytes);
        switch (leitor.Ler(out var linha))
        {
            case SituacaoDaLinha.FimDoFluxo:
                return Entrada(ProtocoloDoExtrator.CodigosDeErro.SemComando);
            case SituacaoDaLinha.GrandeDemais:
                return Entrada(ProtocoloDoExtrator.CodigosDeErro.LinhaGrandeDemais);
        }

        ComandoDoExtrator comando;
        try
        {
            comando = SerializadorDoProtocolo.LerComando(linha);
        }
        catch (JsonException)
        {
            return Entrada(ProtocoloDoExtrator.CodigosDeErro.JsonInvalido);
        }

        if (comando.Versao != ProtocoloDoExtrator.Versao)
        {
            return Entrada(ProtocoloDoExtrator.CodigosDeErro.VersaoNaoSuportada);
        }

        return comando.Comando switch
        {
            ProtocoloDoExtrator.Comandos.Cancelar => Recusar(ProtocoloDoExtrator.CodigosDeErro.Cancelado, ProtocoloDoExtrator.CodigosDeSaida.Cancelado),
            ProtocoloDoExtrator.Comandos.Inspecionar => Inspecionar(comando.CaminhoPdf, leitor),
            ProtocoloDoExtrator.Comandos.Extrair => Extrair(comando, leitor),
            ProtocoloDoExtrator.Comandos.Capa when _renderizarCapa is not null => Capa(comando, leitor, _renderizarCapa),
            _ => Entrada(ProtocoloDoExtrator.CodigosDeErro.ComandoDesconhecido),
        };
    }

    private int Inspecionar(string? caminho, LeitorDeLinhas leitor)
    {
        if (!ValidadorDeCaminho.EhValido(caminho))
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
        }

        using var cancelamento = new CancellationTokenSource();
        VigiarCancelamento(leitor, cancelamento);

        InspecaoPdf inspecao;
        try
        {
            inspecao = _inspecionar(caminho!, cancelamento.Token);
        }
        catch (OperationCanceledException)
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.Cancelado, ProtocoloDoExtrator.CodigosDeSaida.Cancelado);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.ArquivoIlegivel, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
        }

        Escrever(MensagemDoExtrator.DeInspecao(inspecao));
        Escrever(MensagemDoExtrator.Fim());
        return ProtocoloDoExtrator.CodigosDeSaida.Sucesso;
    }

    private int Extrair(ComandoDoExtrator comando, LeitorDeLinhas leitor)
    {
        if (!ValidadorDeCaminho.EhValido(comando.CaminhoPdf))
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
        }

        if (!TentarLerOpcoes(comando, out var opcoes))
        {
            return Entrada(ProtocoloDoExtrator.CodigosDeErro.ParametroInvalido);
        }

        using var cancelamento = new CancellationTokenSource();
        VigiarCancelamento(leitor, cancelamento);

        DesfechoDaExtracao desfecho;
        int entregues;
        try
        {
            desfecho = _extrair(comando.CaminhoPdf!, opcoes, Escrever, out entregues, cancelamento.Token);
        }
        catch (OperationCanceledException)
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.Cancelado, ProtocoloDoExtrator.CodigosDeSaida.Cancelado);
        }
        catch (Exception e) when (e is IOException and not SaidaFechadaException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.ArquivoIlegivel, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
        }

        switch (desfecho)
        {
            case DesfechoDaExtracao.LimiteDePaginasExcedido:
                return Recusar(ProtocoloDoExtrator.CodigosDeErro.LimiteExcedido, ProtocoloDoExtrator.CodigosDeSaida.LimiteExcedido);
            case DesfechoDaExtracao.ParametroInvalido:
                return Entrada(ProtocoloDoExtrator.CodigosDeErro.ParametroInvalido);
            default:
                Escrever(MensagemDoExtrator.Fim(entregues));
                return ProtocoloDoExtrator.CodigosDeSaida.Sucesso;
        }
    }

    /// <summary>
    /// Comando <c>capa</c>: <c>pagina</c> a partir de 1, <c>altura</c> entre os limites do protocolo e <c>saida</c> um caminho absoluto de unidade local terminado em .bmp.
    /// Qualquer outra coisa e parametro invalido, sem tocar o disco.
    /// </summary>
    private int Capa(ComandoDoExtrator comando, LeitorDeLinhas leitor, RenderizarCapaDaPagina renderizar)
    {
        if (!ValidadorDeCaminho.EhValido(comando.CaminhoPdf) || !ValidadorDeCaminho.EhValido(comando.Saida))
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.CaminhoInvalido, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
        }

        if (comando.Pagina is not >= 1
            || comando.Altura is not (>= ProtocoloDoExtrator.AlturaMinimaDaCapa and <= ProtocoloDoExtrator.AlturaMaximaDaCapa)
            || !comando.Saida!.EndsWith(".bmp", StringComparison.OrdinalIgnoreCase))
        {
            return Entrada(ProtocoloDoExtrator.CodigosDeErro.ParametroInvalido);
        }

        using var cancelamento = new CancellationTokenSource();
        VigiarCancelamento(leitor, cancelamento);

        DesfechoDaCapa desfecho;
        CapaRenderizada capa;
        try
        {
            desfecho = renderizar(comando.CaminhoPdf!, comando.Pagina.Value, comando.Altura.Value, comando.Saida, cancelamento.Token, out capa);
        }
        catch (OperationCanceledException)
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.Cancelado, ProtocoloDoExtrator.CodigosDeSaida.Cancelado);
        }
        catch (Exception e) when (e is IOException and not SaidaFechadaException or UnauthorizedAccessException or SecurityException or NotSupportedException)
        {
            return Recusar(ProtocoloDoExtrator.CodigosDeErro.ArquivoIlegivel, ProtocoloDoExtrator.CodigosDeSaida.CaminhoInvalido);
        }

        switch (desfecho)
        {
            case DesfechoDaCapa.Renderizada:
                Escrever(MensagemDoExtrator.DeCapa(capa.Largura, capa.Altura, capa.PixelsNaoBrancos));
                Escrever(MensagemDoExtrator.Fim());
                return ProtocoloDoExtrator.CodigosDeSaida.Sucesso;
            case DesfechoDaCapa.LarguraExcedida:
                return Recusar(ProtocoloDoExtrator.CodigosDeErro.LimiteExcedido, ProtocoloDoExtrator.CodigosDeSaida.LimiteExcedido);
            default:
                return Recusar(CodigoDeErroDaCapa(desfecho), ProtocoloDoExtrator.CodigosDeSaida.CapaRecusada);
        }
    }

    private static string CodigoDeErroDaCapa(DesfechoDaCapa desfecho) => desfecho switch
    {
        DesfechoDaCapa.PaginaInexistente => ProtocoloDoExtrator.CodigosDeErro.PaginaInexistente,
        DesfechoDaCapa.PdfProtegido => ProtocoloDoExtrator.CodigosDeErro.PdfProtegido,
        DesfechoDaCapa.PdfInvalido => ProtocoloDoExtrator.CodigosDeErro.PdfInvalido,
        DesfechoDaCapa.PdfVazio => ProtocoloDoExtrator.CodigosDeErro.PdfVazio,
        _ => ProtocoloDoExtrator.CodigosDeErro.RenderFalhou,
    };

    /// <summary><c>de</c> a partir de 1; <c>ignorar</c> com ate 64 numeros de pagina positivos. Qualquer outra coisa e parametro invalido.</summary>
    private static bool TentarLerOpcoes(ComandoDoExtrator comando, out OpcoesDeExtracao opcoes)
    {
        opcoes = new OpcoesDeExtracao();
        var primeira = comando.PrimeiraPagina ?? 1;
        var ignorar = comando.PaginasAIgnorar ?? [];
        if (primeira < 1 || ignorar.Length > ProtocoloDoExtrator.LimiteDePaginasAIgnorar || ignorar.Any(p => p < 1))
        {
            return false;
        }

        opcoes = new OpcoesDeExtracao(primeira, ignorar.ToHashSet());
        return true;
    }

    /// <summary>
    /// Depois do comando, o app so pode mandar <c>cancelar</c>. Qualquer outra linha (ou o fim da entrada) e ignorada: matar o processo
    /// e o cancelamento garantido; isto so poupa trabalho entre as paginas olhadas.
    /// </summary>
    private static void VigiarCancelamento(LeitorDeLinhas leitor, CancellationTokenSource cancelamento)
    {
        var vigia = new Thread(() =>
        {
            try
            {
                while (leitor.Ler(out var linha) == SituacaoDaLinha.Linha)
                {
                    try
                    {
                        if (SerializadorDoProtocolo.LerComando(linha) is { Versao: ProtocoloDoExtrator.Versao, Comando: ProtocoloDoExtrator.Comandos.Cancelar })
                        {
                            cancelamento.Cancel();
                            return;
                        }
                    }
                    catch (JsonException)
                    {
                        // Lixo depois do comando: ignorado.
                    }
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException)
            {
                // Entrada fechada: nada a vigiar.
            }
        })
        { IsBackground = true, Name = "cancelamento" };
        vigia.Start();
    }

    private int Entrada(string codigo) => Recusar(codigo, ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida);

    private int Recusar(string codigo, int codigoDeSaida, string? complemento = null)
    {
        Escrever(MensagemDoExtrator.DeErro(codigo));
        var texto = "alexandria-extractor: " + codigo + (complemento is null ? "" : " (" + complemento + ")") + "\n";
        _erro.Write(Encoding.UTF8.GetBytes(texto));
        _erro.Flush();
        return codigoDeSaida;
    }

    private void Escrever(MensagemDoExtrator mensagem)
    {
        var bytes = Encoding.UTF8.GetBytes(SerializadorDoProtocolo.Serializar(mensagem) + '\n');
        try
        {
            _saida.Write(bytes);
            _saida.Flush();
        }
        catch (IOException e)
        {
            throw new SaidaFechadaException(e);
        }
    }

    /// <summary>stdout nao aceita mais bytes (o app fechou o pipe). Distingue "nao consigo responder" de "nao consigo ler o PDF".</summary>
    private sealed class SaidaFechadaException(Exception interna) : IOException("stdout fechado", interna);
}
