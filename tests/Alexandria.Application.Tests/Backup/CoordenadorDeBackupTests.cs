using Alexandria.Application.Backup;
using Alexandria.Application.Erros;

namespace Alexandria.Application.Tests.Backup;

public class CoordenadorDeBackupTests
{
    private static IOperacaoDeBackup Iniciar(CoordenadorDeBackup c, TipoDeOperacaoDeBackup tipo)
    {
        var r = c.Iniciar(tipo);
        Assert.True(r.Sucesso, r.Sucesso ? "" : r.Erro.Mensagem);
        return r.Valor;
    }

    [Fact]
    public void Comeca_ocioso_e_sem_restauracao_agendada()
    {
        var c = new CoordenadorDeBackup();

        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
        Assert.Null(c.RestauracaoAgendada);
    }

    [Theory]
    [InlineData(TipoDeOperacaoDeBackup.Backup, EstadoDoBackup.FazendoBackup)]
    [InlineData(TipoDeOperacaoDeBackup.Restauracao, EstadoDoBackup.PreparandoRestauracao)]
    public void Iniciar_muda_o_estado_conforme_o_tipo(TipoDeOperacaoDeBackup tipo, EstadoDoBackup esperado)
    {
        var c = new CoordenadorDeBackup();

        using var operacao = Iniciar(c, tipo);

        Assert.Equal(esperado, c.Estado);
        Assert.Equal(tipo, operacao.Tipo);
    }

    [Theory]
    [InlineData(TipoDeOperacaoDeBackup.Backup)]
    [InlineData(TipoDeOperacaoDeBackup.Restauracao)]
    public void Concluir_Cancelar_e_Falhar_voltam_a_Ocioso_e_permitem_uma_nova_operacao(TipoDeOperacaoDeBackup tipo)
    {
        var c = new CoordenadorDeBackup();
        foreach (var terminar in new Action<IOperacaoDeBackup>[] { o => o.Concluir(), o => o.Cancelar(), o => o.Falhar() })
        {
            var operacao = Iniciar(c, tipo);
            terminar(operacao);

            Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
        }
    }

    [Fact]
    public void Segunda_operacao_recebe_backup_ocupado_com_mensagem_do_que_esta_em_andamento_e_nada_muda()
    {
        var c = new CoordenadorDeBackup();
        using var primeira = Iniciar(c, TipoDeOperacaoDeBackup.Backup);

        var segunda = c.Iniciar(TipoDeOperacaoDeBackup.Restauracao);
        var terceira = c.Iniciar(TipoDeOperacaoDeBackup.Backup);

        Assert.True(segunda.Falhou);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, segunda.Erro.Codigo);
        Assert.Contains("backup em andamento", segunda.Erro.Mensagem);
        Assert.Equal(CodigosDeErro.Backup.Ocupado, terceira.Erro.Codigo);
        Assert.Equal(EstadoDoBackup.FazendoBackup, c.Estado);
        primeira.Concluir();
        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
    }

    [Fact]
    public void A_mensagem_de_ocupado_diz_o_que_esta_em_andamento_em_cada_estado()
    {
        var c = new CoordenadorDeBackup();
        using var preparo = Iniciar(c, TipoDeOperacaoDeBackup.Restauracao);
        var durante = c.Iniciar(TipoDeOperacaoDeBackup.Backup).Erro.Mensagem;
        preparo.ConcluirAguardandoReinicio(Guid.NewGuid());
        var agendada = c.Iniciar(TipoDeOperacaoDeBackup.Backup).Erro.Mensagem;

        Assert.Contains("restauracao esta sendo preparada", durante);
        Assert.Contains("restauracao agendada", agendada);
        Assert.Contains("desista", agendada);
        Assert.All(new[] { durante, agendada }, m => Assert.DoesNotContain(@"\", m));
    }

    [Fact]
    public void Concluir_aguardando_reinicio_deixa_o_estado_preso_ate_desistir_com_o_guid_certo()
    {
        var c = new CoordenadorDeBackup();
        var id = Guid.NewGuid();
        using var operacao = Iniciar(c, TipoDeOperacaoDeBackup.Restauracao);

        operacao.ConcluirAguardandoReinicio(id);

        Assert.Equal(EstadoDoBackup.AguardandoReinicio, c.Estado);
        Assert.Equal(id, c.RestauracaoAgendada);
        Assert.False(c.DesistirDaRestauracaoAgendada(Guid.NewGuid()));
        Assert.Equal(EstadoDoBackup.AguardandoReinicio, c.Estado);
        Assert.True(c.DesistirDaRestauracaoAgendada(id));
        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
        Assert.Null(c.RestauracaoAgendada);
        Assert.False(c.DesistirDaRestauracaoAgendada(id)); // idempotente
    }

    [Fact]
    public void Dispose_depois_de_agendar_nao_solta_o_estado()
    {
        var c = new CoordenadorDeBackup();
        var operacao = Iniciar(c, TipoDeOperacaoDeBackup.Restauracao);
        operacao.ConcluirAguardandoReinicio(Guid.NewGuid());

        operacao.Dispose();
        operacao.Cancelar();

        Assert.Equal(EstadoDoBackup.AguardandoReinicio, c.Estado);
    }

    [Fact]
    public void Backup_nao_pode_ficar_aguardando_reinicio()
    {
        var c = new CoordenadorDeBackup();
        using var operacao = Iniciar(c, TipoDeOperacaoDeBackup.Backup);

        Assert.Throws<InvalidOperationException>(() => operacao.ConcluirAguardandoReinicio(Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => Iniciar(new CoordenadorDeBackup(), TipoDeOperacaoDeBackup.Restauracao).ConcluirAguardandoReinicio(Guid.Empty));
        Assert.Equal(EstadoDoBackup.FazendoBackup, c.Estado);
    }

    [Fact]
    public void Dispose_sem_terminar_libera_o_coordenador_e_conta_como_falha()
    {
        var c = new CoordenadorDeBackup();
        var motivos = new List<MotivoDaMudancaDeEstado>();
        c.EstadoMudou += (_, m) => motivos.Add(m.Motivo);

        using (Iniciar(c, TipoDeOperacaoDeBackup.Backup))
        {
            Assert.Equal(EstadoDoBackup.FazendoBackup, c.Estado);
        }

        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
        Assert.Equal([MotivoDaMudancaDeEstado.Iniciada, MotivoDaMudancaDeEstado.Falhou], motivos);
    }

    [Fact]
    public void Terminar_duas_vezes_e_inofensivo_e_uma_operacao_antiga_nunca_solta_a_nova()
    {
        var c = new CoordenadorDeBackup();
        var antiga = Iniciar(c, TipoDeOperacaoDeBackup.Backup);
        antiga.Concluir();
        using var nova = Iniciar(c, TipoDeOperacaoDeBackup.Backup);

        antiga.Concluir();
        antiga.Cancelar();
        antiga.Falhar();
        antiga.Dispose();

        Assert.Equal(EstadoDoBackup.FazendoBackup, c.Estado);
    }

    [Fact]
    public void O_evento_informa_cada_mudanca_na_ordem_com_o_motivo()
    {
        var c = new CoordenadorDeBackup();
        var mudancas = new List<MudancaDeEstadoDoBackup>();
        c.EstadoMudou += (_, m) => mudancas.Add(m);
        var id = Guid.NewGuid();

        Iniciar(c, TipoDeOperacaoDeBackup.Backup).Cancelar();
        var restauracao = Iniciar(c, TipoDeOperacaoDeBackup.Restauracao);
        restauracao.ConcluirAguardandoReinicio(id);
        c.DesistirDaRestauracaoAgendada(id);
        c.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor.Concluir();

        Assert.Equal(
            [
                new MudancaDeEstadoDoBackup(EstadoDoBackup.Ocioso, EstadoDoBackup.FazendoBackup, MotivoDaMudancaDeEstado.Iniciada, null),
                new MudancaDeEstadoDoBackup(EstadoDoBackup.FazendoBackup, EstadoDoBackup.Ocioso, MotivoDaMudancaDeEstado.Cancelada, null),
                new MudancaDeEstadoDoBackup(EstadoDoBackup.Ocioso, EstadoDoBackup.PreparandoRestauracao, MotivoDaMudancaDeEstado.Iniciada, null),
                new MudancaDeEstadoDoBackup(EstadoDoBackup.PreparandoRestauracao, EstadoDoBackup.AguardandoReinicio, MotivoDaMudancaDeEstado.RestauracaoAgendada, id),
                new MudancaDeEstadoDoBackup(EstadoDoBackup.AguardandoReinicio, EstadoDoBackup.Ocioso, MotivoDaMudancaDeEstado.RestauracaoDesistida, null),
                new MudancaDeEstadoDoBackup(EstadoDoBackup.Ocioso, EstadoDoBackup.FazendoBackup, MotivoDaMudancaDeEstado.Iniciada, null),
                new MudancaDeEstadoDoBackup(EstadoDoBackup.FazendoBackup, EstadoDoBackup.Ocioso, MotivoDaMudancaDeEstado.Concluida, null),
            ],
            mudancas);
    }

    [Fact]
    public void Ouvinte_que_lanca_excecao_nao_prende_o_estado_nem_silencia_os_outros()
    {
        var c = new CoordenadorDeBackup();
        var chamadas = 0;
        c.EstadoMudou += (_, _) => throw new InvalidOperationException("defeito do ouvinte");
        c.EstadoMudou += (_, _) => chamadas++;

        Iniciar(c, TipoDeOperacaoDeBackup.Backup).Concluir();

        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
        Assert.Equal(2, chamadas);
    }

    [Fact]
    public void Ouvinte_pode_consultar_e_ate_iniciar_outra_operacao_sem_travar()
    {
        var c = new CoordenadorDeBackup();
        EstadoDoBackup? visto = null;
        var reentrou = false;
        c.EstadoMudou += (_, m) =>
        {
            if (m.Atual == EstadoDoBackup.Ocioso && !reentrou)
            {
                reentrou = true;
                visto = c.Estado;
                c.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor.Dispose();
            }
        };

        Iniciar(c, TipoDeOperacaoDeBackup.Backup).Concluir();

        Assert.Equal(EstadoDoBackup.Ocioso, visto);
        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
    }

    [Fact]
    public async Task Concorrencia_so_uma_das_cem_tentativas_simultaneas_inicia()
    {
        var c = new CoordenadorDeBackup();
        using var largada = new ManualResetEventSlim();

        var tentativas = Enumerable.Range(0, 100)
            .Select(i => Task.Run(() =>
            {
                largada.Wait();
                return c.Iniciar(i % 2 == 0 ? TipoDeOperacaoDeBackup.Backup : TipoDeOperacaoDeBackup.Restauracao);
            }))
            .ToList();
        largada.Set();
        var resultados = await Task.WhenAll(tentativas);

        var vencedoras = resultados.Where(r => r.Sucesso).ToList();
        Assert.Single(vencedoras);
        Assert.All(resultados.Where(r => r.Falhou), r => Assert.Equal(CodigosDeErro.Backup.Ocupado, r.Erro.Codigo));
        vencedoras[0].Valor.Concluir();
        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
    }

    [Fact]
    public async Task Concorrencia_iniciar_e_terminar_em_laco_nunca_deixa_o_coordenador_preso()
    {
        var c = new CoordenadorDeBackup();
        var sucessos = 0;

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 500; i++)
            {
                var r = c.Iniciar(TipoDeOperacaoDeBackup.Backup);
                if (r.Sucesso)
                {
                    Interlocked.Increment(ref sucessos);
                    r.Valor.Concluir();
                }
            }
        })));

        Assert.True(sucessos > 0);
        Assert.Equal(EstadoDoBackup.Ocioso, c.Estado);
        Assert.True(c.Iniciar(TipoDeOperacaoDeBackup.Backup).Sucesso);
    }

    [Theory]
    [InlineData(EstadoDoBackup.Ocioso, TipoDeEscrita.Estrutural, false)]
    [InlineData(EstadoDoBackup.Ocioso, TipoDeEscrita.Conteudo, false)]
    [InlineData(EstadoDoBackup.FazendoBackup, TipoDeEscrita.Estrutural, true)]
    [InlineData(EstadoDoBackup.FazendoBackup, TipoDeEscrita.Conteudo, false)]
    [InlineData(EstadoDoBackup.PreparandoRestauracao, TipoDeEscrita.Estrutural, true)]
    [InlineData(EstadoDoBackup.PreparandoRestauracao, TipoDeEscrita.Conteudo, false)]
    [InlineData(EstadoDoBackup.AguardandoReinicio, TipoDeEscrita.Estrutural, true)]
    [InlineData(EstadoDoBackup.AguardandoReinicio, TipoDeEscrita.Conteudo, true)]
    public void Matriz_de_bloqueio_por_estado_e_tipo_de_escrita(EstadoDoBackup estado, TipoDeEscrita tipo, bool recusa)
    {
        var c = new CoordenadorDeBackup();
        using var operacao = LevarAo(c, estado);

        var erro = c.RecusarEscrita(tipo);

        Assert.Equal(recusa, erro is not null);
        if (erro is { } e)
        {
            Assert.Equal(CodigosDeErro.Backup.OperacaoBloqueada, e.Codigo);
            Assert.Equal("operacao_bloqueada_pelo_backup", e.Codigo.Valor);
            Assert.EndsWith(".", e.Mensagem);
            Assert.DoesNotContain(@"\", e.Mensagem);
            Assert.Contains("nada foi gravado", e.Mensagem); // diz a consequencia
        }
    }

    [Fact]
    public void A_mensagem_de_bloqueio_diz_o_que_esta_em_andamento_e_o_que_fazer()
    {
        var c = new CoordenadorDeBackup();
        using (LevarAo(c, EstadoDoBackup.FazendoBackup))
        {
            Assert.Contains("fazendo um backup", c.RecusarEscrita(TipoDeEscrita.Estrutural)!.Value.Mensagem);
        }

        using (LevarAo(c, EstadoDoBackup.PreparandoRestauracao))
        {
            Assert.Contains("preparando a restauracao", c.RecusarEscrita(TipoDeEscrita.Estrutural)!.Value.Mensagem);
        }

        using (LevarAo(c, EstadoDoBackup.AguardandoReinicio))
        {
            var mensagem = c.RecusarEscrita(TipoDeEscrita.Conteudo)!.Value.Mensagem;
            Assert.Contains("agendada", mensagem);
            Assert.Contains("reinicie", mensagem);
            Assert.Contains("desista", mensagem);
        }
    }

    [Fact]
    public void O_bloqueio_libera_ao_fim_do_backup_inclusive_depois_de_falha_ou_cancelamento()
    {
        var c = new CoordenadorDeBackup();
        foreach (var terminar in new Action<IOperacaoDeBackup>[] { o => o.Concluir(), o => o.Falhar(), o => o.Cancelar(), o => o.Dispose() })
        {
            var operacao = Iniciar(c, TipoDeOperacaoDeBackup.Backup);
            Assert.NotNull(c.RecusarEscrita(TipoDeEscrita.Estrutural));

            terminar(operacao);

            Assert.Null(c.RecusarEscrita(TipoDeEscrita.Estrutural));
        }
    }

    [Fact]
    public void Tipos_fora_do_enum_sao_defeito()
    {
        var c = new CoordenadorDeBackup();

        Assert.Throws<ArgumentOutOfRangeException>(() => c.Iniciar((TipoDeOperacaoDeBackup)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => c.RecusarEscrita((TipoDeEscrita)99));
    }

    /// <summary>Leva o coordenador ao estado pedido; a operacao devolvida e descartavel (Dispose nao desfaz AguardandoReinicio).</summary>
    internal static IDisposable LevarAo(CoordenadorDeBackup c, EstadoDoBackup estado)
    {
        switch (estado)
        {
            case EstadoDoBackup.Ocioso:
                return new Nada();
            case EstadoDoBackup.FazendoBackup:
                return c.Iniciar(TipoDeOperacaoDeBackup.Backup).Valor;
            case EstadoDoBackup.PreparandoRestauracao:
                return c.Iniciar(TipoDeOperacaoDeBackup.Restauracao).Valor;
            default:
                var operacao = c.Iniciar(TipoDeOperacaoDeBackup.Restauracao).Valor;
                operacao.ConcluirAguardandoReinicio(Guid.NewGuid());
                return new Desagendar(c);
        }
    }

    private sealed class Nada : IDisposable
    {
        public void Dispose()
        {
        }
    }

    private sealed class Desagendar(CoordenadorDeBackup c) : IDisposable
    {
        public void Dispose() => c.DesistirDaRestauracaoAgendada(c.RestauracaoAgendada ?? Guid.Empty);
    }
}
