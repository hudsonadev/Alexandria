namespace Alexandria.Desktop.Tests.Viewer;

/// <summary>
/// Um caso das fixtures do E4-5: uma pagina com trechos em posicoes e angulos conhecidos e o texto (sem espacos) que o teste seleciona.
/// <c>Graus</c> = direcao do trecho selecionado no PDF (anti-horario; 0 = horizontal); <c>Direcao</c> so serve ao mouse.
/// </summary>
internal sealed record CasoInclinado(string Id, string Descricao, IReadOnlyList<TrechoNoPdf> Trechos, string Alvo, double Graus, double Fonte, string? Citacao = null)
{
    /// <summary>A citacao que uma pessoa espera ao selecionar o alvo: o texto como o PDF o escreveu, palavras separadas por um espaco e trechos por um espaco.</summary>
    public string CitacaoEsperada => Citacao ?? string.Join(' ', Trechos.Select(t => t.Texto));
}

internal static class CasosInclinados
{
    private const double Papel = 595;
    private const double Altura = 842;

    private static (double X, double Y) Descer(double x, double y, double graus, double distancia)
    {
        var r = graus * Math.PI / 180;
        return (x + (distancia * Math.Sin(r)), y - (distancia * Math.Cos(r)));
    }

    /// <summary>As linhas de um paragrafo inclinado: cada linha deslocada <paramref name="entrelinha"/> "para baixo" do texto.</summary>
    private static IEnumerable<TrechoNoPdf> Paragrafo(double x, double y, double fonte, double graus, double entrelinha, params string[] linhas) =>
        linhas.Select((t, k) => { var (px, py) = Descer(x, y, graus, k * entrelinha); return new TrechoNoPdf(px, py, fonte, t, graus); });

    private static string Colar(params string[] linhas) => string.Concat(linhas).Replace(" ", string.Empty, StringComparison.Ordinal);

    public static IReadOnlyList<CasoInclinado> Todos { get; } = Montar();

    public static CasoInclinado Por(string id) => Todos.Single(c => c.Id == id);

    private static List<CasoInclinado> Montar()
    {
        var casos = new List<CasoInclinado>();

        void Um(string id, string descricao, double x, double y, double graus, string texto, double fonte = 14) =>
            casos.Add(new CasoInclinado(id, descricao, [new TrechoNoPdf(x, y, fonte, texto, graus)], Colar(texto), graus, fonte, texto));

        Um("h0", "controle horizontal 0 graus", 100, 700, 0, "um marmore branco de controle");
        Um("g30", "texto a 30 graus", 100, 300, 30, "texto inclinado a trinta graus");
        Um("g45", "texto a 45 graus", 150, 250, 45, "texto inclinado a quarenta e cinco graus");
        Um("g90", "vertical subindo (90 graus)", 300, 200, 90, "texto vertical subindo na pagina");
        Um("g270", "vertical descendo (270 graus)", 300, 700, 270, "texto vertical descendo na pagina");
        Um("g60", "texto a 60 graus", 150, 200, 60, "texto a sessenta graus");
        Um("g135", "texto a 135 graus (de cabeca para baixo, subindo)", 400, 200, 135, "texto de cabeca para baixo");

        // Paragrafo de 3 linhas a 30 graus: o trecho todo, atravessando linhas.
        string[] tres = ["primeira linha do paragrafo", "segunda linha do paragrafo", "terceira linha do paragrafo"];
        casos.Add(new CasoInclinado("p30", "paragrafo de 3 linhas a 30 graus", [.. Paragrafo(100, 350, 14, 30, 18, tres)], Colar(tres), 30, 14, string.Join(' ', tres)));

        // Mistura: uma linha horizontal e uma inclinada na mesma faixa vertical da pagina (a inclinada sobe por cima da faixa da horizontal).
        casos.Add(new CasoInclinado(
            "mix", "linha horizontal + linha inclinada a 30 graus na mesma pagina",
            [new TrechoNoPdf(60, 400, 14, "linha horizontal de companhia"), new TrechoNoPdf(268, 380, 14, "Mensagem inclinada ao lado", 30)],
            "Mensageminclinadaaolado", 30, 14, "Mensagem inclinada ao lado"));
        casos.Add(new CasoInclinado(
            "mixh", "a linha horizontal da mesma pagina (nao pode virar um retangulo gigante)",
            [new TrechoNoPdf(60, 400, 14, "linha horizontal de companhia"), new TrechoNoPdf(268, 380, 14, "Mensagem inclinada ao lado", 30)],
            "linhahorizontaldecompanhia", 0, 14, "linha horizontal de companhia"));
        casos.Add(new CasoInclinado(
            "mixambas", "as duas linhas numa selecao so (horizontal seguida de inclinada)",
            [new TrechoNoPdf(60, 400, 14, "linha horizontal de companhia"), new TrechoNoPdf(268, 380, 14, "Mensagem inclinada ao lado", 30)],
            "linhahorizontaldecompanhiaMensageminclinadaaolado", 0, 14, "linha horizontal de companhia Mensagem inclinada ao lado"));

        // Capitular: A grande (48 pt) com tres linhas de 14 pt ao lado, e a mesma capitular inclinada 8 graus.
        string[] corpo = ["lexandria foi a maior biblioteca", "do mundo antigo e guardava rolos", "de todas as terras conhecidas"];
        var linhas = corpo.Select((t, k) => new TrechoNoPdf(100, 735 - (k * 16), 14, t)).ToList();
        casos.Add(new CasoInclinado("cap", "capitular de 48 pt com 3 linhas ao lado", [new TrechoNoPdf(60, 704, 48, "A"), .. linhas], "A" + Colar(corpo), 0, 14, "A " + string.Join(' ', corpo)));
        casos.Add(new CasoInclinado("cap8", "capitular de 48 pt inclinada 8 graus com 3 linhas ao lado", [new TrechoNoPdf(60, 704, 48, "A", 8), .. linhas], "A" + Colar(corpo), 0, 14, "A " + string.Join(' ', corpo)));

        // Coluna vertical longa (> 60 caracteres): um trecho, varios trechos por palavra e letras em pe empilhadas.
        const string Longa = "coluna vertical longa de texto que passa de sessenta caracteres no total ok";
        Um("col", "coluna vertical longa, um trecho, 90 graus (75 caracteres)", 200, 80, 90, Longa);
        var palavras = Longa.Split(' ');
        var trechos = new List<TrechoNoPdf>();
        var y = 80.0;
        foreach (var p in palavras)
        {
            trechos.Add(new TrechoNoPdf(250, y, 14, p, 90));
            y += (p.Length + 1) * 6.7;   // avanco medio do Helvetica 14 pt: 0,48 em
        }

        casos.Add(new CasoInclinado("colp", "coluna vertical longa, uma palavra por trecho, 90 graus", trechos, Colar(Longa), 90, 14, Longa));
        var pilha = Colar(Longa);
        casos.Add(new CasoInclinado("pilha", "pilha de 63 letras em pe, uma por trecho, na vertical", [.. pilha.Select((c, i) => new TrechoNoPdf(450, 790 - (i * 11), 10, c.ToString()))], pilha, 270, 10, string.Join(' ', pilha.Select(c => c.ToString()))));

        // Hazards de mescla: texto de outra direcao colado ou sobreposto a linhas horizontais.
        // Marca d'agua a 45 graus (corpo 60) no meio de 12 linhas de texto corrido; a selecao das linhas 2 a 9 atravessa a marca (esta no fluxo, entre as linhas 5 e 6).
        string[] corrido = [.. Enumerable.Range(0, 12).Select(k => $"Linha{k:D2} de texto corrido do livro")];
        var marca = new List<TrechoNoPdf>();
        for (var k = 0; k < 12; k++)
        {
            marca.Add(new TrechoNoPdf(72, 560 - (k * 20), 12, corrido[k]));
            if (k == 5)
            {
                marca.Add(new TrechoNoPdf(140, 300, 60, "RASCUNHO", 45));
            }
        }

        casos.Add(new CasoInclinado("marca", "marca d'agua a 45 graus (corpo 60) no meio de 12 linhas; selecao das linhas 2 a 9 atravessa a marca",
            marca, Colar(corrido[2], corrido[3], corrido[4], corrido[5]) + "RASCUNHO" + Colar(corrido[6], corrido[7], corrido[8], corrido[9]), 0, 12,
            string.Join(' ', corrido[2..6]) + " RASCUNHO " + string.Join(' ', corrido[6..10])));

        // Texto lateral vertical (90 graus) a 8 pt das linhas horizontais, no mesmo intervalo vertical.
        var margem = new List<TrechoNoPdf>();
        for (var k = 0; k < 6; k++)
        {
            margem.Add(new TrechoNoPdf(100, 500 - (k * 16), 12, $"Corpo{k} do texto ao lado da margem do livro"));
            if (k == 2)
            {
                margem.Add(new TrechoNoPdf(92, 400, 10, "TEXTO LATERAL DA MARGEM", 90));
            }
        }

        casos.Add(new CasoInclinado("margem", "texto lateral vertical (90 graus) colado a 6 linhas horizontais; selecao das linhas 1 a 4 atravessa o texto lateral",
            margem, Colar("Corpo1 do texto ao lado da margem do livro", "Corpo2 do texto ao lado da margem do livro") + "TEXTOLATERALDAMARGEM" + Colar("Corpo3 do texto ao lado da margem do livro", "Corpo4 do texto ao lado da margem do livro"), 0, 12,
            "Corpo1 do texto ao lado da margem do livro Corpo2 do texto ao lado da margem do livro TEXTO LATERAL DA MARGEM Corpo3 do texto ao lado da margem do livro Corpo4 do texto ao lado da margem do livro"));

        // Duas linhas verticais longe uma da outra: nao podem virar um retangulo que cobre o vazio entre elas.
        casos.Add(new CasoInclinado("duasv", "duas linhas verticais (90 graus) a 120 pt uma da outra",
            [new TrechoNoPdf(150, 200, 14, "primeira coluna vertical longa", 90), new TrechoNoPdf(270, 200, 14, "segunda coluna vertical longa", 90)],
            "primeiracolunaverticallongasegundacolunaverticallonga", 90, 14, "primeira coluna vertical longa segunda coluna vertical longa"));

        // Duas linhas inclinadas a 30 graus bem afastadas (nenhum ponto em comum): dois retangulos, nao um que cubra o meio.
        casos.Add(new CasoInclinado("duas30", "duas linhas a 30 graus separadas por 300 pt",
            [new TrechoNoPdf(60, 150, 14, "linha inclinada da esquerda", 30), new TrechoNoPdf(360, 450, 14, "linha inclinada da direita", 30)],
            "linhainclinadadaesquerdalinhainclinadadadireita", 30, 14, "linha inclinada da esquerda linha inclinada da direita"));

        return casos;
    }

    /// <summary>
    /// Linha horizontal seguida, a poucos pontos, de uma linha inclinada a 45 graus: <paramref name="xDaInclinada"/> = onde a inclinada comeca.
    /// </summary>
    public static CasoInclinado Colado(double xDaInclinada) => new(
        "colado", "linha horizontal e linha a 45 graus com a caixa da inclinada a poucos pontos do fim da horizontal",
        [new TrechoNoPdf(60, 400, 14, "linha horizontal de companhia"), new TrechoNoPdf(xDaInclinada, 380, 14, "inclinada colada na outra", 45)],
        "linhahorizontaldecompanhiainclinadacoladanaoutra", 0, 14, "linha horizontal de companhia inclinada colada na outra");

    /// <summary>Uma pagina por caso, todas com o mesmo /Rotate.</summary>
    public static byte[] Pdf(int rotate, IEnumerable<CasoInclinado> casos) =>
        PdfsDeSelecao.Gerar([.. casos.Select(c => new PaginaDeSelecao(Papel, Altura, rotate, c.Trechos))]);
}
