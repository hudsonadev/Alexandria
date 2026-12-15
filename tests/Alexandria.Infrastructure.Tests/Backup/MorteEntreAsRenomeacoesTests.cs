using Alexandria.Application.Backup;
using Alexandria.Infrastructure.Backup;
using Alexandria.Infrastructure.Persistencia;

namespace Alexandria.Infrastructure.Tests.Backup;

/// <summary>
/// Teste de aceitacao do plano: "Morte entre as renomeacoes". O processo morre ANTES e DEPOIS de cada passo da recuperacao (cada gravacao do
/// diario, cada renomeacao, a conferencia, cada apagamento); depois a recuperacao roda de novo. O resultado final tem de ser sempre a
/// biblioteca NOVA completa ou a ANTIGA completa (arvore e SHA-256 de todos os arquivos), nunca mistura nem vazio, e o banco tem de abrir.
/// </summary>
public sealed class MorteEntreAsRenomeacoesTests : IClassFixture<ModeloDeRestauracaoFixture>
{
    private readonly CenarioDeRestauracao _modelo;

    public MorteEntreAsRenomeacoesTests(ModeloDeRestauracaoFixture fixture) => _modelo = fixture.Cenario;

    // ---------------------------------------------------------------- ferramentas

    private sealed record Ponto(int Indice, PassoDaRecuperacao Passo, bool Depois)
    {
        public override string ToString() => $"#{Indice} {(Depois ? "depois" : "antes")} de {Passo}";
    }

    /// <summary>Roda a recuperacao gravando cada ponto do gancho; se <paramref name="morrerEm"/> for dado, o processo "morre" nesse ponto.</summary>
    private static (List<Ponto> Pontos, bool Morreu, ResultadoDaRecuperacao? Resultado) Rodar(RaizClonada r, int? morrerEm, Action<string, string>? mover = null)
    {
        var pontos = new List<Ponto>();
        var pontosDoGancho = new Action<PassoDaRecuperacao, bool>((passo, depois) =>
        {
            var p = new Ponto(pontos.Count, passo, depois);
            pontos.Add(p);
            if (p.Indice == morrerEm)
            {
                throw new MorteSimuladaException(p.ToString());
            }
        });
        var opcoes = r.Opcoes(pontosDoGancho, mover);

        try
        {
            return (pontos, false, r.Recuperar(opcoes));
        }
        catch (MorteSimuladaException)
        {
            return (pontos, true, null);
        }
    }

    private static void Copiar(RaizClonada origem, RaizClonada destino)
    {
        Directory.Delete(destino.Pastas.Raiz, recursive: true);
        CenarioDeRestauracao.CopiarPasta(origem.Pastas.Raiz, destino.Pastas.Raiz);
    }

    private static bool Igual(IReadOnlyList<ItemDaArvore> a, IReadOnlyList<ItemDaArvore> b) => a.Count == b.Count && !a.Except(b).Any();

    /// <summary>
    /// Em QUALQUER instante: ou existe dados (e e a antiga ou a nova, completa), ou dados esta ausente e as DUAS bibliotecas ainda existem
    /// inteiras (dados.anterior = antiga e area\dados = nova): nunca perdemos a unica copia de nada.
    /// </summary>
    private void AssertInvarianteDeDisco(RaizClonada r, string contexto)
    {
        if (Directory.Exists(r.Pastas.Dados))
        {
            var dados = r.ArvoreDosDados();
            Assert.True(Igual(dados, _modelo.Antiga) || Igual(dados, _modelo.Nova), $"{contexto}: dados nao e nem a antiga nem a nova (mistura ou vazio)");
            return;
        }

        Assert.True(Directory.Exists(r.Anterior), $"{contexto}: sem dados e sem dados.anterior");
        Assert.True(Igual(RestauracaoDeTeste.Arvore(r.Anterior), _modelo.Antiga), $"{contexto}: dados.anterior nao e a antiga completa");
        Assert.True(Igual(RestauracaoDeTeste.Arvore(r.AreaDados), _modelo.Nova), $"{contexto}: sem dados e a area nao tem a nova completa");
    }

    private void AssertFinal(RaizClonada r, bool esperaNova, string contexto)
    {
        CenarioDeRestauracao.AssertArvore(esperaNova ? _modelo.Nova : _modelo.Antiga, r.ArvoreDosDados(), $"{contexto}: dados");
        Assert.True(r.Sobras().Count == 0, $"{contexto}: sobras: {string.Join(", ", r.Sobras())}");
        using var c = new FabricaDeConexaoSqlite(r.Pastas.ArquivoDoBanco).Abrir();
        Assert.Empty(VerificadorDeBanco.QuickCheck(c));
        Assert.Empty(VerificadorDeBanco.ChavesEstrangeiras(c));
        Assert.Equal(
            esperaNova ? _modelo.ContagensDaNova.Livros : _modelo.ContagensDaAntiga.Livros,
            (int)PacoteLidoDeFormaIndependente.Escalar(c, "SELECT count(*) FROM book"));
    }

    private static readonly PassoDaRecuperacao[] PassosDaTroca =
    [
        PassoDaRecuperacao.EscreverTrocando, PassoDaRecuperacao.DiarioGravadoNoTemporario, PassoDaRecuperacao.MoverDadosParaAnterior,
        PassoDaRecuperacao.MoverAreaParaDados, PassoDaRecuperacao.EscreverTrocado, PassoDaRecuperacao.ConferirBancoNovo,
        PassoDaRecuperacao.EscreverConcluido, PassoDaRecuperacao.ApagarAnterior, PassoDaRecuperacao.ApagarDiario, PassoDaRecuperacao.ApagarArea,
    ];

    // ---------------------------------------------------------------- o caminho feliz passa por todos os passos

    [Fact]
    public void O_caminho_feliz_passa_por_todos_os_passos_na_ordem_do_write_ahead()
    {
        using var r = _modelo.Clonar();

        var (pontos, morreu, resultado) = Rodar(r, null);

        Assert.False(morreu);
        Assert.Equal(DesfechoDaRecuperacao.Restaurado, resultado!.Desfecho);
        var antes = pontos.Select(p => p.Passo).Where(PassosDaTroca.Contains).Distinct().ToList();
        foreach (var passo in PassosDaTroca)
        {
            Assert.Contains(passo, antes);
        }

        // O estado "trocando" e escrito (e confirmado) ANTES da 1a renomeacao; "trocado" depois da 2a.
        var iTrocando = pontos.First(p => p is { Passo: PassoDaRecuperacao.EscreverTrocando, Depois: true }).Indice;
        var iPrimeira = pontos.First(p => p is { Passo: PassoDaRecuperacao.MoverDadosParaAnterior, Depois: false }).Indice;
        var iSegunda = pontos.First(p => p is { Passo: PassoDaRecuperacao.MoverAreaParaDados, Depois: true }).Indice;
        var iTrocado = pontos.First(p => p is { Passo: PassoDaRecuperacao.EscreverTrocado, Depois: false }).Indice;
        var iApagaAnterior = pontos.First(p => p is { Passo: PassoDaRecuperacao.ApagarAnterior, Depois: false }).Indice;
        var iConferir = pontos.First(p => p is { Passo: PassoDaRecuperacao.ConferirBancoNovo, Depois: true }).Indice;
        Assert.True(iTrocando < iPrimeira, "write-ahead: o estado vem antes da renomeacao");
        Assert.True(iSegunda < iTrocado);
        Assert.True(iConferir < iApagaAnterior, "dados.anterior so e apagada depois da conferencia do banco novo");
        AssertFinal(r, esperaNova: true, "caminho feliz");
    }

    // ---------------------------------------------------------------- morte em cada ponto

    [Fact]
    public void Morte_em_cada_ponto_da_troca_seguida_de_nova_recuperacao_termina_sempre_na_biblioteca_nova_completa()
    {
        int total;
        using (var referencia = _modelo.Clonar())
        {
            total = Rodar(referencia, null).Pontos.Count;
        }

        Assert.InRange(total, 20, 200);
        var pontosCobertos = new HashSet<(PassoDaRecuperacao, bool)>();

        for (var k = 0; k < total; k++)
        {
            using var r = _modelo.Clonar();
            var (pontos, morreu, _) = Rodar(r, k);
            Assert.True(morreu, $"deveria ter morrido no ponto {k}");
            var onde = pontos[^1];
            pontosCobertos.Add((onde.Passo, onde.Depois));

            AssertInvarianteDeDisco(r, $"logo apos a morte em {onde}");

            var (_, morreuDeNovo, resultado) = Rodar(r, null);

            Assert.False(morreuDeNovo);
            Assert.True(resultado!.PodeAbrir, $"morte em {onde}: a partida deve poder abrir");
            AssertFinal(r, esperaNova: true, $"morte em {onde}");

            // idempotente: uma terceira vez nao muda nada
            var depois = r.ArvoreDeTudo();
            var terceira = Rodar(r, null).Resultado!;
            Assert.Equal(DesfechoDaRecuperacao.NadaAFazer, terceira.Desfecho);
            CenarioDeRestauracao.AssertArvore(depois, r.ArvoreDeTudo(), $"morte em {onde}: terceira recuperacao");
        }

        // todo passo da troca foi interrompido antes E depois
        foreach (var passo in PassosDaTroca.Where(p => p != PassoDaRecuperacao.DiarioGravadoNoTemporario))
        {
            Assert.Contains((passo, false), pontosCobertos);
            Assert.Contains((passo, true), pontosCobertos);
        }

        Assert.Contains((PassoDaRecuperacao.DiarioGravadoNoTemporario, true), pontosCobertos);
    }

    [Fact]
    public void Morte_durante_a_reversao_tambem_termina_na_biblioteca_antiga_completa()
    {
        // A 2a renomeacao falha de verdade (disco/permissao): a recuperacao reverte; o processo morre em cada ponto da reversao.
        static void SegundaFalha(string de, string para)
        {
            if (de.Contains("restauracao-", StringComparison.OrdinalIgnoreCase) && para.EndsWith("dados", StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("falha", unchecked((int)0x80070570));
            }

            MovedorAtomico.MoverPasta(de, para);
        }

        int total;
        using (var referencia = _modelo.Clonar())
        {
            var (pontos, morreu, resultado) = Rodar(referencia, null, SegundaFalha);
            Assert.False(morreu);
            Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado!.Desfecho);
            AssertFinal(referencia, esperaNova: false, "reversao sem morte");
            total = pontos.Count;
            Assert.Contains(pontos, p => p.Passo == PassoDaRecuperacao.EscreverRevertendo);
            Assert.Contains(pontos, p => p.Passo == PassoDaRecuperacao.RestaurarAnterior);
        }

        var primeiroDaReversao = 0;
        for (var k = 0; k < total; k++)
        {
            using var r = _modelo.Clonar();
            var (pontos, morreu, _) = Rodar(r, k, SegundaFalha);
            Assert.True(morreu);
            var onde = pontos[^1];
            AssertInvarianteDeDisco(r, $"morte em {onde} (com falha na 2a renomeacao)");
            if (onde.Passo == PassoDaRecuperacao.EscreverRevertendo)
            {
                primeiroDaReversao++;
            }

            // Ao reiniciar, a segunda renomeacao funciona (o problema era passageiro): o resultado pode ser a NOVA (se a morte foi antes de
            // "revertendo" ser gravado) ou a ANTIGA (reversao ja iniciada); nunca uma mistura.
            var (_, _, resultado) = Rodar(r, null);
            Assert.True(resultado!.PodeAbrir, $"morte em {onde}");
            var dados = r.ArvoreDosDados();
            Assert.True(Igual(dados, _modelo.Nova) || Igual(dados, _modelo.Antiga), $"morte em {onde}: mistura ou vazio");
            Assert.True(r.Sobras().Count == 0, $"morte em {onde}: sobras {string.Join(", ", r.Sobras())}; desfecho {resultado.Desfecho}; eventos: {string.Join(" / ", resultado.EventosOuVazio.Select(e => e.Texto))}");
        }

        Assert.True(primeiroDaReversao >= 2);
    }

    [Fact]
    public void Duas_mortes_seguidas_em_quaisquer_dois_pontos_terminam_na_biblioteca_nova_completa()
    {
        int total;
        using (var referencia = _modelo.Clonar())
        {
            total = Rodar(referencia, null).Pontos.Count;
        }

        var execucoes = 0;
        for (var k1 = 0; k1 < total; k1++)
        {
            using var apos1 = _modelo.Clonar();
            Rodar(apos1, k1);

            for (var k2 = 0; ; k2++)
            {
                using var r = _modelo.Clonar();
                Copiar(apos1, r);
                var (pontos, morreu, _) = Rodar(r, k2);
                execucoes++;
                if (!morreu)
                {
                    AssertFinal(r, esperaNova: true, $"mortes em #{k1} e depois sem morte");
                    break;
                }

                AssertInvarianteDeDisco(r, $"mortes em #{k1} e {pontos[^1]}");
                Assert.True(Rodar(r, null).Resultado!.PodeAbrir);
                AssertFinal(r, esperaNova: true, $"mortes em #{k1} e {pontos[^1]}");
            }
        }

        Assert.True(execucoes > total);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Tres_mortes_consecutivas_em_pontos_sorteados_terminam_na_biblioteca_nova_completa(int semente)
    {
        var sorteio = new Random(semente * 7919);
        for (var rodada = 0; rodada < 12; rodada++)
        {
            using var r = _modelo.Clonar();
            var historico = new List<string>();
            for (var morte = 0; morte < 3; morte++)
            {
                int pontosDisponiveis;
                using (var copia = CopiaDe(r))
                {
                    pontosDisponiveis = Rodar(copia, null).Pontos.Count;
                }

                if (pontosDisponiveis == 0)
                {
                    break;
                }

                var k = sorteio.Next(pontosDisponiveis);
                var (pontos, morreu, _) = Rodar(r, k);
                if (!morreu)
                {
                    break;
                }

                historico.Add(pontos[^1].ToString());
                AssertInvarianteDeDisco(r, $"semente {semente}, mortes: {string.Join(" | ", historico)}");
            }

            var (_, _, resultado) = Rodar(r, null);

            Assert.True(resultado!.PodeAbrir, string.Join(" | ", historico));
            AssertFinal(r, esperaNova: true, $"semente {semente}, mortes: {string.Join(" | ", historico)}");
        }

        RaizClonada CopiaDe(RaizClonada origem)
        {
            var copia = _modelo.Clonar();
            Copiar(origem, copia);
            return copia;
        }
    }

    [Fact]
    public void Uma_morte_nunca_deixa_a_recuperacao_seguinte_apagar_dados_anterior_antes_do_banco_novo_passar()
    {
        // Morte entre "trocado" e a conferencia, com o banco novo estragado (diario e area concordam): ao reiniciar a conferencia reprova,
        // dados.anterior ainda existe e e devolvida; a biblioteca antiga volta completa.
        using var r = _modelo.Clonar();
        var (_, morreu, _) = Rodar(r, MorteAntesDeConferir(_modelo));
        Assert.True(morreu);
        using (var banco = new FileStream(Path.Combine(r.Pastas.Dados, "alexandria.db"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            banco.Position = 4096 * 2;
            banco.Write(new byte[4096].Select(_ => (byte)0xFF).ToArray());
            banco.Position = 4096 * 3;
            banco.Write(new byte[4096].Select(_ => (byte)0xFF).ToArray());
        }

        var resultado = Rodar(r, null).Resultado!;

        Assert.Equal(DesfechoDaRecuperacao.NaoRestaurado, resultado.Desfecho);
        AssertFinal(r, esperaNova: false, "banco novo reprovado depois da morte");

        static int MorteAntesDeConferir(CenarioDeRestauracao modelo)
        {
            using var referencia = modelo.Clonar();
            return Rodar(referencia, null).Pontos.First(p => p is { Passo: PassoDaRecuperacao.ConferirBancoNovo, Depois: false }).Indice;
        }
    }
}
