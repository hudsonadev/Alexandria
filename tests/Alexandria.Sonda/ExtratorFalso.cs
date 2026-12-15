using System.Diagnostics;
using System.Text;
using Alexandria.Application.Extracao;
using Alexandria.Application.Extracao.Protocolo;
using Alexandria.Infrastructure.Extracao;

namespace Alexandria.Sonda;

/// <summary>
/// Extrator de mentira para os testes do cliente (E2-2). Nao e parte do produto. Cada modo quebra o protocolo de um jeito:
/// --falso-ok, --falso-erro &lt;codigo&gt;, --falso-sem-fim, --falso-json-invalido, --falso-versao-errada, --falso-linha-grande,
/// --falso-dormir (nunca responde), --falso-memoria &lt;MB&gt; (aloca e responde ok),
/// --falso-pendurado &lt;arquivo&gt; (grava os PIDs proprio e do neto, sobe um neto e espera ser morto),
/// --falso-pai &lt;arquivo&gt; (usa o cliente real com o extrator pendurado, para provar que a morte do pai mata os filhos).
/// Modos do comando extrair (E5-1): --falso-extrair-ok &lt;N&gt;, -corta &lt;N&gt; (sai sem fim), -morre &lt;N&gt; (sai com 0xC0000005), -trava &lt;N&gt; &lt;arquivo-de-pid&gt;
/// (grava o proprio PID e dorme), -lento &lt;N&gt; &lt;ms&gt;, -desordem, -repete, -fim-errado, -faltam, -sem-inspecao, -outro-motor, -pagina-grande,
/// -pagina-invalida &lt;n0|texto|situacao&gt;, -pagina-alem, -pdf-danificado, -classe-ruim-com-pagina, -erro-no-meio &lt;N&gt; &lt;codigo&gt;, -versao-errada,
/// -eco (responde so o que o comando pediu, de um documento de 10 paginas).
/// Modos da recuperacao de queda (E5-2), todos de um documento de &lt;total&gt; paginas que RESPEITA <c>de</c> e <c>ignorar</c> do comando:
/// --falso-extrair-veneno &lt;morre|trava&gt; &lt;pagina&gt; &lt;total&gt; [pids] (a pagina e "veneno": ao chegar nela, morre com 0xC0000005 ou trava; pagina 0 = toda pagina e veneno),
/// --falso-extrair-morre-antes-do-fim &lt;total&gt; [pids] (entrega tudo e morre sem mandar o fim),
/// --falso-extrair-morre-antes-da-inspecao &lt;arquivo-de-marca&gt; &lt;total&gt; [pids] (a 1a vez cria a marca e morre sem dizer nada; da 2a em diante responde normalmente).
/// O arquivo [pids] opcional recebe uma linha com o PID de CADA processo iniciado (o teste prova que nenhum ficou vivo).
/// </summary>
internal static class ExtratorFalso
{
    public static async Task<int> ExecutarAsync(string[] args)
    {
        var modo = args[0];
        if (modo == "--falso-dormir")
        {
            await Task.Delay(Timeout.Infinite);
            return 0;
        }

        if (modo == "--falso-pai")
        {
            return await ExecutarPaiAsync(args[1]);
        }

        // Os demais leem o comando de stdin como o extrator real.
        var linhaDoComando = Console.In.ReadLine();
        var saida = Console.Out;
        if (modo.StartsWith("--falso-extrair-", StringComparison.Ordinal))
        {
            return await ExtrairAsync(modo, args, linhaDoComando, saida);
        }

        switch (modo)
        {
            case "--falso-ok":
                Responder(saida, RespostaOk());
                break;
            case "--falso-erro":
                saida.WriteLine(SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DeErro(args[1])));
                return ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida;
            case "--falso-sem-fim":
                saida.WriteLine(SerializadorDoProtocolo.Serializar(MensagemDoExtrator.DeInspecao(Inspecao())));
                break;
            case "--falso-json-invalido":
                saida.WriteLine("isto nao e json");
                break;
            case "--falso-versao-errada":
                saida.WriteLine("{\"v\":99,\"t\":\"inspecao\"}");
                break;
            case "--falso-linha-grande":
                saida.WriteLine(new string('x', ProtocoloDoExtrator.LimiteDeLinhaEmBytes * 3));
                break;
            case "--falso-memoria":
                var bloco = AlocarETocar(int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
                Responder(saida, RespostaOk());
                GC.KeepAlive(bloco);
                break;
            case "--falso-pendurado":
                return await PendurarAsync(args[1]);
            default:
                return ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida;
        }

        return 0;
    }

    private static InspecaoPdf Inspecao() => new(ClasseDoPdf.Ok, 3, null, true, null);

    private static void Linha(TextWriter saida, MensagemDoExtrator mensagem) => saida.WriteLine(SerializadorDoProtocolo.Serializar(mensagem));

    private static void Abrir(TextWriter saida, int paginas, string motor = MotoresDeExtracao.Pdfium) =>
        Linha(saida, MensagemDoExtrator.DeInspecao(new InspecaoPdf(ClasseDoPdf.Ok, paginas, null, true, null), motor));

    private static PaginaExtraida PaginaFalsa(int n, string? texto = null) =>
        new(n, SituacaoDaLeituraDaPagina.Ok, texto ?? $"pagina {n}", new IndicadoresDaPagina((texto ?? $"pagina {n}").Length, 0, false, 0));

    private static string PaginaCrua(int n, string situacao, string texto) =>
        "{\"v\":1,\"t\":\"pagina\",\"n\":" + n + ",\"s\":\"" + situacao + "\",\"txt\":\"" + texto + "\",\"chars\":1,\"imgs\":0,\"trunc\":false,\"ms\":0}";

    private static async Task<int> ExtrairAsync(string modo, string[] args, string? linhaDoComando, TextWriter saida)
    {
        static int Numero(string[] a, int i) => int.Parse(a[i], System.Globalization.CultureInfo.InvariantCulture);
        switch (modo)
        {
            case "--falso-extrair-ok":
            {
                var n = Numero(args, 1);
                Abrir(saida, n);
                for (var i = 1; i <= n; i++)
                {
                    Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(i)));
                }

                Linha(saida, MensagemDoExtrator.Fim(n));
                return 0;
            }

            case "--falso-extrair-corta":
            case "--falso-extrair-morre":
            case "--falso-extrair-trava":
            {
                var n = Numero(args, 1);
                if (modo == "--falso-extrair-trava")
                {
                    // O PID sai ANTES das paginas: o teste que mata o processo no meio nao corre contra a gravacao.
                    File.WriteAllText(args[2], Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }

                Abrir(saida, Math.Max(n, 3) + 2);
                for (var i = 1; i <= n; i++)
                {
                    Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(i)));
                }

                if (modo == "--falso-extrair-morre")
                {
                    Environment.Exit(unchecked((int)0xC0000005));
                }

                if (modo == "--falso-extrair-trava")
                {
                    await Task.Delay(Timeout.Infinite);
                }

                return 0; // corta: sai com sucesso sem mandar o fim
            }

            case "--falso-extrair-lento":
            {
                var n = Numero(args, 1);
                var espera = Numero(args, 2);
                Abrir(saida, n);
                for (var i = 1; i <= n; i++)
                {
                    await Task.Delay(espera);
                    Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(i)));
                }

                Linha(saida, MensagemDoExtrator.Fim(n));
                return 0;
            }

            case "--falso-extrair-desordem":
                Abrir(saida, 3);
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(3)));
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(2)));
                Linha(saida, MensagemDoExtrator.Fim(3));
                return 0;

            case "--falso-extrair-repete":
                Abrir(saida, 3);
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                Linha(saida, MensagemDoExtrator.Fim(2));
                return 0;

            case "--falso-extrair-fim-errado":
                Abrir(saida, 3);
                for (var i = 1; i <= 3; i++)
                {
                    Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(i)));
                }

                Linha(saida, MensagemDoExtrator.Fim(2));
                return 0;

            case "--falso-extrair-faltam":
                Abrir(saida, 3);
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                Linha(saida, MensagemDoExtrator.Fim(1)); // contagem certa, mas faltam as paginas 2 e 3
                return 0;

            case "--falso-extrair-sem-inspecao":
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                Linha(saida, MensagemDoExtrator.Fim(1));
                return 0;

            case "--falso-extrair-outro-motor":
                Abrir(saida, 1, "pdfium-999.0.0");
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                Linha(saida, MensagemDoExtrator.Fim(1));
                return 0;

            case "--falso-extrair-pagina-grande":
                Abrir(saida, 1);
                saida.WriteLine(PaginaCrua(1, "ok", new string('x', ProtocoloDoExtrator.LimiteDeLinhaDaPaginaEmBytes + 10)));
                return 0;

            case "--falso-extrair-pagina-invalida":
                Abrir(saida, 3);
                saida.WriteLine(args[1] switch
                {
                    "n0" => PaginaCrua(0, "ok", string.Empty),
                    "texto" => PaginaCrua(1, "ok", new string('x', ProtocoloDoExtrator.LimiteDeCaracteresPorPagina + 1)),
                    _ => PaginaCrua(1, "talvez", string.Empty),
                });
                return 0;

            case "--falso-extrair-pagina-alem":
                Abrir(saida, 3);
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(4)));
                return 0;

            case "--falso-extrair-pdf-danificado":
                Linha(saida, MensagemDoExtrator.DeInspecao(new InspecaoPdf(ClasseDoPdf.Danificado, 0, null, false, "pdfium_formato"), MotoresDeExtracao.Pdfium));
                Linha(saida, MensagemDoExtrator.Fim(0));
                return 0;

            case "--falso-extrair-classe-ruim-com-pagina":
                Linha(saida, MensagemDoExtrator.DeInspecao(new InspecaoPdf(ClasseDoPdf.Danificado, 0, null, false, "pdfium_formato"), MotoresDeExtracao.Pdfium));
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                Linha(saida, MensagemDoExtrator.Fim(1));
                return 0;

            case "--falso-extrair-erro-no-meio":
            {
                var n = Numero(args, 1);
                Abrir(saida, 5);
                for (var i = 1; i <= n; i++)
                {
                    Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(i)));
                }

                Linha(saida, MensagemDoExtrator.DeErro(args[2]));
                return ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida;
            }

            case "--falso-extrair-versao-errada":
                Abrir(saida, 3);
                Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(1)));
                saida.WriteLine(PaginaCrua(2, "ok", "x").Replace("\"v\":1", "\"v\":2", StringComparison.Ordinal));
                return 0;

            case "--falso-extrair-eco":
            {
                // Responde exatamente o que o comando pediu, de um documento de 10 paginas.
                var comando = SerializadorDoProtocolo.LerComando(System.Text.Encoding.UTF8.GetBytes(linhaDoComando ?? "{}"));
                var de = comando.PrimeiraPagina ?? 1;
                var ignorar = (comando.PaginasAIgnorar ?? []).ToHashSet();
                Abrir(saida, 10);
                var entregues = 0;
                for (var i = de; i <= 10; i++)
                {
                    if (!ignorar.Contains(i))
                    {
                        Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(i)));
                        entregues++;
                    }
                }

                Linha(saida, MensagemDoExtrator.Fim(entregues));
                return 0;
            }

            case "--falso-extrair-veneno":
                return await ExtrairComVenenoAsync(saida, linhaDoComando, acao: args[1], venenosa: Numero(args, 2), total: Numero(args, 3), arquivoDePids: args.ElementAtOrDefault(4));

            case "--falso-extrair-morre-antes-do-fim":
                return await ExtrairComVenenoAsync(saida, linhaDoComando, acao: "fim", venenosa: -1, total: Numero(args, 1), arquivoDePids: args.ElementAtOrDefault(2));

            case "--falso-extrair-morre-antes-da-inspecao":
            {
                RegistrarPid(args.ElementAtOrDefault(3));
                if (!File.Exists(args[1]))
                {
                    File.WriteAllText(args[1], "morri");
                    Environment.Exit(unchecked((int)0xC0000005));
                }

                return await ExtrairComVenenoAsync(saida, linhaDoComando, acao: "nenhuma", venenosa: -1, total: Numero(args, 2), arquivoDePids: null);
            }

            default:
                return ProtocoloDoExtrator.CodigosDeSaida.EntradaInvalida;
        }
    }

    /// <summary>Documento de <paramref name="total"/> paginas que respeita <c>de</c> e <c>ignorar</c>; a pagina <paramref name="venenosa"/> (0 = todas) mata ou trava o processo.</summary>
    private static async Task<int> ExtrairComVenenoAsync(TextWriter saida, string? linhaDoComando, string acao, int venenosa, int total, string? arquivoDePids)
    {
        RegistrarPid(arquivoDePids);
        var comando = SerializadorDoProtocolo.LerComando(System.Text.Encoding.UTF8.GetBytes(linhaDoComando ?? "{}"));
        var de = comando.PrimeiraPagina ?? 1;
        var ignorar = (comando.PaginasAIgnorar ?? []).ToHashSet();
        Abrir(saida, total);
        var entregues = 0;
        for (var i = de; i <= total; i++)
        {
            if (ignorar.Contains(i))
            {
                continue;
            }

            if (venenosa is 0 || i == venenosa)
            {
                if (acao == "trava")
                {
                    await Task.Delay(Timeout.Infinite);
                }

                Environment.Exit(unchecked((int)0xC0000005));
            }

            Linha(saida, MensagemDoExtrator.DePagina(PaginaFalsa(i, $"Esta e a pagina {i} do livro de teste com palavras suficientes para valer como texto")));
            entregues++;
        }

        if (acao == "fim")
        {
            Environment.Exit(unchecked((int)0xC0000005));
        }

        Linha(saida, MensagemDoExtrator.Fim(entregues));
        return 0;
    }

    private static void RegistrarPid(string? arquivo)
    {
        if (arquivo is not null)
        {
            File.AppendAllText(arquivo, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine);
        }
    }

    private static void Responder(TextWriter saida, MensagemDoExtrator inspecao)
    {
        saida.WriteLine(SerializadorDoProtocolo.Serializar(inspecao));
        saida.WriteLine(SerializadorDoProtocolo.Serializar(MensagemDoExtrator.Fim()));
    }

    private static MensagemDoExtrator RespostaOk() => MensagemDoExtrator.DeInspecao(Inspecao());

    private static byte[][] AlocarETocar(int megabytes)
    {
        var blocos = new byte[megabytes][];
        for (var i = 0; i < megabytes; i++)
        {
            blocos[i] = new byte[1024 * 1024];
            Array.Fill(blocos[i], (byte)1); // toca as paginas: a memoria e comprometida de verdade
        }

        return blocos;
    }

    private static async Task<int> PendurarAsync(string arquivoDePids)
    {
        using var neto = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--falso-dormir") { UseShellExecute = false, CreateNoWindow = true })!;
        File.WriteAllText(arquivoDePids + ".tmp", $"{Environment.ProcessId} {neto.Id}", Encoding.ASCII);
        File.Move(arquivoDePids + ".tmp", arquivoDePids, overwrite: true);
        await Task.Delay(Timeout.Infinite);
        return 0;
    }

    private static async Task<int> ExecutarPaiAsync(string arquivoDePids)
    {
        var opcoes = new OpcoesDoExtrator(Environment.ProcessPath!) { Argumentos = ["--falso-pendurado", arquivoDePids] };
        var cliente = new ExtratorEmProcessoSeparado(opcoes);
        var resultado = await cliente.InspecionarAsync(arquivoDePids, CancellationToken.None);
        return resultado.Sucesso ? 0 : 1;
    }
}
