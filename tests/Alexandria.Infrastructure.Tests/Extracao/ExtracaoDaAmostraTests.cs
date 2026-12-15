using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Alexandria.Application.Extracao;
using Alexandria.Domain;
using Alexandria.Infrastructure.Tests.Amostra;
using UglyToad.PdfPig;
using Xunit.Abstractions;

namespace Alexandria.Infrastructure.Tests.Extracao;

/// <summary>
/// E5-1, aceite com livros de verdade: os 16 PDFs da amostra sao COPIADOS para uma pasta temporaria (livros/ e somente leitura, e o hash
/// contra o manifesto e conferido antes e depois), extraidos pelo worker real e classificados. Por livro: todas as paginas, zero U+FFFD,
/// contagem igual a do PdfPig (oraculo independente, so de teste), e a distribuicao das classes. O texto de uma amostra de paginas e comparado
/// com o do PdfPig por PALAVRAS (nunca por <c>page.Text</c>, que concatena sem espacos).
/// </summary>
[Collection(AmostraCollection.Nome)]
public sealed class ExtracaoDaAmostraTests : IDisposable
{
    /// <summary>Paginas amostradas por livro para a comparacao com o PdfPig (espalhadas de ponta a ponta do livro).</summary>
    private const int PaginasAmostradasPorLivro = 12;

    // Tolerancia da comparacao por palavras (medida nos 16 livros, 12 paginas por livro; minimos e agregado medidos em 2026-12-12):
    //  - PDFium em PdfPig (o texto que o app indexa existe no oraculo?): minimo medido 94,6% (os-tres-mosqueteiros), agregado 98,84%. Piso: 92% por livro, 97% agregado.
    //  - PdfPig em PDFium (o que o oraculo ve existe no que o app indexa?): minimo medido 87,0% (os-tres-mosqueteiros), agregado 97,87%. Piso: 85% por livro, 96% agregado.
    //  A assimetria e deliberada: o PdfPig fragmenta palavras de texto justificado ("re ceita", "essenci almente"), cada fragmento e uma "palavra" que o PDFium nao tem;
    //  o PDFium, por sua vez, le titulos com letras espacadas ("c p i t u l o") em letras soltas. As folgas (~2 pontos) absorvem outra amostra de paginas; uma extracao
    //  quebrada (texto fora de ordem nao muda o conjunto, mas texto perdido, trocado ou com ruido derruba a cobertura bem abaixo de 85%) nao passa.
    private const double CoberturaMinimaPdfiumEmPdfPigPorLivro = 0.92;
    private const double CoberturaMinimaPdfPigEmPdfiumPorLivro = 0.85;
    private const double CoberturaMinimaPdfiumEmPdfPigAgregada = 0.97;
    private const double CoberturaMinimaPdfPigEmPdfiumAgregada = 0.96;

    private readonly AmostraFixture _amostra;
    private readonly ITestOutputHelper _saida;
    private readonly RaizTemporaria _raiz = new();

    public ExtracaoDaAmostraTests(AmostraFixture amostra, ITestOutputHelper saida)
    {
        _amostra = amostra;
        _saida = saida;
    }

    public void Dispose() => _raiz.Dispose();

    private sealed record Livro(string Nome, string Copia, int PaginasDoPdfPig, IReadOnlyList<PaginaExtraida> Paginas, ResumoDaExtracao Resumo, TimeSpan Tempo);

    private async Task<List<Livro>> ExtrairTodos()
    {
        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        Directory.CreateDirectory(_raiz.Caminho);
        var cliente = ExecutaveisDeTeste.ClienteReal(TimeSpan.FromSeconds(120));
        var livros = new List<Livro>();

        foreach (var entrada in _amostra.Manifesto.Arquivos)
        {
            var copia = Path.Combine(_raiz.Caminho, entrada.Nome);
            File.Copy(Path.Combine(_amostra.Pasta, entrada.Nome), copia);
            Assert.Equal(entrada.Sha256, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copia))).ToLowerInvariant());

            int paginasDoPdfPig;
            using (var documento = PdfDocument.Open(copia))
            {
                paginasDoPdfPig = documento.NumberOfPages;
            }

            var paginas = new List<PaginaExtraida>();
            var cronometro = Stopwatch.StartNew();
            var r = await cliente.ExtrairAsync(copia, new OpcoesDeExtracao(), (p, ct) =>
            {
                paginas.Add(p);
                return ValueTask.CompletedTask;
            }, CancellationToken.None);
            cronometro.Stop();

            Assert.True(r.Sucesso, $"{entrada.Nome}: {(r.Sucesso ? "" : r.Erro.Codigo.Valor + " " + r.Erro.Mensagem)}");
            livros.Add(new Livro(entrada.Nome, copia, paginasDoPdfPig, paginas, r.Valor, cronometro.Elapsed));
        }

        Assert.Empty(GuardaDaAmostra.Conferir(_amostra.Pasta, _amostra.Manifesto));
        return livros;
    }

    [FatoSeAmostra]
    public async Task Os_16_livros_sao_extraidos_por_completo_sem_U_FFFD_e_com_as_paginas_do_pdf()
    {
        var normalizador = new NormalizadorDeTexto();
        var classificador = new ClassificadorDeTexto(normalizador);
        var total = Stopwatch.StartNew();
        var livros = await ExtrairTodos();

        _saida.WriteLine($"{"livro",-40} {"pag",5} {"bom",5} {"vazia",5} {"susp",5} {"lixo",4} {"falhou",6} {"chars",9} {"imgs",5} {"ms",7} situacao");
        var totais = new int[5];
        foreach (var livro in livros)
        {
            Assert.Equal(ClasseDoPdf.Ok, livro.Resumo.Inspecao.Classe);
            Assert.Equal(livro.PaginasDoPdfPig, livro.Resumo.Inspecao.TotalPaginas);
            Assert.Equal(livro.PaginasDoPdfPig, livro.Paginas.Count);
            Assert.Equal(Enumerable.Range(1, livro.PaginasDoPdfPig), livro.Paginas.Select(p => p.Numero));
            Assert.Equal(livro.Paginas.Count, livro.Resumo.PaginasEntregues);

            var avaliacoes = livro.Paginas.Select(classificador.AvaliarPagina).ToList();
            foreach (var (pagina, avaliacao) in livro.Paginas.Zip(avaliacoes))
            {
                Assert.DoesNotContain('�', pagina.TextoBruto);
                Assert.DoesNotContain('�', avaliacao.TextoNormalizado);
                Assert.Equal(SituacaoDaLeituraDaPagina.Ok, pagina.Situacao);
                Assert.False(pagina.Indicadores.Truncada, $"{livro.Nome} p.{pagina.Numero} truncada");
                Assert.True(SaidaEhValida(avaliacao.TextoNormalizado), $"{livro.Nome} p.{pagina.Numero}");
            }

            var classes = avaliacoes.Select(a => a.Classe).ToList();
            var contagem = new[] { ClasseDaPagina.TextoBom, ClasseDaPagina.Vazia, ClasseDaPagina.SuspeitaDeEscaneada, ClasseDaPagina.Lixo, ClasseDaPagina.Falhou }
                .Select(c => classes.Count(x => x == c)).ToArray();
            for (var i = 0; i < totais.Length; i++)
            {
                totais[i] += contagem[i];
            }

            var situacao = classificador.Classificar(classes);
            _saida.WriteLine(
                $"{livro.Nome,-40} {livro.Paginas.Count,5} {contagem[0],5} {contagem[1],5} {contagem[2],5} {contagem[3],4} {contagem[4],6} "
                + $"{livro.Paginas.Sum(p => (long)p.Indicadores.Caracteres),9} {livro.Paginas.Sum(p => p.Indicadores.Imagens),5} {livro.Tempo.TotalMilliseconds,7:F0} {situacao}");

            Assert.Equal(0, contagem[4]);
            Assert.True(situacao is SituacaoTexto.Ok or SituacaoTexto.Parcial, $"{livro.Nome}: {situacao}");
            Assert.NotEqual(SituacaoTexto.ExtracaoFalhou, situacao);
        }

        _saida.WriteLine($"TOTAL {livros.Count} livros, {livros.Sum(l => l.Paginas.Count)} paginas: bom={totais[0]} vazia={totais[1]} suspeita={totais[2]} lixo={totais[3]} falhou={totais[4]}; tempo total {total.Elapsed.TotalSeconds:F1} s (so extracao: {livros.Sum(l => l.Tempo.TotalSeconds):F1} s)");
        Assert.Equal(16, livros.Count);
        Assert.Equal(0, totais[3]); // nenhum "lixo" falso nos 16: os limiares padrao nao reprovam texto bom
    }

    [FatoSeAmostra]
    public async Task Distribuicao_das_proporcoes_para_calibrar_os_limiares()
    {
        var classificador = new ClassificadorDeTexto(new NormalizadorDeTexto());
        var livros = await ExtrairTodos();
        var l = LimiaresDeClassificacao.Padrao;

        foreach (var livro in livros)
        {
            var boas = livro.Paginas.Select(classificador.AvaliarPagina).Where(a => a.CaracteresVisiveis >= l.MinimoDeCaracteresParaJulgarLixo).ToList();
            var minLetras = boas.Count == 0 ? 1 : boas.Min(a => a.ProporcaoDeLetrasEDigitos);
            var maxControle = boas.Count == 0 ? 0 : boas.Max(a => a.ProporcaoDeControle);
            var maxSubst = boas.Count == 0 ? 0 : boas.Max(a => a.ProporcaoDeSubstituicao);
            var paginaMin = boas.Count == 0 ? 0 : boas.MinBy(a => a.ProporcaoDeLetrasEDigitos)!.Numero;
            _saida.WriteLine($"{livro.Nome,-40} letras_min={minLetras:P1} (p.{paginaMin}) controle_max={maxControle:P2} subst_max={maxSubst:P2}");
            foreach (var lixo in livro.Paginas.Select(classificador.AvaliarPagina).Where(a => a.Classe == ClasseDaPagina.Lixo))
            {
                var bruto = livro.Paginas[lixo.Numero - 1].TextoBruto;
                _saida.WriteLine($"  LIXO p.{lixo.Numero}: visiveis={lixo.CaracteresVisiveis} letras={lixo.ProporcaoDeLetrasEDigitos:P1} ctrl={lixo.ProporcaoDeControle:P1} subst={lixo.ProporcaoDeSubstituicao:P1} :: {Resumir(bruto)}");
            }
        }
    }

    [FatoSeAmostra]
    public async Task Comparacao_por_palavras_com_o_pdfpig_fica_dentro_da_tolerancia()
    {
        // Por que PALAVRAS e por que ha tolerancia (medido na PoC-2 e reconfirmado; numeros nas constantes acima):
        //  - o PDFium junta palavra hifenizada na quebra de linha ("palavra" = "pala-" + "vra", via U+FFFE removido pelo normalizador); o PdfPig entrega "pala-" e "vra";
        //  - cabecalhos, numeracao e capitulares/iniciais sao lidos em ordem e agrupamento diferentes pelos dois motores;
        //  - ligaduras, aspas e travessoes sao trocados pelo normalizador (aplicado aos DOIS lados, para comparar a extracao e nao a normalizacao).
        // Medida: cobertura = |palavras do PDFium presentes no PdfPig| / |palavras do PDFium| (conjuntos, minusculas, so letras e digitos), e a inversa.
        var normalizador = new NormalizadorDeTexto();
        var classificador = new ClassificadorDeTexto(normalizador);
        var livros = await ExtrairTodos();
        long interA = 0, totalA = 0, interB = 0, totalB = 0;

        foreach (var livro in livros)
        {
            var boas = livro.Paginas.Where(p => classificador.AvaliarPagina(p).Classe == ClasseDaPagina.TextoBom).Select(p => p.Numero).ToList();
            var amostradas = Enumerable.Range(0, PaginasAmostradasPorLivro).Select(i => boas[(int)((long)i * (boas.Count - 1) / (PaginasAmostradasPorLivro - 1))]).Distinct().ToList();
            var palavrasPdfium = new HashSet<string>(StringComparer.Ordinal);
            var palavrasPdfPig = new HashSet<string>(StringComparer.Ordinal);

            using (var documento = PdfDocument.Open(livro.Copia))
            {
                foreach (var numero in amostradas)
                {
                    foreach (var palavra in Palavras(normalizador.Normalizar(livro.Paginas[numero - 1].TextoBruto)))
                    {
                        palavrasPdfium.Add(palavra);
                    }

                    var texto = string.Join(' ', documento.GetPage(numero).GetWords().Select(w => w.Text));
                    foreach (var palavra in Palavras(normalizador.Normalizar(texto)))
                    {
                        palavrasPdfPig.Add(palavra);
                    }
                }
            }

            var a = palavrasPdfium.Count(palavrasPdfPig.Contains);
            var b = palavrasPdfPig.Count(palavrasPdfium.Contains);
            var coberturaA = (double)a / palavrasPdfium.Count;
            var coberturaB = (double)b / palavrasPdfPig.Count;
            interA += a;
            totalA += palavrasPdfium.Count;
            interB += b;
            totalB += palavrasPdfPig.Count;
            _saida.WriteLine($"{livro.Nome,-40} paginas={amostradas.Count,2} pdfium={palavrasPdfium.Count,5} pdfpig={palavrasPdfPig.Count,5} cobertura(pdfium em pdfpig)={coberturaA:P1} cobertura(pdfpig em pdfium)={coberturaB:P1}");
            if (Math.Min(coberturaA, coberturaB) < 0.97)
            {
                _saida.WriteLine("  so no PDFium: " + string.Join(' ', palavrasPdfium.Where(p => !palavrasPdfPig.Contains(p)).Take(40)));
                _saida.WriteLine("  so no PdfPig: " + string.Join(' ', palavrasPdfPig.Where(p => !palavrasPdfium.Contains(p)).Take(40)));
            }

            Assert.True(coberturaA >= CoberturaMinimaPdfiumEmPdfPigPorLivro, $"{livro.Nome}: PDFium em PdfPig {coberturaA:P1}");
            Assert.True(coberturaB >= CoberturaMinimaPdfPigEmPdfiumPorLivro, $"{livro.Nome}: PdfPig em PDFium {coberturaB:P1}");
        }

        var agregadaA = (double)interA / totalA;
        var agregadaB = (double)interB / totalB;
        _saida.WriteLine($"AGREGADO cobertura(pdfium em pdfpig)={agregadaA:P2} cobertura(pdfpig em pdfium)={agregadaB:P2}");
        Assert.True(agregadaA >= CoberturaMinimaPdfiumEmPdfPigAgregada, $"agregada {agregadaA:P2}");
        Assert.True(agregadaB >= CoberturaMinimaPdfPigEmPdfiumAgregada, $"agregada inversa {agregadaB:P2}");
    }

    /// <summary>Texto normalizado valido: sem substituto solto, sem nao-caracteres, sem controles, e com a forma NFC.</summary>
    private static bool SaidaEhValida(string texto)
    {
        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (char.IsHighSurrogate(c) && i + 1 < texto.Length && char.IsLowSurrogate(texto[i + 1]))
            {
                i++;
                continue;
            }

            if (char.IsSurrogate(c) || char.IsControl(c) || c is '�' or '￾' or '￿')
            {
                return false;
            }
        }

        return texto.IsNormalized(NormalizationForm.FormC);
    }

    private static string Resumir(string texto) =>
        string.Concat(texto.Take(220).Select(c => c < 32 || c > 126 ? $"<{(int)c:X}>" : c.ToString()));

    /// <summary>Palavras = sequencias de letras e digitos (minusculas); hifen, apostrofo e pontuacao separam ("tomava-se" vira "tomava" e "se", nos dois lados).</summary>
    private static IEnumerable<string> Palavras(string texto)
    {
        var sb = new StringBuilder();
        foreach (var c in texto)
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
            }
            else if (sb.Length > 0)
            {
                yield return sb.ToString();
                sb.Clear();
            }
        }

        if (sb.Length > 0)
        {
            yield return sb.ToString();
        }
    }
}
