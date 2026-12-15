using Alexandria.Application.Busca;

namespace Alexandria.Application.Tests.Busca;

/// <summary>A janela de ~60 caracteres em volta de cada marca do highlight(): marcas corretas, sem corte no meio de par substituto, sem partir palavra.</summary>
public sealed class OcorrenciasNoTextoTests
{
    private const char I = OcorrenciasNoTexto.Inicio;
    private const char F = OcorrenciasNoTexto.Fim;

    private static string Marcar(string texto, params (int Inicio, int Tamanho)[] marcas)
    {
        var sb = new System.Text.StringBuilder();
        var cursor = 0;
        foreach (var (inicio, tamanho) in marcas)
        {
            sb.Append(texto, cursor, inicio - cursor).Append(I).Append(texto, inicio, tamanho).Append(F);
            cursor = inicio + tamanho;
        }

        return sb.Append(texto, cursor, texto.Length - cursor).ToString();
    }

    private static string TextoDaMarca(TrechoMarcado t, int indice) => t.Texto.Substring(t.Marcas[indice].Inicio, t.Marcas[indice].Tamanho);

    [Fact]
    public void Separar_tira_os_marcadores_e_devolve_a_posicao_de_cada_marca()
    {
        var (texto, marcas) = OcorrenciasNoTexto.Separar($"a {I}virtude{F} e {I}amor{F} fim");

        Assert.Equal("a virtude e amor fim", texto);
        Assert.Equal([new MarcaNoTrecho(2, 7), new MarcaNoTrecho(12, 4)], marcas);
        Assert.Equal("virtude", texto.Substring(marcas[0].Inicio, marcas[0].Tamanho));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Separar_vazio_ou_nulo_nao_tem_marcas(string? marcado)
    {
        var (texto, marcas) = OcorrenciasNoTexto.Separar(marcado);

        Assert.Equal(string.Empty, texto);
        Assert.Empty(marcas);
    }

    [Fact]
    public void Separar_ignora_marcadores_soltos_fora_de_par_sem_lancar()
    {
        var (texto, marcas) = OcorrenciasNoTexto.Separar($"{F}a{F} {I}b{I}c{F}{I}{F}d{I}");

        Assert.Equal("a bcd", texto);
        Assert.Equal([new MarcaNoTrecho(3, 1)], marcas); // so "c" (o segundo abre reinicia o inicio); marca vazia e a aberta no fim somem
    }

    [Fact]
    public void Janela_de_texto_curto_devolve_o_texto_inteiro_sem_marcar_que_continua()
    {
        var (texto, marcas) = OcorrenciasNoTexto.Separar($"o {I}amor{F} e a virtude");
        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 0);

        Assert.Equal("o amor e a virtude", trecho.Texto);
        Assert.False(trecho.ComecaNoMeio);
        Assert.False(trecho.TerminaNoMeio);
        Assert.Equal("amor", TextoDaMarca(trecho, trecho.IndiceDaMarcaPrincipal));
    }

    [Fact]
    public void Janela_de_texto_longo_tem_cerca_de_30_caracteres_de_cada_lado_e_a_marca_certa()
    {
        var antes = string.Join(' ', Enumerable.Repeat("palavra", 30));
        var depois = string.Join(' ', Enumerable.Repeat("outra", 30));
        var plano = $"{antes} ALVO {depois}";
        var inicio = antes.Length + 1;
        var (texto, marcas) = OcorrenciasNoTexto.Separar(Marcar(plano, (inicio, 4)));

        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 0);

        Assert.Equal("ALVO", TextoDaMarca(trecho, trecho.IndiceDaMarcaPrincipal));
        Assert.True(trecho.ComecaNoMeio);
        Assert.True(trecho.TerminaNoMeio);
        var folgaAntes = trecho.Marcas[trecho.IndiceDaMarcaPrincipal].Inicio;
        var folgaDepois = trecho.Texto.Length - folgaAntes - 4;
        Assert.InRange(folgaAntes, 20, OcorrenciasNoTexto.ContextoDeCadaLado);
        Assert.InRange(folgaDepois, 20, OcorrenciasNoTexto.ContextoDeCadaLado);
        Assert.Contains(trecho.Texto, plano, StringComparison.Ordinal);
        Assert.False(char.IsWhiteSpace(trecho.Texto[0]));
        Assert.False(char.IsWhiteSpace(trecho.Texto[^1]));
        Assert.Equal(trecho.Texto, trecho.Texto.Trim());
    }

    [Fact]
    public void Janela_nao_parte_palavra_quando_ha_espaco_por_perto()
    {
        var plano = "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx inicio de palavra grande ALVO final de palavras grandes yyyyyyyyyyyyyyyyyyyyyyyyyyyyyyy";
        var (texto, marcas) = OcorrenciasNoTexto.Separar(Marcar(plano, (plano.IndexOf("ALVO", StringComparison.Ordinal), 4)));

        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 0);

        foreach (var palavra in trecho.Texto.Split(' '))
        {
            Assert.Contains(palavra, plano.Split(' '));
        }
    }

    [Fact]
    public void Janela_inclui_a_ocorrencia_inteira_mesmo_maior_que_o_contexto()
    {
        var frase = string.Join(' ', Enumerable.Repeat("palavra", 20)); // 159 caracteres
        var plano = $"antes {frase} depois";
        var (texto, marcas) = OcorrenciasNoTexto.Separar(Marcar(plano, (6, frase.Length)));

        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 0);

        Assert.Equal(frase, TextoDaMarca(trecho, trecho.IndiceDaMarcaPrincipal));
    }

    [Fact]
    public void Outras_ocorrencias_dentro_da_janela_tambem_sao_marcadas_e_a_principal_e_a_pedida()
    {
        var plano = "a virtude e o amor e a virtude de novo";
        var (texto, marcas) = OcorrenciasNoTexto.Separar(Marcar(plano, (2, 7), (14, 4), (23, 7)));

        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 1);

        Assert.Equal(3, trecho.Marcas.Count);
        Assert.Equal(1, trecho.IndiceDaMarcaPrincipal);
        Assert.Equal(["virtude", "amor", "virtude"], trecho.Marcas.Select(m => trecho.Texto.Substring(m.Inicio, m.Tamanho)));
    }

    [Fact]
    public void Ocorrencia_distante_fora_da_janela_nao_aparece_nas_marcas()
    {
        var longe = new string('x', 300);
        var plano = $"ALVO {longe} OUTRA";
        var (texto, marcas) = OcorrenciasNoTexto.Separar(Marcar(plano, (0, 4), (plano.Length - 5, 5)));

        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 0);

        Assert.Single(trecho.Marcas);
        Assert.Equal("ALVO", TextoDaMarca(trecho, 0));
    }

    [Fact]
    public void Marca_vizinha_cortada_pela_borda_fica_cortada_e_dentro_do_texto()
    {
        var meio = new string('y', 25);
        var plano = $"{new string('a', 5)} ALVO {meio} {new string('b', 40)}";
        var vizinha = plano.IndexOf('b', StringComparison.Ordinal);
        var (texto, marcas) = OcorrenciasNoTexto.Separar(Marcar(plano, (6, 4), (vizinha - 12, 5), (vizinha, 40)));

        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 0);

        foreach (var m in trecho.Marcas)
        {
            Assert.InRange(m.Inicio, 0, trecho.Texto.Length);
            Assert.InRange(m.Inicio + m.Tamanho, 1, trecho.Texto.Length);
            Assert.True(m.Tamanho > 0);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Janela_nunca_corta_no_meio_de_um_par_substituto_em_qualquer_alinhamento(int deslocamento)
    {
        var emoji = string.Concat(Enumerable.Repeat("😀", 40)); // 80 unidades UTF-16, sem espaco: forca o corte por caractere
        var plano = $"{new string('a', deslocamento)}{emoji}ALVO{emoji}";
        var (texto, marcas) = OcorrenciasNoTexto.Separar(Marcar(plano, (deslocamento + emoji.Length, 4)));

        var trecho = OcorrenciasNoTexto.Janela(texto, marcas, 0);

        Assert.False(char.IsLowSurrogate(trecho.Texto[0]), "comecou no meio de um par");
        Assert.False(char.IsHighSurrogate(trecho.Texto[^1]), "terminou no meio de um par");
        Assert.Equal("ALVO", TextoDaMarca(trecho, trecho.IndiceDaMarcaPrincipal));
        AssertSemSubstitutosSoltos(trecho.Texto);
    }

    [Fact]
    public void Texto_de_10_mil_caracteres_com_muitas_marcas_gera_janelas_curtas()
    {
        var plano = string.Join(' ', Enumerable.Repeat("abc", 3000));
        var marcas = Enumerable.Range(0, 3000).Select(n => (n * 4, 3)).ToArray();
        var (texto, lidas) = OcorrenciasNoTexto.Separar(Marcar(plano, marcas));

        Assert.Equal(3000, lidas.Count);
        var trecho = OcorrenciasNoTexto.Janela(texto, lidas, 1500);
        Assert.InRange(trecho.Texto.Length, 40, 80);
    }

    private static void AssertSemSubstitutosSoltos(string texto)
    {
        for (var i = 0; i < texto.Length; i++)
        {
            if (char.IsHighSurrogate(texto[i]))
            {
                Assert.True(i + 1 < texto.Length && char.IsLowSurrogate(texto[i + 1]), "substituto alto solto");
                i++;
            }
            else
            {
                Assert.False(char.IsLowSurrogate(texto[i]), "substituto baixo solto");
            }
        }
    }
}
