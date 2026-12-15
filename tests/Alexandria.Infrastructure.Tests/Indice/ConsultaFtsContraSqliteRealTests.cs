using Alexandria.Application.Busca;
using Alexandria.Application.Tests.Busca;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests.Indice;

/// <summary>
/// ARCHITECTURE 8.1/6.4 contra um SQLite REAL com FTS5 em memoria (mesmo tokenizador do esquema: unicode61 remove_diacritics 2): nenhuma consulta construida
/// gera erro de sintaxe, nem para as entradas hostis nem para o fuzz de 10.000 entradas; e a prova de que sem o construtor o FTS5 cru quebraria.
/// </summary>
public sealed class ConsultaFtsContraSqliteRealTests : IDisposable
{
    private readonly SqliteConnection _c = new("Data Source=:memory:");
    private readonly ConstrutorDeConsultaFts _construtor = new();

    public ConsultaFtsContraSqliteRealTests()
    {
        _c.Open();
        _c.Executar("CREATE VIRTUAL TABLE pagina USING fts5 (texto, tokenize = 'unicode61 remove_diacritics 2')");
        string[] paginas =
        [
            "O CORAÇÃO da ação humana e a virtude", "texto sem relacao nenhuma", "coracao simples aliocha C++ guarda-chuva d'Artagnan", "Aliócha Karamázov e a informação",
            "NEAR AND OR NOT operadores como palavras comuns", "fácil acreditar nela A frase certa", "a o p r letras soltas", "coluna texto rowid book_file_id",
        ];
        for (var i = 0; i < paginas.Length; i++)
        {
            _c.Executar("INSERT INTO pagina (rowid, texto) VALUES (@r, @t)", ("@r", i + 1), ("@t", paginas[i]));
        }
    }

    public void Dispose() => _c.Dispose();

    private List<string> Achar(string expressao) =>
        _c.Colunas("SELECT rowid FROM pagina WHERE pagina MATCH @q ORDER BY rowid", ("@q", expressao));

    [Fact]
    public void Sem_o_construtor_varias_entradas_hostis_quebram_o_FTS5_cru_o_que_prova_que_o_teste_e_sensivel()
    {
        var quebram = 0;
        foreach (var entrada in EntradasHostis.Fixas.Where(e => e.Length < 200))
        {
            try
            {
                Achar(entrada);
            }
            catch (SqliteException)
            {
                quebram++;
            }
        }

        Assert.True(quebram >= 20, $"so {quebram} entradas quebram o FTS5 cru");
    }

    [Fact]
    public void Nenhuma_entrada_hostil_fixa_gera_erro_de_sintaxe_com_ou_sem_prefixo()
    {
        foreach (var entrada in EntradasHostis.Fixas)
        {
            foreach (var prefixo in new[] { false, true })
            {
                var consulta = _construtor.Construir(entrada, prefixo);
                if (!consulta.EstaVazia)
                {
                    var rotulo = entrada.Length > 40 ? entrada[..40] : entrada;
                    var erro = Record.Exception(() => Achar(consulta.Expressao));
                    Assert.True(erro is null, $"entrada '{rotulo}' (prefixo={prefixo}) => {consulta.Expressao}: {erro?.Message}");
                }
            }
        }
    }

    [Fact]
    public void Fuzz_deterministico_de_10_mil_entradas_nunca_gera_erro_de_sintaxe_no_FTS5_real()
    {
        var executadas = 0;
        var n = 0;
        foreach (var entrada in EntradasHostis.Fuzz(10_000))
        {
            var consulta = _construtor.Construir(entrada, prefixoNoUltimoTermo: n++ % 2 == 0);
            if (consulta.EstaVazia)
            {
                continue;
            }

            var erro = Record.Exception(() => Achar(consulta.Expressao));
            Assert.True(erro is null, $"entrada #{n} => {consulta.Expressao}: {erro?.Message}");
            executadas++;
        }

        Assert.True(executadas > 5_000, $"so {executadas} entradas viraram consulta");
    }

    [Fact]
    public void Operadores_viram_palavras_comuns_e_achar_o_que_o_usuario_quis_dizer()
    {
        Assert.Equal(["5"], Achar(_construtor.Construir("NEAR").Expressao));
        Assert.Equal(["5"], Achar(_construtor.Construir("near and or not").Expressao));
        Assert.Equal(["3"], Achar(_construtor.Construir("C++").Expressao));
        Assert.Equal(["3"], Achar(_construtor.Construir("guarda-chuva").Expressao));
        Assert.Equal(["3"], Achar(_construtor.Construir("d'Artagnan").Expressao));
        Assert.Equal(["8"], Achar(_construtor.Construir("coluna:texto").Expressao));
        Assert.Equal(["8"], Achar(_construtor.Construir("rowid:book_file_id").Expressao)); // inerte: so palavras
    }

    [Fact]
    public void Acento_e_caixa_nos_dois_sentidos_e_frase_literal()
    {
        Assert.Equal(["1", "3"], Achar(_construtor.Construir("coracao").Expressao));
        Assert.Equal(["1", "3"], Achar(_construtor.Construir("CORAÇÃO").Expressao));
        Assert.Equal(["3", "4"], Achar(_construtor.Construir("ALIÓCHA").Expressao));
        Assert.Equal(["6"], Achar(_construtor.Construir("\"fácil acreditar nela\"").Expressao));
        Assert.Empty(Achar(_construtor.Construir("\"acreditar facil\"").Expressao));
        Assert.Equal(["6"], Achar(_construtor.Construir("acreditar facil").Expressao)); // sem aspas: AND, em qualquer ordem
        Assert.Equal(["7"], Achar(_construtor.Construir("\"a o p r\"").Expressao));
    }

    [Fact]
    public void Prefixo_acha_a_familia_da_palavra_so_quando_pedido()
    {
        Assert.Empty(Achar(_construtor.Construir("informac").Expressao));
        Assert.Equal(["4"], Achar(_construtor.Construir("informac", prefixoNoUltimoTermo: true).Expressao));
        Assert.Equal(["1", "3"], Achar(_construtor.Construir("cora", prefixoNoUltimoTermo: true).Expressao));
        Assert.Empty(Achar(_construtor.Construir("co", prefixoNoUltimoTermo: true).Expressao)); // curto demais para virar prefixo
    }

    [Fact]
    public void Entrada_de_injecao_de_SQL_so_vira_palavras_e_o_esquema_continua_intacto()
    {
        foreach (var entrada in new[] { "x\"; DROP TABLE pagina; --", "x' OR '1'='1", "\"); DELETE FROM pagina; --" })
        {
            var consulta = _construtor.Construir(entrada);
            Achar(consulta.Expressao);
        }

        Assert.Equal(8, _c.Escalar<long>("SELECT count(*) FROM pagina"));
    }
}
