using System.Windows;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// Geometria da estante de madeira, so numeros (ESTANTE-MADEIRA.md secao 3). Nada de WPF alem de <see cref="Rect"/>, para
/// ser testada sem tela. Medidas em DIP; y = 0 no topo do painel (onde fica o cabecalho de 32).
/// Com moldura (janela de 1200 ou mais): cornija, lira de cada lado, postes e hera; primeira capa em x = 100.
/// Compacto (abaixo de 1200): so tabuas e base, primeira capa em x = 32, primeira fileira em y = 40.
/// </summary>
public sealed class GeometriaDaEstante
{
    /// <summary>
    /// Largura da COLUNA: a maior capa (132). A capa em si tem 100 a 132 (a imagem da pagina) ou 120 (desenhada), alinhada a esquerda da coluna; a legenda tem 120
    /// (CAPA-DO-LIVRO 2.2). Coluna 132 + vao minimo 40 = passo de 172, o mesmo de antes (120 + 52).
    /// </summary>
    public const double LarguraDaCapa = 132;
    public const double LarguraDaLegenda = 120;
    public const double LarguraDaCapaDesenhada = 120;
    public const double AlturaDaCapa = 168;
    public const double VaoEntreColunas = 40;
    public const double PassoDaColuna = LarguraDaCapa + VaoEntreColunas;

    /// <summary>Altura fixa de cada andar: 16 + 168 - 4 + 20 + 12 + 72.</summary>
    public const double PassoDaFileira = 284;

    public const double AlturaDoCabecalho = 32;
    public const double AlturaDaCornija = 20;
    public const double AlturaDaTabua = 20;
    public const double AlturaDaBase = 30;
    public const double RespiroSobreACapa = 16;

    /// <summary>A capa invade 4 px da face de cima da tabua: fica "sobre" ela.</summary>
    public const double SobreposicaoNaTabua = 4;

    public const double DistanciaDaLegenda = 28;
    public const double AlturaDaLegenda = 72;
    public const double AlturaDoItem = AlturaDaCapa + DistanciaDaLegenda + AlturaDaLegenda;

    public const double LarguraDaLira = 80;
    public const double AlturaDaLira = 188;
    public const double XDoPrimeiroPoste = 80;
    public const double FolgaDaLira = 8;
    public const double LarguraDaMargemDaMoldura = 12 + LarguraDaLira + FolgaDaLira; // 100: lira + folga ate a 1a capa

    /// <summary>Janela com menos que isto perde a moldura (opcao B do design).</summary>
    public const double LarguraDaMoldura = 1200;

    private GeometriaDaEstante(bool comMoldura, int colunas, int itens)
    {
        ComMoldura = comMoldura;
        Colunas = colunas;
        ColunasUsadas = Math.Min(colunas, itens);
        Fileiras = itens == 0 ? 0 : (itens + colunas - 1) / colunas;

        XDaLiraEsquerda = 12;
        X0 = comMoldura ? LarguraDaMargemDaMoldura : 32;
        FimDasCapas = X0 + ColunasUsadas * PassoDaColuna - VaoEntreColunas;
        XDaLiraDireita = FimDasCapas + FolgaDaLira;
        Esquerda = comMoldura ? XDaLiraEsquerda - 8 : 24;
        Direita = comMoldura ? XDaLiraDireita + LarguraDaLira + 8 : FimDasCapas + 8;
        Topo0 = AlturaDoCabecalho + 8 + (comMoldura ? 32 + AlturaDaCornija : 0);
        YDaBase = Topo0 + Fileiras * PassoDaFileira + 32;
        Altura = itens == 0 ? 0 : YDaBase + 70;
    }

    public bool ComMoldura { get; }

    public int Colunas { get; }

    /// <summary>Colunas da fileira mais cheia: a estante abraca so elas, a sobra da janela fica como parede.</summary>
    public int ColunasUsadas { get; }

    public int Fileiras { get; }

    public double X0 { get; }

    public double FimDasCapas { get; }

    public double XDaLiraEsquerda { get; }

    public double XDaLiraDireita { get; }

    public double XDoPosteEsquerdo => XDoPrimeiroPoste;

    public double Esquerda { get; }

    public double Direita { get; }

    /// <summary>y de "t" da fileira 0 (a cornija termina aqui).</summary>
    public double Topo0 { get; }

    public double YDaCornija => Topo0 - AlturaDaCornija;

    public double YDaBase { get; }

    public double Altura { get; }

    /// <summary>Colunas de n: <c>piso((L - 200 + 52) / 172)</c> com liras, <c>piso((L - 64 + 52) / 172)</c> no compacto; no minimo 1.</summary>
    public static int CalcularColunas(double larguraUtil, bool compacto)
    {
        if (double.IsNaN(larguraUtil) || double.IsInfinity(larguraUtil))
        {
            return 1;
        }

        var margens = compacto ? 64 : 200;
        return Math.Max(1, (int)Math.Floor((larguraUtil - margens + VaoEntreColunas) / PassoDaColuna));
    }

    public static GeometriaDaEstante Calcular(double larguraUtil, int itens, bool compacto) =>
        new(!compacto, CalcularColunas(larguraUtil, compacto), Math.Max(0, itens));

    public double TopoDaFileira(int fileira) => Topo0 + fileira * PassoDaFileira;

    /// <summary>y da face de cima da tabua da fileira: t + 180.</summary>
    public double YDaTabua(int fileira) => TopoDaFileira(fileira) + RespiroSobreACapa + AlturaDaCapa - SobreposicaoNaTabua;

    /// <summary>y do titulo da legenda: t + 212.</summary>
    public double YDaLegenda(int fileira) => YDaTabua(fileira) + AlturaDaTabua + 12;

    public (int Fileira, int Coluna) PosicaoDe(int indice) => (indice / Colunas, indice % Colunas);

    /// <summary>A COLUNA da capa (132 x 168). A capa real, mais estreita, fica a esquerda dela: use <see cref="Capa(int, double)"/> com a largura dela.</summary>
    public Rect Capa(int indice) => Capa(indice, LarguraDaCapa);

    /// <summary>A capa de largura <paramref name="largura"/> (100 a 132; 120 a desenhada), alinhada a esquerda da coluna.</summary>
    public Rect Capa(int indice, double largura)
    {
        var (fileira, coluna) = PosicaoDe(indice);
        return new Rect(X0 + coluna * PassoDaColuna, TopoDaFileira(fileira) + RespiroSobreACapa, largura, AlturaDaCapa);
    }

    /// <summary>Coluna mais a legenda: 132 x 268 (168 + 28 + 72); a legenda mora nos 120 da esquerda.</summary>
    public Rect Item(int indice)
    {
        var capa = Capa(indice);
        return new Rect(capa.X, capa.Y, LarguraDaCapa, AlturaDoItem);
    }
}

/// <summary>
/// A estante vazia como movel inteiro (ESTANTE-MADEIRA.md secao 3): um andar sem livros, centrado na area de conteudo, com a
/// mensagem dentro do vao. Medidas em DIP, relativas ao canto de cima e a esquerda da area de conteudo.
/// </summary>
public sealed class GeometriaDaEstanteVazia
{
    public const double AlturaDoVao = 232;
    public const double AlturaDaMensagem = 200;
    public const double LarguraMaximaDoVao = 560;

    private GeometriaDaEstanteVazia(double largura, double altura, bool compacto)
    {
        ComMoldura = !compacto;
        var vao = Math.Clamp(largura - (ComMoldura ? 208 : 64), 160, LarguraMaximaDoVao);
        var larguraDoMovel = vao + (ComMoldura ? 2 * (GeometriaDaEstante.LarguraDaLira + GeometriaDaEstante.FolgaDaLira + 12) : 64);
        X = Math.Max(0, Math.Round((largura - larguraDoMovel) / 2));

        // O movel (hera ate base) mede 366; sem espaco, a hera comeca no topo.
        TopoDaCornija = Math.Max(32, Math.Round(altura / 2) - 183 + 32);
        var yInterno = TopoDaCornija + GeometriaDaEstante.AlturaDaCornija;
        XDoVao = X + (ComMoldura ? GeometriaDaEstante.LarguraDaMargemDaMoldura : 32);
        Vao = new Rect(XDoVao, yInterno, vao, AlturaDoVao);
        Mensagem = new Rect(XDoVao, yInterno + 16, vao, AlturaDaMensagem);
        YDaTabua = yInterno + AlturaDoVao;
        YDaBase = YDaTabua + GeometriaDaEstante.AlturaDaTabua + 32;
        Esquerda = X + (ComMoldura ? 4 : 24);
        Direita = X + larguraDoMovel - (ComMoldura ? 4 : 24);
        XDaLiraEsquerda = X + 12;
        XDaLiraDireita = XDoVao + vao + GeometriaDaEstante.FolgaDaLira;
        YDaLira = YDaTabua + GeometriaDaEstante.SobreposicaoNaTabua - GeometriaDaEstante.AlturaDaLira;
        YDoPosteDeCima = yInterno - 2;
        AlturaDoPosteDeCima = YDaLira - yInterno + 8;
        YDoPosteDeBaixo = YDaTabua + GeometriaDaEstante.AlturaDaTabua - 2;
        AlturaDoPosteDeBaixo = YDaBase - YDaTabua - GeometriaDaEstante.AlturaDaTabua + 4;
        XDoPosteEsquerdo = XDaLiraEsquerda + GeometriaDaEstante.XDoPrimeiroPoste - 12;
        LarguraDoMovel = larguraDoMovel;
        AlturaDoMovel = YDaBase + GeometriaDaEstante.AlturaDaBase;
    }

    public bool ComMoldura { get; }

    public double X { get; }

    public double LarguraDoMovel { get; }

    public double AlturaDoMovel { get; }

    public double TopoDaCornija { get; }

    public double XDoVao { get; }

    /// <summary>O vao inteiro, 232 de altura, entre a cornija e a tabua.</summary>
    public Rect Vao { get; }

    /// <summary>A caixa da mensagem (alvo tracejado), 200 de altura, 16 abaixo da cornija.</summary>
    public Rect Mensagem { get; }

    public double YDaTabua { get; }

    public double YDaBase { get; }

    public double Esquerda { get; }

    public double Direita { get; }

    public double XDaLiraEsquerda { get; }

    public double XDaLiraDireita { get; }

    public double YDaLira { get; }

    public double XDoPosteEsquerdo { get; }

    public double YDoPosteDeCima { get; }

    public double AlturaDoPosteDeCima { get; }

    public double YDoPosteDeBaixo { get; }

    public double AlturaDoPosteDeBaixo { get; }

    public static GeometriaDaEstanteVazia Calcular(double larguraUtil, double alturaUtil, bool compacto) =>
        new(double.IsFinite(larguraUtil) ? larguraUtil : 1024, double.IsFinite(alturaUtil) ? alturaUtil : 600, compacto);
}
