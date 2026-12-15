using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Tests;

/// <summary>
/// Motivos de partida BancoDanificado e BancoEmUso (PARTIDA.md secoes 3 e 10.3): SQLITE_CORRUPT e quick_check falho viram
/// BancoDanificado; SQLITE_BUSY, SQLITE_LOCKED e arquivo bloqueado ao abrir viram BancoEmUso. Nada e alterado no arquivo.
/// </summary>
public sealed class MigradorDeBancoMotivosTests
{
    [Theory]
    [InlineData(26, MotivoFalhaMigracao.BancoAlheio)] // SQLITE_NOTADB (ja existia)
    [InlineData(11, MotivoFalhaMigracao.BancoDanificado)] // SQLITE_CORRUPT
    [InlineData(5, MotivoFalhaMigracao.BancoEmUso)] // SQLITE_BUSY
    [InlineData(6, MotivoFalhaMigracao.BancoEmUso)] // SQLITE_LOCKED
    public void Codigo_do_SQLite_vira_o_motivo_certo(int codigo, MotivoFalhaMigracao esperado)
    {
        var motivo = MigradorDeBanco.MotivoDoErroDoSqlite(new SqliteException("erro", codigo), caminho: null);

        Assert.Equal(esperado, motivo);
    }

    [Theory]
    [InlineData(1)] // SQLITE_ERROR (um script ruim): continua sendo ScriptFalhou la no Aplicar
    [InlineData(19)] // SQLITE_CONSTRAINT
    [InlineData(10)] // SQLITE_IOERR
    public void Outros_codigos_nao_tem_motivo_proprio(int codigo)
    {
        Assert.Null(MigradorDeBanco.MotivoDoErroDoSqlite(new SqliteException("erro", codigo), caminho: null));
    }

    [Fact]
    public void Arquivo_com_cabecalho_SQLite_e_paginas_destruidas_vira_BancoDanificado_sem_alterar_o_arquivo()
    {
        using var banco = BancoTemporario.Migrado();
        using (var c = banco.Abrir())
        {
            Semente.Livro(c, "Meditacoes");
            c.Executar("PRAGMA wal_checkpoint(TRUNCATE)");
        }

        DestruirPaginas(banco.Caminho, primeira: 1, quantidade: 6); // pula a pagina 0 (cabecalho)
        var antes = File.ReadAllBytes(banco.Caminho);

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoDanificado, erro.Motivo);
        Assert.Equal(antes, File.ReadAllBytes(banco.Caminho));
    }

    [Fact]
    public void Pagina_de_dados_destruida_que_so_o_quick_check_enxerga_vira_BancoDanificado()
    {
        using var banco = BancoTemporario.Migrado();
        long raizDeLivro;
        using (var c = banco.Abrir())
        {
            for (var i = 0; i < 200; i++)
            {
                Semente.Livro(c, "Livro " + i);
            }

            c.Executar("PRAGMA wal_checkpoint(TRUNCATE)");
            raizDeLivro = c.Escalar<long>("SELECT rootpage FROM sqlite_master WHERE type = 'table' AND name = 'book'");
        }

        DestruirPaginas(banco.Caminho, primeira: (int)raizDeLivro - 1, quantidade: 1);

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoDanificado, erro.Motivo);
    }

    [Fact]
    public void Banco_integro_ja_migrado_passa_pelo_quick_check_e_abre()
    {
        using var banco = BancoTemporario.Migrado();

        var resultado = BancoTemporario.NovoMigrador(banco.Fabrica).Migrar();

        Assert.False(resultado.BancoCriado);
    }

    [Fact]
    public void Banco_com_bloqueio_exclusivo_de_outro_processo_vira_BancoEmUso()
    {
        using var banco = new BancoTemporario();
        using (var c = banco.Abrir())
        {
            c.Executar("CREATE TABLE t (x INTEGER)");
            c.Executar("PRAGMA application_id = " + MigradorDeBanco.ApplicationIdAlexandria);
        }

        // Modo "delete" (padrao) + trava exclusiva: outra conexao nao consegue nem ler. Espera os 5 s da fabrica e desiste.
        using var trava = banco.Abrir();
        trava.Executar("BEGIN EXCLUSIVE");

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoEmUso, erro.Motivo);
        trava.Executar("ROLLBACK");
    }

    [Fact]
    public void Arquivo_aberto_sem_compartilhamento_por_outro_programa_vira_BancoEmUso()
    {
        using var banco = BancoTemporario.Migrado();
        using (var c = banco.Abrir())
        {
            c.Executar("PRAGMA wal_checkpoint(TRUNCATE)");
            c.Executar("PRAGMA journal_mode = DELETE");
        }

        // Como um antivirus ou programa de backup que abre o arquivo para leitura exclusiva.
        using var preso = new FileStream(banco.Caminho, FileMode.Open, FileAccess.Read, FileShare.None);
        var antes = Environment.TickCount64;

        var erro = Assert.Throws<FalhaDeMigracaoException>(() => BancoTemporario.NovoMigrador(banco.Fabrica).Migrar());

        Assert.Equal(MotivoFalhaMigracao.BancoEmUso, erro.Motivo);
        Assert.True(Environment.TickCount64 - antes < 30_000);
    }

    /// <summary>Sobrescreve paginas inteiras (4096 bytes) com 0xFF, mantendo o cabecalho de 100 bytes da pagina 0.</summary>
    private static void DestruirPaginas(string caminho, int primeira, int quantidade)
    {
        const int tamanhoDaPagina = 4096;
        using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var lixo = new byte[tamanhoDaPagina];
        Array.Fill(lixo, (byte)0xFF);
        for (var i = 0; i < quantidade; i++)
        {
            var inicio = (long)(primeira + i) * tamanhoDaPagina;
            if (inicio + tamanhoDaPagina > arquivo.Length)
            {
                break;
            }

            arquivo.Position = inicio;
            arquivo.Write(lixo);
        }
    }
}
