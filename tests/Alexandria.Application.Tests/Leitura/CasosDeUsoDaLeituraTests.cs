using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>Abrir para leitura e salvar a posicao, sobre fakes (o banco de verdade esta em Infrastructure.Tests).</summary>
public sealed class CasosDeUsoDaLeituraTests
{
    private readonly Trilha _trilha = new();
    private readonly BancoFalso _banco;
    private readonly ArmazenamentoFalso _armazenamento;
    private readonly PosicoesFalsas _posicoes = new();
    private readonly MarcadoresFalsos _marcadores = new();
    private readonly RelogioManual _relogio = new();

    public CasosDeUsoDaLeituraTests()
    {
        _banco = new BancoFalso(_trilha);
        _armazenamento = new ArmazenamentoFalso(_trilha);
    }

    private Livro Semear(Livro? livro = null, bool comArquivo = true)
    {
        livro ??= LivrosDeTeste.Novo();
        _banco.Livros.Add(livro);
        if (comArquivo)
        {
            _armazenamento.Biblioteca[livro.ArquivoRelativo] = [1];
        }

        return livro;
    }

    private AbrirLivroParaLeitura Abrir() =>
        new(_banco, _posicoes, _marcadores, _armazenamento, NullLogger<AbrirLivroParaLeitura>.Instance);

    private SalvarPosicao Salvar() =>
        new(new FabricaComPosicoes(_banco, _posicoes), _relogio, NullLogger<SalvarPosicao>.Instance);

    // ---------- abrir para leitura ----------

    [Fact]
    public async Task Abrir_livro_nunca_lido_vem_sem_posicao_e_comeca_na_primeira_pagina()
    {
        var livro = Semear();

        var r = await Abrir().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Same(livro, r.Valor.Livro);
        Assert.Null(r.Valor.PosicaoSalva);
        Assert.False(r.Valor.ReabreDeOndeParou);
        Assert.Equal(PontoDeLeitura.Inicio, r.Valor.PontoDeAbertura);
        Assert.Equal(livro.ArquivoRelativo, r.Valor.CaminhoRelativo);
    }

    [Fact]
    public async Task Abrir_livro_com_posicao_salva_reabre_exatamente_onde_parou()
    {
        var livro = Semear();
        _posicoes.Gravadas[livro.Id] = new PosicaoLeitura(livro.Id, new NumeroPagina(112), 0.375, ModoZoom.ComFator(1.5), _relogio.Agora);

        var r = await Abrir().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Valor.ReabreDeOndeParou);
        Assert.Equal(new PontoDeLeitura(new NumeroPagina(112), 0.375, ModoZoom.ComFator(1.5)), r.Valor.PontoDeAbertura);
    }

    [Fact]
    public async Task Abrir_livro_que_nao_existe_devolve_livro_nao_encontrado()
    {
        var r = await Abrir().ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
    }

    [Fact]
    public async Task Abrir_com_o_pdf_apagado_por_fora_devolve_arquivo_ausente_e_nao_mexe_no_livro()
    {
        var livro = Semear(comArquivo: false);

        var r = await Abrir().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.ArquivoAusente, r.Erro.Codigo);
        Assert.Contains(livro, _banco.Livros);
        Assert.Empty(_posicoes.Gravadas);
    }

    [Fact]
    public async Task Abrir_com_o_banco_recusando_a_leitura_devolve_falha_ao_ler()
    {
        var livro = Semear();
        _posicoes.FalharAoLer = true;

        var r = await Abrir().ExecutarAsync(livro.Id, CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, r.Erro.Codigo);
    }

    [Fact]
    public async Task Abrir_ja_cancelado_lanca_cancelamento()
    {
        var livro = Semear();
        using var cancelado = new CancellationTokenSource();
        await cancelado.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Abrir().ExecutarAsync(livro.Id, cancelado.Token));
    }

    // ---------- salvar posicao ----------

    [Fact]
    public async Task Salvar_grava_a_posicao_na_transacao_com_o_instante_do_relogio()
    {
        var livro = Semear();

        var r = await Salvar().ExecutarAsync(livro.Id, PontosDeTeste.Ponto(112, 0.4, zoom: 2.0), CancellationToken.None);

        Assert.True(r.Sucesso);
        var gravada = _posicoes.Gravadas[livro.Id];
        Assert.Equal(112, gravada.Pagina.Valor);
        Assert.Equal(0.4, gravada.FracaoDaPagina);
        Assert.Equal(2.0, gravada.Zoom.Fator);
        Assert.Equal(_relogio.Agora, gravada.AtualizadaEm);
        Assert.Equal(1, _posicoes.Confirmacoes);
    }

    [Fact]
    public async Task Salvar_com_o_relogio_antes_da_importacao_sobe_last_read_ate_a_data_de_importacao()
    {
        var livro = Semear(LivrosDeTeste.Novo(importadoEm: _relogio.Agora.AddDays(1))); // o relogio do PC voltou

        var r = await Salvar().ExecutarAsync(livro.Id, PontosDeTeste.Ponto(3), CancellationToken.None);

        Assert.True(r.Sucesso);
        Assert.Equal(livro.ImportadoEm, _posicoes.Gravadas[livro.Id].AtualizadaEm);
    }

    [Fact]
    public async Task Salvar_livro_removido_enquanto_lia_devolve_livro_nao_encontrado_e_nao_grava()
    {
        var r = await Salvar().ExecutarAsync(LivroId.Novo(DateTimeOffset.UnixEpoch), PontosDeTeste.Ponto(1), CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, r.Erro.Codigo);
        Assert.Empty(_posicoes.Gravadas);
    }

    [Fact]
    public async Task Salvar_pagina_alem_do_total_e_recusado_e_nada_e_gravado()
    {
        var livro = Semear(LivrosDeTeste.Novo(totalPaginas: 340));

        var r = await Salvar().ExecutarAsync(livro.Id, PontosDeTeste.Ponto(341), CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Leitor.PosicaoInvalida, r.Erro.Codigo);
        Assert.Empty(_posicoes.Gravadas);
    }

    [Fact]
    public async Task Salvar_na_ultima_pagina_vale()
    {
        var livro = Semear(LivrosDeTeste.Novo(totalPaginas: 340));

        Assert.True((await Salvar().ExecutarAsync(livro.Id, PontosDeTeste.Ponto(340, 1), CancellationToken.None)).Sucesso);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Salvar_com_o_banco_recusando_devolve_falha_ao_gravar_e_nada_e_gravado(bool aoConfirmar)
    {
        var livro = Semear();
        _posicoes.FalharAoGravar = !aoConfirmar;
        _posicoes.FalharAoConfirmar = aoConfirmar;

        var r = await Salvar().ExecutarAsync(livro.Id, PontosDeTeste.Ponto(5), CancellationToken.None);

        Assert.True(r.Falhou);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoGravar, r.Erro.Codigo);
        Assert.Empty(_posicoes.Gravadas);
    }

    [Fact]
    public void Ponto_de_leitura_recusa_fracao_fora_de_0_a_1()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PontosDeTeste.Ponto(1, 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => PontosDeTeste.Ponto(1, -0.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => PontosDeTeste.Ponto(1, double.NaN));
    }
}
