using System.Security.Cryptography;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Persistencia;
using Alexandria.Infrastructure.Tests.Catalogo;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Infrastructure.Tests.Leitura;

/// <summary>
/// Arquivo alterado (E7-5) com o banco SQLite real, o esquema real, o armazenamento e o registro em avisos\arquivos-alterados.json de verdade, numa raiz
/// temporaria. A conferencia nunca atualiza o registro do livro (book_file) nem o estado da ancora dos destaques.
/// </summary>
public sealed class ArquivoAlteradoNoBancoTests : IDisposable
{
    private readonly AmbienteDeImportacao _amb = new();

    public void Dispose() => _amb.Dispose();

    private ConsultasDeReferenciaDosArquivos Referencias => new(_amb.Fabrica);

    private InspetorDeArquivoDoLivro Inspetor => new(_amb.Armazenamento);

    private RegistroDeArquivosConferidosEmArquivo Registro() => new(_amb.Disco.Pastas.ArquivoDosArquivosAlterados);

    private ConferirArquivoDoLivro Conferir(RegistroDeArquivosConferidosEmArquivo? registro = null) =>
        new(Referencias, Inspetor, registro ?? Registro(), NullLogger<ConferirArquivoDoLivro>.Instance);

    private DispensarAvisoDeArquivoAlterado Dispensar(RegistroDeArquivosConferidosEmArquivo? registro = null) =>
        new(Referencias, registro ?? Registro(), NullLogger<DispensarAvisoDeArquivoAlterado>.Instance);

    private string CaminhoDoPdf(Livro livro) => _amb.Armazenamento.ResolverCaminho(livro.ArquivoRelativo).Valor;

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Todas as colunas de book_file e de highlight do livro, para provar que nada foi tocado.</summary>
    private string RegistroDoBanco()
    {
        using var c = _amb.AbrirBanco();
        var arquivo = c.Colunas("SELECT sha256 || '|' || size_bytes || '|' || file_mtime_utc || '|' || rel_path || '|' || index_state || '|' || updated_at FROM book_file");
        var destaques = c.Colunas("SELECT id || '|' || anchor_status || '|' || anchor_file_hash || '|' || updated_at FROM highlight ORDER BY id");
        return string.Join("\n", arquivo.Concat(destaques));
    }

    private static byte[] OutroConteudoDoMesmoTamanho(string caminho)
    {
        var bytes = File.ReadAllBytes(caminho);
        bytes[^3] ^= 0x55; // dentro do comentario final: continua do mesmo tamanho
        return bytes;
    }

    [Fact]
    public async Task Livro_importado_e_intacto_confere_Nao_com_o_hash_do_banco_mesmo_com_a_data_do_arquivo_diferente_da_registrada()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        File.SetLastWriteTimeUtc(CaminhoDoPdf(livro), DateTime.UtcNow.AddMinutes(1)); // garante a data diferente da registrada (a da importacao)

        var r = (await Conferir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal(ArquivoAlterado.Nao, r.Alterado);
        Assert.Equal(livro.Hash, r.HashAtual); // a data do arquivo (da copia) nao e a registrada (a da importacao): o hash foi calculado e confere
        Assert.False(r.MostrarFaixa);
    }

    [Fact]
    public async Task Arquivo_editado_com_o_mesmo_tamanho_da_Sim_so_pelo_hash_e_nao_toca_o_banco_nem_a_ancora_dos_destaques()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        using (var c = _amb.AbrirBanco())
        {
            Semente.Destaque(c, livro.Id.ToString());
        }

        var antes = RegistroDoBanco();
        var novo = OutroConteudoDoMesmoTamanho(CaminhoDoPdf(livro));
        File.WriteAllBytes(CaminhoDoPdf(livro), novo);

        var r = (await Conferir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal(ArquivoAlterado.Sim, r.Alterado);
        Assert.Equal(Sha(novo), r.HashAtual!.Value.Hex);
        Assert.True(r.MostrarFaixa);
        Assert.Equal(antes, RegistroDoBanco()); // book_file (sha256, tamanho, data, updated_at) e anchor_status intactos
        Assert.NotEqual(livro.Hash.Hex, Sha(novo));
    }

    [Fact]
    public async Task Arquivo_com_tamanho_e_data_iguais_aos_do_registro_e_Nao_sem_ler_o_arquivo_limite_conhecido_da_checagem_barata()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var caminho = CaminhoDoPdf(livro);
        File.WriteAllBytes(caminho, OutroConteudoDoMesmoTamanho(caminho)); // conteudo diferente...
        using (var c = _amb.AbrirBanco())
        {
            var registrada = c.Escalar<string>("SELECT file_mtime_utc FROM book_file")!;
            File.SetLastWriteTimeUtc(caminho, DateTime.Parse(registrada, null, System.Globalization.DateTimeStyles.AdjustToUniversal)); // ...mas tamanho e data como no registro
        }

        var r = (await Conferir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal(ArquivoAlterado.Nao, r.Alterado);
        Assert.Null(r.HashAtual); // nenhum hash foi calculado
    }

    [Fact]
    public async Task Arquivo_trocado_por_outro_de_igual_conteudo_e_data_diferente_e_Nao()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var caminho = CaminhoDoPdf(livro);
        File.WriteAllBytes(caminho, File.ReadAllBytes(caminho)); // reescrito igual (antivirus, sincronizacao, copia)
        File.SetLastWriteTimeUtc(caminho, DateTime.UtcNow.AddDays(10));

        var r = (await Conferir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal(ArquivoAlterado.Nao, r.Alterado);
        Assert.Equal(livro.Hash, r.HashAtual);
    }

    [Fact]
    public async Task Arquivo_ausente_continua_sendo_o_A01_na_abertura_e_NaoConferido_na_conferencia()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        File.Delete(CaminhoDoPdf(livro));
        var abrir = new AbrirLivroParaLeitura(
            _amb.Consultas, new ConsultasDePosicoes(_amb.Fabrica), new ConsultasDeMarcadores(_amb.Fabrica), _amb.Armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance);

        var aberto = await abrir.ExecutarAsync(livro.Id, CancellationToken.None);
        var conferido = (await Conferir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, aberto.Erro.Codigo);
        Assert.Equal(ArquivoAlterado.NaoConferido, conferido.Alterado);
    }

    [Fact]
    public async Task A_abertura_do_livro_com_arquivo_alterado_segue_normal_a_conferencia_e_separada()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        File.WriteAllBytes(CaminhoDoPdf(livro), OutroConteudoDoMesmoTamanho(CaminhoDoPdf(livro)));
        var abrir = new AbrirLivroParaLeitura(
            _amb.Consultas, new ConsultasDePosicoes(_amb.Fabrica), new ConsultasDeMarcadores(_amb.Fabrica), _amb.Armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance);

        var aberto = await abrir.ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(aberto.Sucesso);
        Assert.Equal(livro.Id, aberto.Valor.Livro.Id);
    }

    [Fact]
    public async Task Dispensa_por_versao_sobrevive_a_reabrir_o_registro_e_a_faixa_volta_se_o_arquivo_mudar_de_novo()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        var caminho = CaminhoDoPdf(livro);
        var versao1 = OutroConteudoDoMesmoTamanho(caminho);
        File.WriteAllBytes(caminho, versao1);
        Assert.True((await Conferir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor.MostrarFaixa);

        var dispensa = await Dispensar().ExecutarAsync(livro.Id, new HashSha256(Sha(versao1)), CancellationToken.None);
        var depois = (await Conferir(Registro()).ExecutarAsync(livro.Id, CancellationToken.None)).Valor; // registro novo: le o arquivo de avisos\

        Assert.True(dispensa.Sucesso);
        Assert.Equal(ArquivoAlterado.Sim, depois.Alterado);
        Assert.True(depois.Dispensado);
        Assert.False(depois.MostrarFaixa);

        var versao2 = (byte[])versao1.Clone();
        versao2[^4] ^= 0x33;
        File.WriteAllBytes(caminho, versao2);
        File.SetLastWriteTimeUtc(caminho, DateTime.UtcNow.AddMinutes(5));
        var mudou = (await Conferir(Registro()).ExecutarAsync(livro.Id, CancellationToken.None)).Valor;

        Assert.True(mudou.MostrarFaixa);
        Assert.Equal(Sha(versao2), mudou.HashAtual!.Value.Hex);
    }

    [Fact]
    public async Task Dispensar_livro_removido_ou_inexistente_falha_com_livro_nao_encontrado()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        await _amb.Remover().ExecutarAsync(livro.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);

        var r = await Dispensar().ExecutarAsync(livro.Id, new HashSha256(new string('c', 64)), CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
    }

    // ------------------------------------------------------------- Estante

    private ConsultarEstante Estante(RegistroDeArquivosConferidosEmArquivo registro) =>
        new(_amb.Consultas, NullLogger<ConsultarEstante>.Instance, alterados: new VerificadorDeArquivosAlterados(Referencias, Inspetor, registro));

    [Fact]
    public async Task Estante_marca_PDF_alterado_por_tamanho_na_hora_e_por_conferencia_guardada_so_depois_de_aberto_e_a_dispensa_nao_tira_o_selo()
    {
        var registro = Registro();
        var intacto = await _amb.SemearLivroAsync("Intacto");
        var maior = await _amb.SemearLivroAsync("Maior");
        var igualTamanho = await _amb.SemearLivroAsync("Mesmo tamanho");
        File.AppendAllText(CaminhoDoPdf(maior), "\n% acrescentado\n");
        File.WriteAllBytes(CaminhoDoPdf(igualTamanho), OutroConteudoDoMesmoTamanho(CaminhoDoPdf(igualTamanho)));

        var primeira = (await Estante(registro).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;
        bool Selo(EstadoDaEstante e, Livro l) => e.Livros.Single(x => x.Id == l.Id).PdfAlterado;

        Assert.False(Selo(primeira, intacto));
        Assert.True(Selo(primeira, maior));        // tamanho diferente: prova sem ler o arquivo
        Assert.False(Selo(primeira, igualTamanho)); // mesmo tamanho: so se sabe abrindo (a Estante nunca calcula hash)

        var conferido = (await Conferir(registro).ExecutarAsync(igualTamanho.Id, CancellationToken.None)).Valor; // a abertura do livro
        await Dispensar(registro).ExecutarAsync(igualTamanho.Id, conferido.HashAtual!.Value, CancellationToken.None);
        var segunda = (await Estante(Registro()).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None)).Valor;

        Assert.True(Selo(segunda, igualTamanho));   // o selo dura enquanto o arquivo for diferente, dispensada ou nao a faixa
        Assert.True(Selo(segunda, maior));
        Assert.False(Selo(segunda, intacto));
    }

    [Fact]
    public async Task Estante_apaga_do_arquivo_de_avisos_as_entradas_de_livros_removidos()
    {
        var registro = Registro();
        var fica = await _amb.SemearLivroAsync("Fica");
        var sai = await _amb.SemearLivroAsync("Sai");
        foreach (var livro in new[] { fica, sai })
        {
            File.WriteAllBytes(CaminhoDoPdf(livro), OutroConteudoDoMesmoTamanho(CaminhoDoPdf(livro)));
            var c = (await Conferir(registro).ExecutarAsync(livro.Id, CancellationToken.None)).Valor;
            Assert.True((await Dispensar(registro).ExecutarAsync(livro.Id, c.HashAtual!.Value, CancellationToken.None)).Sucesso);
        }

        await _amb.Remover().ExecutarAsync(sai.Id, ModoRemocao.SoDaBiblioteca, CancellationToken.None);
        await Estante(registro).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);

        var lido = Registro();
        Assert.NotNull(lido.Obter(fica.Id));
        Assert.Null(lido.Obter(sai.Id));
        Assert.DoesNotContain(sai.Id.Valor.ToString("N"), File.ReadAllText(_amb.Disco.Pastas.ArquivoDosArquivosAlterados));
    }

    [Fact]
    public async Task Json_adulterado_nao_derruba_a_conferencia_nem_a_estante_o_aviso_so_volta()
    {
        var livro = await _amb.SemearLivroAsync("Meditações");
        File.WriteAllBytes(CaminhoDoPdf(livro), OutroConteudoDoMesmoTamanho(CaminhoDoPdf(livro)));
        Directory.CreateDirectory(_amb.Disco.Pastas.Avisos);
        File.WriteAllText(_amb.Disco.Pastas.ArquivoDosArquivosAlterados, "{ isto nao e o formato }");

        var r = (await Conferir().ExecutarAsync(livro.Id, CancellationToken.None)).Valor;
        var estante = await Estante(Registro()).ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);

        Assert.True(r.MostrarFaixa);
        Assert.True(estante.Sucesso);
    }
}
