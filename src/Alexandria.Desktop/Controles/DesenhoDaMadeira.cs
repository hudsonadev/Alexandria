using System.Windows;
using System.Windows.Media;

namespace Alexandria.Desktop.Controles;

/// <summary>
/// As pecas da estante, desenhadas num <see cref="DrawingContext"/> (ESTANTE-MADEIRA.md secao 3). Nenhum UIElement: o painel e o
/// movel vazio pintam tudo no OnRender. O lado direito e o espelho exato do esquerdo (ScaleTransform -1 em torno do centro da peca).
/// </summary>
public static class DesenhoDaMadeira
{
    private static ImagensDaMadeira Imagens => ImagensDaMadeira.Instancia;

    /// <summary>Tabua (ou cornija) de largura total: sombra na parede, miolo em ladrilho e as duas pontas (a esquerda espelhada).</summary>
    public static void Tabua(DrawingContext dc, double esquerda, double direita, double y, bool cornija)
    {
        SombraNaParede(dc, esquerda + 4, y + GeometriaDaEstante.AlturaDaTabua, direita - esquerda - 8, 14);
        Ladrilhar(dc, cornija ? Imagens.CornijaLadrilho : Imagens.TabuaLadrilho, esquerda + 30, y, direita - esquerda - 60, GeometriaDaEstante.AlturaDaTabua);
        Espelhado(dc, esquerda, 56, () => dc.DrawImage(Imagens.TabuaPonta, new Rect(esquerda, y, 56, GeometriaDaEstante.AlturaDaTabua)));
        dc.DrawImage(Imagens.TabuaPonta, new Rect(direita - 56, y, 56, GeometriaDaEstante.AlturaDaTabua));
    }

    /// <summary>Base grossa do fim da estante, com a sombra de 18 px por baixo.</summary>
    public static void Base(DrawingContext dc, double esquerda, double direita, double y)
    {
        SombraNaParede(dc, esquerda + 4, y + GeometriaDaEstante.AlturaDaBase, direita - esquerda - 8, 18);
        Ladrilhar(dc, Imagens.BaseLadrilho, esquerda + 16, y, direita - esquerda - 32, GeometriaDaEstante.AlturaDaBase);
        dc.DrawImage(Imagens.BasePonta, new Rect(esquerda, y, 16, GeometriaDaEstante.AlturaDaBase));
        Espelhado(dc, direita - 16, 16, () => dc.DrawImage(Imagens.BasePonta, new Rect(direita - 16, y, 16, GeometriaDaEstante.AlturaDaBase)));
    }

    public static void Lira(DrawingContext dc, double x, double y, bool direita)
    {
        var retangulo = new Rect(x, y, GeometriaDaEstante.LarguraDaLira, GeometriaDaEstante.AlturaDaLira);
        if (direita)
        {
            Espelhado(dc, x, GeometriaDaEstante.LarguraDaLira, () => dc.DrawImage(Imagens.Lira, retangulo));
        }
        else
        {
            dc.DrawImage(Imagens.Lira, retangulo);
        }
    }

    public static void Poste(DrawingContext dc, double x, double y, double altura, bool direita)
    {
        if (altura <= 0)
        {
            return;
        }

        if (direita)
        {
            Espelhado(dc, x, 13, () => Ladrilhar(dc, Imagens.PosteLadrilho, x, y, 13, altura));
        }
        else
        {
            Ladrilhar(dc, Imagens.PosteLadrilho, x, y, 13, altura);
        }
    }

    public static void HeraDeCima(DrawingContext dc, double x, double y) =>
        dc.DrawImage(Imagens.HeraAlto, new Rect(x, y, 200, 186));

    public static void HeraDeBaixo(DrawingContext dc, double x, double y) =>
        dc.DrawImage(Imagens.HeraBaixo, new Rect(x, y, 168, 123));

    /// <summary>Sombra de contato sob a capa: (largura da capa + 32) x 40 em (capaX - 16, capaY + 148); 152 x 40 na capa desenhada de 120 (CAPA-DO-LIVRO 2.2).</summary>
    public static void SombraDeContato(DrawingContext dc, Rect capa) =>
        dc.DrawImage(Imagens.SombraDaCapa, new Rect(capa.X - 16, capa.Y + 148, capa.Width + 32, 40));

    private static void SombraNaParede(DrawingContext dc, double x, double y, double largura, double altura)
    {
        if (largura > 0)
        {
            dc.DrawRectangle(Imagens.SombraDeParede, null, new Rect(x, y, largura, altura));
        }
    }

    /// <summary>Preenche com o ladrilho alinhando a textura ao canto (x, y) da peca, para ela nao "andar".</summary>
    private static void Ladrilhar(DrawingContext dc, Brush ladrilho, double x, double y, double largura, double altura)
    {
        if (largura <= 0 || altura <= 0)
        {
            return;
        }

        dc.PushTransform(new TranslateTransform(x, y));
        dc.DrawRectangle(ladrilho, null, new Rect(0, 0, largura, altura));
        dc.Pop();
    }

    /// <summary>Espelha em torno do centro da faixa [x, x + largura] e roda a acao de desenho.</summary>
    private static void Espelhado(DrawingContext dc, double x, double largura, Action desenhar)
    {
        dc.PushTransform(new MatrixTransform(-1, 0, 0, 1, 2 * x + largura, 0));
        desenhar();
        dc.Pop();
    }
}
