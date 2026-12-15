using Alexandria.Application.Armazenamento;
using Alexandria.Application.Catalogo;
using Alexandria.Application.Erros;
using Alexandria.Application.Leitura;
using Alexandria.Application.Persistencia;
using Alexandria.Application.Tests.Catalogo;
using Alexandria.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Application.Tests.Leitura;

/// <summary>Referencia dos arquivos em memoria (o que o banco registrou na importacao).</summary>
internal sealed class ReferenciasFalsas : IConsultasDeReferenciaDosArquivos
{
    public List<ReferenciaDoArquivo> Itens { get; } = [];

    public bool Falha { get; set; }

    public Task<ReferenciaDoArquivo?> ObterAsync(LivroId id, CancellationToken ct) =>
        Falha ? throw new FalhaDePersistenciaException("falha", null) : Task.FromResult(Itens.FirstOrDefault(r => r.Id == id));

    public Task<IReadOnlyList<ReferenciaDoArquivo>> ListarAsync(CancellationToken ct) =>
        Falha ? throw new FalhaDePersistenciaException("falha", null) : Task.FromResult<IReadOnlyList<ReferenciaDoArquivo>>(Itens.ToList());
}

/// <summary>Arquivos em memoria: cada caminho tem uma medida e um hash; contam as chamadas e podem bloquear o hash ate o teste liberar.</summary>
internal sealed class InspetorFalso : IInspetorDeArquivoDoLivro
{
    public Dictionary<string, ObservacaoDoArquivo?> Medidas { get; } = new();

    public Dictionary<string, HashSha256> Hashes { get; } = new();

    public int ChamadasDeObservar { get; private set; }

    public int ChamadasDeHash { get; private set; }

    public bool HashFalha { get; set; }

    /// <summary>Se definido, o hash espera esta tarefa (e o token) antes de responder: simula um PDF grande.</summary>
    public TaskCompletionSource? Portao { get; set; }

    /// <summary>Roda depois de o hash ser calculado e antes de a conferencia olhar o arquivo de novo (simula o arquivo mudando durante a leitura).</summary>
    public Action<string>? AoCalcular { get; set; }

    public ObservacaoDoArquivo? Observar(string caminhoRelativo)
    {
        ChamadasDeObservar++;
        return Medidas.TryGetValue(caminhoRelativo, out var medida) ? medida : null;
    }

    public async Task<Resultado<HashSha256>> CalcularHashAsync(string caminhoRelativo, CancellationToken ct)
    {
        ChamadasDeHash++;
        if (Portao is { } portao)
        {
            await portao.Task.WaitAsync(ct);
        }

        ct.ThrowIfCancellationRequested();
        AoCalcular?.Invoke(caminhoRelativo);
        return HashFalha || !Hashes.TryGetValue(caminhoRelativo, out var hash)
            ? Resultado<HashSha256>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Armazenamento.FalhaDeEscrita))
            : Resultado<HashSha256>.Ok(hash);
    }
}

/// <summary>O registro local em memoria, com falha de gravacao opcional.</summary>
internal sealed class RegistroFalso : IRegistroDeArquivosConferidos
{
    public Dictionary<LivroId, ConferenciaGuardada> Entradas { get; } = new();

    public bool GravacaoFalha { get; set; }

    public int Conferencias { get; private set; }

    public List<IReadOnlyCollection<LivroId>> LimpezasPedidas { get; } = [];

    public ConferenciaGuardada? Obter(LivroId livro) => Entradas.GetValueOrDefault(livro);

    public bool GuardarConferencia(LivroId livro, ObservacaoDoArquivo arquivo, HashSha256 hash)
    {
        Conferencias++;
        Entradas[livro] = new ConferenciaGuardada(livro, arquivo, hash, Entradas.GetValueOrDefault(livro)?.DispensadoParaOHash);
        return !GravacaoFalha;
    }

    public bool GuardarDispensa(LivroId livro, HashSha256 versaoDoArquivo)
    {
        if (GravacaoFalha)
        {
            return false;
        }

        var atual = Entradas.GetValueOrDefault(livro);
        Entradas[livro] = new ConferenciaGuardada(livro, atual?.Arquivo ?? new ObservacaoDoArquivo(1, DateTimeOffset.UnixEpoch), atual?.HashObservado ?? versaoDoArquivo, versaoDoArquivo);
        return true;
    }

    public int RemoverOrfaos(IReadOnlyCollection<LivroId> livrosExistentes)
    {
        LimpezasPedidas.Add(livrosExistentes);
        var orfas = Entradas.Keys.Where(k => !livrosExistentes.Contains(k)).ToList();
        orfas.ForEach(k => Entradas.Remove(k));
        return orfas.Count;
    }
}

/// <summary>Conferencia do arquivo (tamanho, data, hash em segundo plano) e dispensa por versao do arquivo (E7-5).</summary>
public sealed class ArquivoAlteradoTests
{
    private const string Caminho = "livros/019b1c2e-0000-7000-8000-000000000001/a.pdf";
    private static readonly DateTimeOffset Importado = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly HashSha256 HashImportado = Hash('a');
    private static readonly HashSha256 HashNovo = Hash('b');
    private static readonly HashSha256 HashOutro = Hash('c');

    private readonly ReferenciasFalsas _referencias = new();
    private readonly InspetorFalso _arquivos = new();
    private readonly RegistroFalso _registro = new();
    private readonly LivroId _livro = LivroId.Novo(Importado);

    public ArquivoAlteradoTests()
    {
        _referencias.Itens.Add(new ReferenciaDoArquivo(_livro, Caminho, 1000, HashImportado, Importado));
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1000, Importado);
        _arquivos.Hashes[Caminho] = HashImportado;
    }

    private static HashSha256 Hash(char c) => new(new string(c, 64));

    private ConferirArquivoDoLivro Conferir() => new(_referencias, _arquivos, _registro, NullLogger<ConferirArquivoDoLivro>.Instance);

    private DispensarAvisoDeArquivoAlterado Dispensar() => new(_referencias, _registro, NullLogger<DispensarAvisoDeArquivoAlterado>.Instance);

    private async Task<ResultadoDaConferencia> Conferido()
    {
        var r = await Conferir().ExecutarAsync(_livro, CancellationToken.None);
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Codigo.Valor);
        return r.Valor;
    }

    // ------------------------------------------------------------- tamanho e data

    [Fact]
    public async Task Tamanho_e_data_iguais_ao_registro_e_Nao_sem_calcular_hash()
    {
        var r = await Conferido();

        Assert.Equal(ArquivoAlterado.Nao, r.Alterado);
        Assert.False(r.MostrarFaixa);
        Assert.Equal(0, _arquivos.ChamadasDeHash);
        Assert.Equal(0, _registro.Conferencias);
    }

    [Fact]
    public async Task Tamanho_diferente_calcula_o_hash_e_diz_Sim_quando_o_conteudo_difere()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado);
        _arquivos.Hashes[Caminho] = HashNovo;

        var r = await Conferido();

        Assert.Equal(ArquivoAlterado.Sim, r.Alterado);
        Assert.Equal(HashNovo, r.HashAtual);
        Assert.True(r.MostrarFaixa);
        Assert.Equal(1, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task Tamanho_igual_e_data_diferente_calcula_o_hash_e_diz_Sim_se_o_conteudo_difere()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1000, Importado.AddDays(3));
        _arquivos.Hashes[Caminho] = HashNovo;

        var r = await Conferido();

        Assert.Equal(ArquivoAlterado.Sim, r.Alterado);
        Assert.Equal(1, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task Arquivo_trocado_por_outro_de_mesmo_conteudo_e_data_diferente_e_Nao_e_nao_aparece_faixa()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1000, Importado.AddHours(5));
        _arquivos.Hashes[Caminho] = HashImportado;

        var r = await Conferido();

        Assert.Equal(ArquivoAlterado.Nao, r.Alterado);
        Assert.Equal(HashImportado, r.HashAtual);
        Assert.False(r.MostrarFaixa);
        Assert.Equal(1, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task So_a_data_e_so_o_tamanho_nao_bastam_para_dizer_Sim_sem_o_hash()
    {
        // Mutacao pedida: "comparar so o tamanho". Com tamanho igual e data diferente o resultado depende do hash, que aqui e igual: Nao.
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1000, Importado.AddHours(1));

        var mesmoTamanho = await Conferido();

        Assert.Equal(ArquivoAlterado.Nao, mesmoTamanho.Alterado);
        Assert.Equal(1, _arquivos.ChamadasDeHash); // a data diferente FOI olhada: so o tamanho nao decide quando calcular

        // E com a data igual mas tamanho diferente tambem se calcula o hash (a data nao basta para dispensar o calculo).
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(999, Importado);
        _arquivos.Hashes[Caminho] = HashNovo;
        var outroTamanho = await Conferido();
        Assert.Equal(ArquivoAlterado.Sim, outroTamanho.Alterado);
        Assert.Equal(2, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task Arquivo_ausente_nao_e_falha_nem_calcula_hash_o_A01_continua_sendo_dele()
    {
        _arquivos.Medidas[Caminho] = null;

        var r = await Conferido();

        Assert.Equal(ArquivoAlterado.NaoConferido, r.Alterado);
        Assert.False(r.MostrarFaixa);
        Assert.Equal(0, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task Hash_que_nao_pode_ser_lido_e_NaoConferido_e_nada_e_guardado()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado);
        _arquivos.HashFalha = true;

        var r = await Conferido();

        Assert.Equal(ArquivoAlterado.NaoConferido, r.Alterado);
        Assert.Empty(_registro.Entradas);
    }

    [Fact]
    public async Task Arquivo_que_muda_durante_a_leitura_nao_e_afirmado_nem_guardado()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado);
        _arquivos.Hashes[Caminho] = HashNovo;
        _arquivos.AoCalcular = c => _arquivos.Medidas[c] = new ObservacaoDoArquivo(1300, Importado.AddSeconds(2));

        var r = await Conferido();

        Assert.Equal(ArquivoAlterado.NaoConferido, r.Alterado);
        Assert.Empty(_registro.Entradas);
    }

    [Fact]
    public async Task Livro_inexistente_falha_com_livro_nao_encontrado_e_banco_que_recusa_falha_ao_ler()
    {
        var sem = await Conferir().ExecutarAsync(LivroId.Novo(Importado), CancellationToken.None);
        _referencias.Falha = true;
        var banco = await Conferir().ExecutarAsync(_livro, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, sem.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, banco.Erro.Codigo);
    }

    // ------------------------------------------------------------- memoria da conferencia

    [Fact]
    public async Task A_segunda_abertura_com_o_mesmo_tamanho_e_data_reaproveita_o_hash_guardado_sem_ler_o_arquivo()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(1));
        _arquivos.Hashes[Caminho] = HashNovo;

        var primeira = await Conferido();
        var segunda = await Conferido();

        Assert.Equal(ArquivoAlterado.Sim, primeira.Alterado);
        Assert.Equal(ArquivoAlterado.Sim, segunda.Alterado);
        Assert.Equal(1, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task Se_o_arquivo_muda_de_novo_o_hash_e_recalculado()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(1));
        _arquivos.Hashes[Caminho] = HashNovo;
        await Conferido();

        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(2));
        _arquivos.Hashes[Caminho] = HashOutro;
        var r = await Conferido();

        Assert.Equal(HashOutro, r.HashAtual);
        Assert.Equal(2, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task O_registro_do_livro_nao_e_tocado_so_a_memoria_local_e_a_dispensa_nao_toca_o_banco()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(1));
        _arquivos.Hashes[Caminho] = HashNovo;
        var antes = _referencias.Itens.Single();

        await Conferido();
        await Dispensar().ExecutarAsync(_livro, HashNovo, CancellationToken.None);

        Assert.Same(antes, _referencias.Itens.Single()); // a interface so le o banco: nao ha como atualizar o registro
        Assert.Equal(HashImportado, _referencias.Itens.Single().Hash);
    }

    // ------------------------------------------------------------- cancelamento e segundo plano

    [Fact]
    public async Task Token_ja_cancelado_lanca_antes_de_olhar_qualquer_coisa()
    {
        using var cancelar = new CancellationTokenSource();
        await cancelar.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Conferir().ExecutarAsync(_livro, cancelar.Token));

        Assert.Equal(0, _arquivos.ChamadasDeObservar);
    }

    [Fact]
    public async Task Cancelar_durante_o_hash_interrompe_sem_guardar_nada()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado);
        _arquivos.Hashes[Caminho] = HashNovo;
        _arquivos.Portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancelar = new CancellationTokenSource();

        var tarefa = Conferir().ExecutarAsync(_livro, cancelar.Token);
        await EsperarAte(() => _arquivos.ChamadasDeHash == 1);
        await cancelar.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tarefa);
        Assert.Empty(_registro.Entradas);
    }

    [Fact]
    public async Task Um_pdf_grande_nao_bloqueia_quem_chamou_a_tarefa_fica_pendente_ate_o_hash_acabar()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado);
        _arquivos.Hashes[Caminho] = HashNovo;
        _arquivos.Portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tarefa = Conferir().ExecutarAsync(_livro, CancellationToken.None); // volta na hora, com o hash ainda em curso
        await EsperarAte(() => _arquivos.ChamadasDeHash == 1);

        Assert.False(tarefa.IsCompleted);
        _arquivos.Portao.SetResult();
        Assert.Equal(ArquivoAlterado.Sim, (await tarefa).Valor.Alterado);
    }

    private static async Task EsperarAte(Func<bool> condicao)
    {
        for (var i = 0; i < 500 && !condicao(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condicao(), "A condicao esperada nao ocorreu em 5 s.");
    }

    // ------------------------------------------------------------- dispensa por versao

    [Fact]
    public async Task Dispensar_vale_para_a_versao_do_arquivo_e_a_faixa_volta_quando_o_hash_muda()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(1));
        _arquivos.Hashes[Caminho] = HashNovo;
        Assert.True((await Conferido()).MostrarFaixa);

        var dispensa = await Dispensar().ExecutarAsync(_livro, HashNovo, CancellationToken.None);
        var reaberto = await Conferido();

        Assert.True(dispensa.Sucesso);
        Assert.Equal(ArquivoAlterado.Sim, reaberto.Alterado); // o selo da Estante continua: a dispensa e so da faixa
        Assert.True(reaberto.Dispensado);
        Assert.False(reaberto.MostrarFaixa);

        // O arquivo muda de novo (outro hash): a faixa volta.
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1300, Importado.AddDays(2));
        _arquivos.Hashes[Caminho] = HashOutro;
        var denovo = await Conferido();
        Assert.Equal(ArquivoAlterado.Sim, denovo.Alterado);
        Assert.False(denovo.Dispensado);
        Assert.True(denovo.MostrarFaixa);

        // E se ele voltar exatamente a versao dispensada, a dispensa de antes vale de novo (e por versao, nao por data).
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(3));
        _arquivos.Hashes[Caminho] = HashNovo;
        Assert.False((await Conferido()).MostrarFaixa);
    }

    [Fact]
    public async Task Dispensar_uma_versao_nao_dispensa_outra_mesmo_com_o_mesmo_tamanho_e_a_mesma_data()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(1));
        _arquivos.Hashes[Caminho] = HashNovo;
        await Conferido();
        await Dispensar().ExecutarAsync(_livro, HashOutro, CancellationToken.None); // outra versao

        Assert.True((await Conferido()).MostrarFaixa);
    }

    [Fact]
    public async Task Dispensar_a_versao_importada_e_sucesso_sem_gravar_e_livro_inexistente_ou_banco_que_recusa_falham()
    {
        var importada = await Dispensar().ExecutarAsync(_livro, HashImportado, CancellationToken.None);
        var sem = await Dispensar().ExecutarAsync(LivroId.Novo(Importado), HashNovo, CancellationToken.None);
        _referencias.Falha = true;
        var banco = await Dispensar().ExecutarAsync(_livro, HashNovo, CancellationToken.None);

        Assert.True(importada.Sucesso);
        Assert.Empty(_registro.Entradas);
        Assert.Equal(CodigosDeErro.Catalogo.LivroNaoEncontrado, sem.Erro.Codigo);
        Assert.Equal(CodigosDeErro.Persistencia.FalhaAoLer, banco.Erro.Codigo);
    }

    [Fact]
    public async Task Dispensa_que_nao_foi_gravada_falha_tipada_e_a_faixa_continua()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1234, Importado.AddDays(1));
        _arquivos.Hashes[Caminho] = HashNovo;
        await Conferido();
        _registro.GravacaoFalha = true;

        var r = await Dispensar().ExecutarAsync(_livro, HashNovo, CancellationToken.None);

        Assert.Equal(CodigosDeErro.Conferencia.FalhaAoDispensar, r.Erro.Codigo);
        Assert.True((await Conferido()).MostrarFaixa);
    }

    // ------------------------------------------------------------- Estante: marca barata

    private VerificadorDeArquivosAlterados Verificador() => new(_referencias, _arquivos, _registro, new RelogioDeTeste());

    [Fact]
    public async Task Estante_tamanho_diferente_marca_na_hora_sem_hash_e_igual_nao_marca()
    {
        var outro = LivroId.Novo(Importado);
        const string caminhoOutro = "livros/outro/b.pdf";
        _referencias.Itens.Add(new ReferenciaDoArquivo(outro, caminhoOutro, 500, HashImportado, Importado));
        _arquivos.Medidas[caminhoOutro] = new ObservacaoDoArquivo(500, Importado);
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1001, Importado);

        var marcados = await Verificador().AlteradosEntreAsync([_livro, outro], CancellationToken.None);

        Assert.Equal([_livro], marcados);
        Assert.Equal(0, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task Estante_so_com_a_data_diferente_nao_marca_sem_conferencia_guardada_nunca_calcula_hash()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1000, Importado.AddDays(1));

        var marcados = await Verificador().AlteradosEntreAsync([_livro], CancellationToken.None);

        Assert.Empty(marcados);
        Assert.Equal(0, _arquivos.ChamadasDeHash);
    }

    [Fact]
    public async Task Estante_com_conferencia_guardada_valida_marca_enquanto_o_arquivo_for_diferente_independente_da_dispensa()
    {
        var medida = new ObservacaoDoArquivo(1000, Importado.AddDays(1));
        _arquivos.Medidas[Caminho] = medida;
        _registro.Entradas[_livro] = new ConferenciaGuardada(_livro, medida, HashNovo, HashNovo); // diferente do importado E dispensada

        var marcados = await Verificador().AlteradosEntreAsync([_livro], CancellationToken.None);

        Assert.Equal([_livro], marcados);
    }

    [Fact]
    public async Task Estante_conferencia_guardada_de_outra_medida_ou_com_hash_igual_ao_importado_nao_marca()
    {
        var medida = new ObservacaoDoArquivo(1000, Importado.AddDays(1));
        _arquivos.Medidas[Caminho] = medida;
        _registro.Entradas[_livro] = new ConferenciaGuardada(_livro, medida with { ModificadoEmUtc = Importado.AddDays(9) }, HashNovo, null); // medida antiga
        Assert.Empty(await Verificador().AlteradosEntreAsync([_livro], CancellationToken.None));

        _registro.Entradas[_livro] = new ConferenciaGuardada(_livro, medida, HashImportado, null); // mesmo conteudo
        Assert.Empty(await new VerificadorDeArquivosAlterados(_referencias, _arquivos, _registro, new RelogioDeTeste(60)).AlteradosEntreAsync([_livro], CancellationToken.None));
    }

    [Fact]
    public async Task Estante_arquivo_ausente_nao_marca_e_o_banco_que_falha_devolve_vazio_sem_lancar()
    {
        _arquivos.Medidas[Caminho] = null;
        Assert.Empty(await Verificador().AlteradosEntreAsync([_livro], CancellationToken.None));

        _referencias.Falha = true;
        Assert.Empty(await Verificador().AlteradosEntreAsync([_livro], CancellationToken.None));
    }

    [Fact]
    public async Task Estante_aproveita_a_lista_completa_para_limpar_entradas_de_livros_removidos()
    {
        var removido = LivroId.Novo(Importado);
        _registro.Entradas[removido] = new ConferenciaGuardada(removido, new ObservacaoDoArquivo(1, Importado), HashNovo, HashNovo);
        _registro.Entradas[_livro] = new ConferenciaGuardada(_livro, new ObservacaoDoArquivo(1, Importado), HashNovo, null);

        await Verificador().AlteradosEntreAsync([_livro], CancellationToken.None);

        Assert.DoesNotContain(removido, _registro.Entradas.Keys);
        Assert.Contains(_livro, _registro.Entradas.Keys);
        Assert.Equal([_livro], _registro.LimpezasPedidas.Single());
    }

    private LivroResumo Resumo(LivroId id) => new(id, "Meditacoes", null, 100, SituacaoTexto.Ok, Importado, null, null);

    [Fact]
    public async Task ConsultarEstante_marca_PdfAlterado_nos_livros_e_na_faixa_Continuar_e_nunca_junto_com_PdfAusente()
    {
        var ausente = LivroId.Novo(Importado);
        _referencias.Itens.Add(new ReferenciaDoArquivo(ausente, "livros/sumiu/c.pdf", 700, HashImportado, Importado)); // sem medida: arquivo ausente
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1001, Importado);
        var consultas = new Alexandria.Application.Tests.Backup.ConsultasDeEstanteFalsas([Resumo(_livro), Resumo(ausente)], Resumo(_livro));
        var estante = new ConsultarEstante(consultas, NullLogger<ConsultarEstante>.Instance, alterados: Verificador());

        var r = await estante.ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);

        Assert.True(r.Valor.Livros.Single(l => l.Id == _livro).PdfAlterado);
        Assert.False(r.Valor.Livros.Single(l => l.Id == ausente).PdfAlterado);
        Assert.True(r.Valor.Continuar!.PdfAlterado);
    }

    [Fact]
    public async Task ConsultarEstante_sem_o_verificador_nao_marca_nada()
    {
        _arquivos.Medidas[Caminho] = new ObservacaoDoArquivo(1001, Importado);
        var consultas = new Alexandria.Application.Tests.Backup.ConsultasDeEstanteFalsas([Resumo(_livro)]);
        var estante = new ConsultarEstante(consultas, NullLogger<ConsultarEstante>.Instance);

        var r = await estante.ExecutarAsync(ConsultaLivros.Padrao, CancellationToken.None);

        Assert.False(Assert.Single(r.Valor.Livros).PdfAlterado);
    }

    private sealed class RelogioDeTeste(int segundos = 0) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Importado.AddSeconds(segundos);
    }
}
