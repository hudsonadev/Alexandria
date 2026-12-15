using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Application.Persistencia;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;
using Alexandria.Infrastructure.Instancia;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Data.Sqlite;

namespace Alexandria.Infrastructure.Backup;

/// <summary>
/// A ROTINA DE RECUPERACAO da restauracao (E6-4, ARCHITECTURE 5.5, passos 3 a 5). Roda no INICIO da partida, no processo unico (so a
/// primeira instancia: <see cref="IPosseDaInstancia"/>), ANTES de qualquer conexao com o banco, de qualquer arquivo de <c>dados\</c> aberto e
/// de qualquer criacao de pasta (criar uma <c>dados\</c> vazia por cima de uma troca interrompida a estragaria).
///
/// O que faz: procura <c>temp\restauracao-*</c> (e <c>&lt;raiz&gt;\restauracao-*</c>, a area irma usada quando <c>temp\</c> esta em outro volume)
/// com <c>diario.json</c> e, para cada um, decide pela maquina de estados (<see cref="MaquinaDaRecuperacao"/>: estado do diario x o que
/// ha no DISCO). A troca e por renomeacoes na mesma unidade: <c>dados</c> para <c>dados.anterior</c>, depois <c>restauracao-&lt;id&gt;\dados</c>
/// para <c>dados</c>. O diario recebe <c>trocando</c> ANTES da primeira renomeacao (write-ahead). O banco novo e conferido (hash,
/// <c>quick_check</c>, <c>foreign_key_check</c>, identidade, contagens) e SO ENTAO <c>dados.anterior</c>, a area e o diario sao apagados.
/// Qualquer falha depois de <c>trocando</c> devolve <c>dados.anterior</c> e informa o erro tipado. <c>dados.anterior</c> serve so para
/// recuperacao: nada na interface o oferece como "desfazer" (DEC-013).
///
/// Seguranca: nenhum caminho vem de dentro do diario. Tudo e reconstruido da raiz do aplicativo, dos nomes fixos (<c>dados</c>,
/// <c>dados.anterior</c>) e do guid de 32 hex validado (o do nome da pasta e o do diario precisam ser o mesmo). So <c>dados</c>, as areas
/// <c>restauracao-*</c> e <c>dados.anterior</c>/<c>dados.falha-*</c> sao tocados: <c>config.json</c>, <c>logs\</c> e o resto de <c>temp\</c>, nunca.
///
/// Idempotente: rodar de novo depois de qualquer interrupcao (ou depois de terminar) leva ao mesmo resultado. Nao apaga nada em duvida.
/// O registro (<see cref="ResultadoDaRecuperacao.Eventos"/>) so tem estados, passos, guids e numeros: nenhum caminho do usuario.
/// </summary>
public sealed partial class RecuperacaoDeRestauracao
{
    public const string NomeDaPastaAnterior = DiarioDaRestauracao.PastaAnterior;
    public const string PrefixoDaPastaDescartada = "dados.falha-";

    private readonly PastasDoAplicativo _pastas;
    private readonly TimeProvider _relogio;
    private readonly OpcoesDaRecuperacao _opcoes;

    public RecuperacaoDeRestauracao(PastasDoAplicativo pastas, TimeProvider relogio)
        : this(pastas, relogio, new OpcoesDaRecuperacao())
    {
    }

    internal RecuperacaoDeRestauracao(PastasDoAplicativo pastas, TimeProvider relogio, OpcoesDaRecuperacao opcoes)
    {
        ArgumentNullException.ThrowIfNull(pastas);
        ArgumentNullException.ThrowIfNull(relogio);
        ArgumentNullException.ThrowIfNull(opcoes);
        _pastas = pastas;
        _relogio = relogio;
        _opcoes = opcoes;
    }

    [GeneratedRegex("^dados\\.falha-[0-9a-f]{32}$")]
    private static partial Regex PadraoDaPastaDescartada();

    /// <summary>
    /// Recupera. Nao lanca para falha de arquivo ou de banco: o desfecho vem no resultado. Outra instancia viva = nada e feito.
    /// </summary>
    public ResultadoDaRecuperacao Executar(IPosseDaInstancia instancia)
    {
        ArgumentNullException.ThrowIfNull(instancia);
        var execucao = new Execucao(_pastas, _relogio, _opcoes);
        return instancia.EhPrimeira ? execucao.Rodar() : execucao.OutraInstanciaViva();
    }

    private static bool Recuperavel(Exception e) => e is not (MorteSimuladaException or OutOfMemoryException);

    private sealed record AreaAchada(string Pasta, bool NaRaizDoApp, Guid Id);

    private sealed class Execucao
    {
        private readonly PastasDoAplicativo _pastas;
        private readonly TimeProvider _relogio;
        private readonly OpcoesDaRecuperacao _opcoes;
        private readonly List<EventoDaRecuperacao> _eventos = [];

        public Execucao(PastasDoAplicativo pastas, TimeProvider relogio, OpcoesDaRecuperacao opcoes)
        {
            _pastas = pastas;
            _relogio = relogio;
            _opcoes = opcoes;
        }

        private string Dados => _pastas.Dados;

        private string Anterior => Path.Combine(_pastas.Raiz, NomeDaPastaAnterior);

        private string Descartada(Guid id) => Path.Combine(_pastas.Raiz, PrefixoDaPastaDescartada + id.ToString("N"));

        private void Registrar(bool grave, string texto) => _eventos.Add(new EventoDaRecuperacao(grave, texto));

        public ResultadoDaRecuperacao OutraInstanciaViva()
        {
            Registrar(false, "Outra instancia esta viva: a recuperacao da restauracao nao roda");
            return Resultado(DesfechoDaRecuperacao.OutraInstanciaViva);
        }

        private ResultadoDaRecuperacao Resultado(
            DesfechoDaRecuperacao desfecho, DiarioDaRestauracao? diario = null, CodigoErro? erro = null, bool comContagens = false) =>
            new(
                desfecho,
                diario?.Id,
                diario?.BackupDeOrigem,
                comContagens ? diario?.Contagens : null,
                erro is { } c ? CodigosDeErro.ErroPadrao(c) : null,
                [.. _eventos]);

        // ------------------------------------------------------------------ roteiro

        public ResultadoDaRecuperacao Rodar()
        {
            try
            {
                return RodarInterno();
            }
            catch (Exception e) when (Recuperavel(e))
            {
                Registrar(true, $"Falha inesperada na recuperacao da restauracao: {e.GetType().Name} (HResult {e.HResult:X8})");
                var haRestos = Directory.Exists(Anterior) || LocalizarAreas().Count > 0;
                return !Directory.Exists(Dados) && haRestos
                    ? Resultado(DesfechoDaRecuperacao.DadosIrrecuperaveis, erro: CodigosDeErro.Restauracao.DadosIrrecuperaveis)
                    : Resultado(DesfechoDaRecuperacao.NaoRestaurado, erro: CodigosDeErro.Restauracao.TrocaFalhou);
            }
        }

        private ResultadoDaRecuperacao RodarInterno()
        {
            if (!Directory.Exists(_pastas.Raiz))
            {
                return Resultado(DesfechoDaRecuperacao.NadaAFazer);
            }

            var comDiario = new List<(AreaAchada Area, LeituraDoDiario Leitura)>();
            foreach (var area in LocalizarAreas())
            {
                ApagarArquivo(Path.Combine(area.Pasta, DiarioDaRestauracao.NomeDoTemporario));
                if (Path.Exists(Path.Combine(area.Pasta, DiarioDaRestauracao.NomeDoArquivo)))
                {
                    comDiario.Add((area, LerComTentativas(area)));
                }
            }

            var resultados = new List<ResultadoDaRecuperacao>();
            foreach (var (area, leitura) in Ordenar(comDiario, out var maisNovoPronto))
            {
                if (leitura.Diario is { Estado: EstadoDoDiario.ProntoParaTrocar } pronto && pronto.Id != maisNovoPronto)
                {
                    Registrar(false, $"Restauracao {pronto.Id:N}: substituida por outra mais nova; area descartada");
                    ApagarDiarioEArea(area);
                    continue;
                }

                resultados.Add(Processar(area, leitura));
            }

            if (comDiario.Count == 0)
            {
                var semDiario = ConferirSemDiario();
                if (semDiario is not null)
                {
                    resultados.Add(semDiario);
                }
            }

            var resultado = Agregar(resultados);
            if (resultado.Desfecho != DesfechoDaRecuperacao.DadosIrrecuperaveis)
            {
                VarrerSobras();
            }

            return resultado with { Eventos = [.. _eventos] };
        }

        private ResultadoDaRecuperacao Agregar(List<ResultadoDaRecuperacao> resultados)
        {
            var escolhido =
                resultados.FirstOrDefault(r => r.Desfecho == DesfechoDaRecuperacao.DadosIrrecuperaveis)
                ?? resultados.LastOrDefault(r => r.Desfecho == DesfechoDaRecuperacao.Restaurado)
                ?? resultados.LastOrDefault(r => r.Desfecho == DesfechoDaRecuperacao.NaoRestaurado);
            return escolhido is null ? Resultado(DesfechoDaRecuperacao.NadaAFazer) : escolhido with { Eventos = [.. _eventos] };
        }

        /// <summary>Diarios ilegiveis primeiro; depois os legiveis em ordem de criacao, com o MAIS NOVO "pronto" por ultimo (ele vence os outros "prontos").</summary>
        private static List<(AreaAchada Area, LeituraDoDiario Leitura)> Ordenar(
            List<(AreaAchada Area, LeituraDoDiario Leitura)> itens, out Guid? maisNovoPronto)
        {
            maisNovoPronto = itens
                .Where(i => i.Leitura.Diario is { Estado: EstadoDoDiario.ProntoParaTrocar })
                .OrderBy(i => i.Leitura.Diario!.CriadoEm).ThenBy(i => i.Leitura.Diario!.Id)
                .Select(i => (Guid?)i.Leitura.Diario!.Id)
                .LastOrDefault();
            return [.. itens
                .OrderBy(i => i.Leitura.Diario is null ? 0 : i.Leitura.Diario.Estado == EstadoDoDiario.ProntoParaTrocar ? 2 : 1)
                .ThenBy(i => i.Leitura.Diario?.CriadoEm ?? DateTimeOffset.MinValue)
                .ThenBy(i => i.Area.Id)];
        }

        // ------------------------------------------------------------------ descoberta

        private List<AreaAchada> LocalizarAreas()
        {
            var achadas = new List<AreaAchada>();
            foreach (var (pasta, naRaiz) in new[] { (_pastas.Temporaria, false), (_pastas.Raiz, true) })
            {
                try
                {
                    if (!Directory.Exists(pasta))
                    {
                        continue;
                    }

                    foreach (var caminho in Directory.EnumerateDirectories(pasta, PrepararRestauracao.PrefixoDaArea + "*"))
                    {
                        var info = new DirectoryInfo(caminho);
                        if (!AreasOrfasDeRestauracao.PadraoDaArea().IsMatch(info.Name) || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                        {
                            continue;
                        }

                        achadas.Add(new AreaAchada(caminho, naRaiz, Guid.ParseExact(info.Name[PrepararRestauracao.PrefixoDaArea.Length..], "N")));
                    }
                }
                catch (Exception e) when (Recuperavel(e) && LeitorDePacote.EhFalhaDeArquivo(e))
                {
                    Registrar(true, $"Nao foi possivel listar as areas de restauracao: {e.GetType().Name}");
                }
            }

            return achadas;
        }

        private LeituraDoDiario LerComTentativas(AreaAchada area)
        {
            var espera = _opcoes.EsperaInicial;
            for (var tentativa = 1; ; tentativa++)
            {
                var leitura = ArquivoDoDiario.Ler(area.Pasta, area.Id, area.NaRaizDoApp);
                if (leitura.Problema != ProblemaDoDiario.Inacessivel || tentativa >= _opcoes.Tentativas)
                {
                    return leitura;
                }

                _opcoes.Esperar(espera);
                espera += espera;
            }
        }

        private SituacaoDoDisco LerDisco(AreaAchada area, out bool estranho)
        {
            var algoEstranho = false;
            var situacao = new SituacaoDoDisco(
                Pasta(Dados, ref algoEstranho),
                Pasta(Anterior, ref algoEstranho),
                Pasta(Path.Combine(area.Pasta, PrepararRestauracao.NomeDaPastaDeDadosDaArea), ref algoEstranho));
            estranho = algoEstranho;
            return situacao;

            static bool Pasta(string caminho, ref bool estranho)
            {
                if (Directory.Exists(caminho))
                {
                    if ((new DirectoryInfo(caminho).Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        estranho = true; // atalho no lugar de pasta: nao se renomeia nem se apaga
                    }

                    return true;
                }

                if (File.Exists(caminho))
                {
                    estranho = true; // arquivo no lugar de pasta
                }

                return false;
            }
        }

        /// <summary>Sem nenhum diario: so interessa o caso "dados sumiu e dados.anterior existe", que e devolvido (renomear nao apaga nada).</summary>
        private ResultadoDaRecuperacao? ConferirSemDiario()
        {
            var temDados = Directory.Exists(Dados) || File.Exists(Dados);
            var temAnterior = Directory.Exists(Anterior);
            if (!temDados && temAnterior)
            {
                Registrar(true, "Nao ha diario, dados nao existe e dados.anterior existe: devolvendo a copia anterior");
                return Mover(Anterior, Dados, PassoDaRecuperacao.RestaurarAnterior)
                    ? Resultado(DesfechoDaRecuperacao.NaoRestaurado, erro: CodigosDeErro.Restauracao.TrocaFalhou)
                    : Resultado(DesfechoDaRecuperacao.DadosIrrecuperaveis, erro: CodigosDeErro.Restauracao.DadosIrrecuperaveis);
            }

            if (temDados && temAnterior)
            {
                Registrar(true, "Ha dados.anterior sem diario e com dados presentes: preservada, nada apagado");
            }

            return null;
        }

        /// <summary>Sobras sem dono: areas orfas (so as SEM diario, pela politica do E6-3, mais as vazias) e pastas dados.falha-* descartadas.</summary>
        private void VarrerSobras()
        {
            try
            {
                var removidas = new AreasOrfasDeRestauracao(_pastas, _relogio, _opcoes.IdadeMinimaDaAreaOrfa, removerVaziasAgora: true).Limpar();
                if (removidas > 0)
                {
                    Registrar(false, $"{removidas} area(s) de restauracao sem diario removida(s)");
                }

                if (Directory.Exists(Dados) && !Directory.Exists(Anterior))
                {
                    foreach (var pasta in Directory.EnumerateDirectories(_pastas.Raiz, PrefixoDaPastaDescartada + "*"))
                    {
                        var info = new DirectoryInfo(pasta);
                        if (PadraoDaPastaDescartada().IsMatch(info.Name) && (info.Attributes & FileAttributes.ReparsePoint) == 0
                            && ApagarComTentativas(pasta))
                        {
                            Registrar(false, "Pasta de dados descartada de uma restauracao que falhou foi removida");
                        }
                    }
                }
            }
            catch (Exception e) when (Recuperavel(e) && LeitorDePacote.EhFalhaDeArquivo(e))
            {
                Registrar(true, $"Nao foi possivel varrer as sobras da restauracao: {e.GetType().Name}");
            }
        }

        // ------------------------------------------------------------------ decisao e acao

        private ResultadoDaRecuperacao Processar(AreaAchada area, LeituraDoDiario leitura)
        {
            var diario = leitura.Diario;
            var disco = LerDisco(area, out var estranho);
            var estadoTexto = diario is null ? "ilegivel(" + leitura.Problema + ")" : TextoDoEstado.Para(diario.Estado);
            Registrar(false, $"Restauracao {area.Id:N}: estado {estadoTexto}; disco dados={Bit(disco.Dados)} anterior={Bit(disco.Anterior)} area={Bit(disco.Area)}");

            if (estranho)
            {
                Registrar(true, "Um atalho ou arquivo ocupa o lugar de uma pasta da restauracao: nada foi alterado");
                return Ambiguo(diario, disco, CodigosDeErro.Restauracao.EstadoAmbiguo);
            }

            if (leitura.Problema == ProblemaDoDiario.Inacessivel)
            {
                Registrar(true, "O diario nao pode ser lido agora: nada foi alterado");
                return Ambiguo(null, disco, CodigosDeErro.Restauracao.DiarioInvalido);
            }

            var aindaNaoTrocou = diario?.Estado is EstadoDoDiario.ProntoParaTrocar or EstadoDoDiario.Preparando;
            if (disco.Dados && (disco.Anterior || disco.Area) && !aindaNaoTrocou && EhEsqueletoVazio(Dados))
            {
                // Uma "dados" que so tem pastas vazias, ao lado de dados.anterior ou da area: sobra de um GarantirCriadas depois de uma troca
                // interrompida. Nao ha nada nela para perder; sai do caminho para a troca poder ser completada ou desfeita.
                Registrar(true, "dados e um esqueleto vazio ao lado de uma troca interrompida: removido");
                if (!ApagarComTentativas(Dados))
                {
                    return Ambiguo(diario, disco, CodigosDeErro.Restauracao.EstadoAmbiguo);
                }

                disco = disco with { Dados = false };
            }

            var (acao, erroDaTabela) = MaquinaDaRecuperacao.Decidir(diario?.Estado, disco);
            Registrar(false, $"Restauracao {area.Id:N}: acao {acao}");
            var codigo = diario is { Erro: { } texto, Estado: EstadoDoDiario.Revertendo or EstadoDoDiario.Falhou }
                ? new CodigoErro(texto)
                : erroDaTabela ?? CodigosDeErro.Restauracao.TrocaFalhou;

            return acao switch
            {
                AcaoDaRecuperacao.Trocar => Trocar(area, diario!, soSegunda: false),
                AcaoDaRecuperacao.CompletarTroca => Trocar(area, diario!, soSegunda: true),
                AcaoDaRecuperacao.ConferirETerminar => ConferirETerminar(area, diario!, completo: diario!.Estado is EstadoDoDiario.Trocando or EstadoDoDiario.Trocado),
                AcaoDaRecuperacao.TerminarLimpeza => TerminarLimpeza(area, diario!),
                AcaoDaRecuperacao.Reverter => Reverter(area, diario!, codigo),
                AcaoDaRecuperacao.RestaurarAnterior => RestaurarAnterior(area, diario, codigo),
                AcaoDaRecuperacao.Cancelar => Cancelar(area, diario, codigo),
                AcaoDaRecuperacao.FinalizarFalha => FinalizarFalha(area, diario!, codigo),
                _ => Ambiguo(diario, disco, codigo),
            };

            static string Bit(bool b) => b ? "1" : "0";
        }

        private ResultadoDaRecuperacao Ambiguo(DiarioDaRestauracao? diario, SituacaoDoDisco disco, CodigoErro codigo)
        {
            Registrar(true, "Estado ambiguo ou impossivel: nada foi trocado nem apagado");
            return disco.Dados
                ? Resultado(DesfechoDaRecuperacao.NaoRestaurado, diario, codigo)
                : Resultado(DesfechoDaRecuperacao.DadosIrrecuperaveis, diario, CodigosDeErro.Restauracao.DadosIrrecuperaveis);
        }

        private ResultadoDaRecuperacao Cancelar(AreaAchada area, DiarioDaRestauracao? diario, CodigoErro codigo)
        {
            Registrar(true, $"Restauracao cancelada ({codigo.Valor}); dados nao foi tocado");
            ApagarDiarioEArea(area);
            return Resultado(DesfechoDaRecuperacao.NaoRestaurado, diario, codigo);
        }

        private ResultadoDaRecuperacao FinalizarFalha(AreaAchada area, DiarioDaRestauracao diario, CodigoErro codigo)
        {
            Registrar(true, $"Restauracao que ja havia falhado ({codigo.Valor}): limpando");
            ApagarComTentativas(Descartada(diario.Id));
            ApagarDiarioEArea(area);
            return Resultado(DesfechoDaRecuperacao.NaoRestaurado, diario, codigo);
        }

        // ------------------------------------------------------------------ a troca

        private ResultadoDaRecuperacao Trocar(AreaAchada area, DiarioDaRestauracao diario, bool soSegunda)
        {
            var problema = RevalidarArea(area, diario);
            if (problema is not null)
            {
                Registrar(true, "A revalidacao da area preparada falhou: " + problema);
                return soSegunda
                    ? RestaurarAnterior(area, diario, CodigosDeErro.Restauracao.AreaAlterada)
                    : Cancelar(area, diario, CodigosDeErro.Restauracao.AreaAlterada);
            }

            var areaDados = Path.Combine(area.Pasta, PrepararRestauracao.NomeDaPastaDeDadosDaArea);
            if (!soSegunda)
            {
                // WRITE-AHEAD: o estado "trocando" fica no disco ANTES da primeira renomeacao.
                if (!Gravar(area, diario.Com(EstadoDoDiario.Trocando), PassoDaRecuperacao.EscreverTrocando))
                {
                    return Cancelar(area, diario, CodigosDeErro.Restauracao.TrocaFalhou);
                }

                if (!Mover(Dados, Anterior, PassoDaRecuperacao.MoverDadosParaAnterior))
                {
                    return Reverter(area, diario, CodigosDeErro.Restauracao.TrocaFalhou);
                }
            }

            if (!Mover(areaDados, Dados, PassoDaRecuperacao.MoverAreaParaDados))
            {
                return Reverter(area, diario, CodigosDeErro.Restauracao.TrocaFalhou);
            }

            Gravar(area, diario.Com(EstadoDoDiario.Trocado), PassoDaRecuperacao.EscreverTrocado);
            return ConferirETerminar(area, diario, completo: true);
        }

        private ResultadoDaRecuperacao ConferirETerminar(AreaAchada area, DiarioDaRestauracao diario, bool completo)
        {
            var problema = Passo(PassoDaRecuperacao.ConferirBancoNovo, () => ConferirBancoNovo(diario, completo));
            if (problema is not null)
            {
                Registrar(true, "O banco restaurado nao passou na conferencia: " + problema);
                return Reverter(area, diario, CodigosDeErro.Restauracao.TrocaFalhou);
            }

            Gravar(area, diario.Com(EstadoDoDiario.Concluido), PassoDaRecuperacao.EscreverConcluido);
            return Terminar(area, diario);
        }

        private ResultadoDaRecuperacao TerminarLimpeza(AreaAchada area, DiarioDaRestauracao diario)
        {
            // Aqui o aplicativo pode ja ter aberto o banco depois da troca: so quick_check (o hash nao vale mais).
            var problema = ConferirBancoNovo(diario, completo: false);
            if (problema is not null)
            {
                Registrar(true, "O banco restaurado nao passou na conferencia antes da limpeza; a copia anterior foi preservada: " + problema);
                return Resultado(DesfechoDaRecuperacao.NaoRestaurado, diario, CodigosDeErro.Restauracao.TrocaFalhou);
            }

            return Terminar(area, diario);
        }

        /// <summary>O banco novo ja foi conferido: apaga a copia anterior, depois o diario e a area. Se algo nao puder ser apagado, fica para a proxima partida.</summary>
        private ResultadoDaRecuperacao Terminar(AreaAchada area, DiarioDaRestauracao diario)
        {
            var anteriorApagada = true;
            if (Directory.Exists(Anterior))
            {
                anteriorApagada = Passo(PassoDaRecuperacao.ApagarAnterior, () => ApagarComTentativas(Anterior));
            }

            if (anteriorApagada)
            {
                ApagarDiarioEArea(area);
            }
            else
            {
                Registrar(true, "dados.anterior nao pode ser apagado agora; a limpeza continua na proxima partida");
            }

            Registrar(false, $"Restauracao {diario.Id:N} concluida: {diario.Contagens.Livros} livro(s)");
            return Resultado(DesfechoDaRecuperacao.Restaurado, diario, comContagens: true);
        }

        // ------------------------------------------------------------------ desfazer

        private ResultadoDaRecuperacao Reverter(AreaAchada area, DiarioDaRestauracao diario, CodigoErro codigo)
        {
            Gravar(area, diario.Com(EstadoDoDiario.Revertendo, codigo.Valor), PassoDaRecuperacao.EscreverRevertendo);
            var disco = LerDisco(area, out _);
            if (disco.Dados && disco.Anterior)
            {
                // O "dados" que esta no caminho e o NOVO (o que nao passou); sai de la sem ser apagado ainda.
                if (!Mover(Dados, Descartada(diario.Id), PassoDaRecuperacao.DescartarDadosNovos))
                {
                    Registrar(true, "Nao foi possivel tirar a pasta nova do caminho; a copia anterior foi preservada e a reversao continua na proxima partida");
                    return Resultado(DesfechoDaRecuperacao.NaoRestaurado, diario, codigo);
                }
            }

            return RestaurarAnterior(area, diario, codigo);
        }

        /// <summary>Devolve dados.anterior como dados (se ha o que devolver), registra "falhou" e limpa; informa o erro.</summary>
        private ResultadoDaRecuperacao RestaurarAnterior(AreaAchada area, DiarioDaRestauracao? diario, CodigoErro codigo)
        {
            if (Directory.Exists(Anterior) && !Directory.Exists(Dados))
            {
                if (!Mover(Anterior, Dados, PassoDaRecuperacao.RestaurarAnterior))
                {
                    Registrar(true, "NAO foi possivel devolver dados.anterior: tudo foi preservado e a tentativa se repete na proxima partida");
                    return Resultado(DesfechoDaRecuperacao.DadosIrrecuperaveis, diario, CodigosDeErro.Restauracao.DadosIrrecuperaveis);
                }
            }

            if (diario is not null)
            {
                Gravar(area, diario.Com(EstadoDoDiario.Falhou, codigo.Valor), PassoDaRecuperacao.EscreverFalhou);
                Passo(PassoDaRecuperacao.ApagarDescartados, () => ApagarComTentativas(Descartada(diario.Id)));
            }

            Registrar(true, $"Restauracao desfeita ({codigo.Valor}); a biblioteca anterior esta em dados");
            ApagarDiarioEArea(area);
            return Resultado(DesfechoDaRecuperacao.NaoRestaurado, diario, codigo);
        }

        // ------------------------------------------------------------------ conferencias

        /// <summary>
        /// Revalida a area contra o diario: MESMO VOLUME de dados, so os arquivos do diario (nem a mais, nem a menos, sem atalhos), tamanho
        /// de cada um, SHA-256 do banco e dos PDFs (ate o limite de bytes; acima, so tamanho). null = confere.
        /// </summary>
        private string? RevalidarArea(AreaAchada area, DiarioDaRestauracao diario)
        {
            var cronometro = Stopwatch.StartNew();
            var areaDados = Path.Combine(area.Pasta, PrepararRestauracao.NomeDaPastaDeDadosDaArea);
            if (!Directory.Exists(areaDados))
            {
                return "a pasta preparada nao existe";
            }

            var volumeDosDados = _opcoes.IdentificarVolume(Dados);
            if (volumeDosDados is null || !string.Equals(volumeDosDados, _opcoes.IdentificarVolume(areaDados), StringComparison.OrdinalIgnoreCase))
            {
                return "a area preparada nao esta no mesmo volume de dados";
            }

            var esperados = new Dictionary<string, ItemDoDiario>(StringComparer.OrdinalIgnoreCase) { [diario.Banco.Caminho] = diario.Banco };
            foreach (var pdf in diario.Pdfs)
            {
                esperados[pdf.Caminho] = pdf;
            }

            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var conferirPdfs = diario.Pdfs.Sum(p => p.Tamanho) <= _opcoes.LimiteDeHashDosPdfsEmBytes;
            long bytesLidos = 0;
            var buffer = new byte[_opcoes.TamanhoDoBuffer];
            foreach (var info in new DirectoryInfo(areaDados).EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
            {
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    return "ha um atalho dentro da area preparada";
                }

                if (info is not FileInfo arquivo)
                {
                    continue;
                }

                var relativo = Path.GetRelativePath(areaDados, arquivo.FullName).Replace('\\', '/');
                if (!esperados.TryGetValue(relativo, out var esperado))
                {
                    return "ha um arquivo a mais na area preparada";
                }

                if (arquivo.Length != esperado.Tamanho)
                {
                    return "um arquivo da area preparada mudou de tamanho";
                }

                vistos.Add(relativo);
                if (relativo == diario.Banco.Caminho || conferirPdfs)
                {
                    bytesLidos += arquivo.Length;
                    if (!string.Equals(Sha256Do(arquivo.FullName, buffer), esperado.Sha256, StringComparison.Ordinal))
                    {
                        return "um arquivo da area preparada foi alterado";
                    }
                }
            }

            if (vistos.Count != esperados.Count)
            {
                return "falta um arquivo na area preparada";
            }

            Registrar(false, $"Revalidacao da area: {vistos.Count} arquivo(s), {bytesLidos} byte(s) conferidos por SHA-256, pdfs por hash={(conferirPdfs ? "sim" : "nao")}, {cronometro.ElapsedMilliseconds} ms");
            return null;
        }

        private static string Sha256Do(string caminho, byte[] buffer)
        {
            using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.SequentialScan);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int lidos;
            while ((lidos = fluxo.Read(buffer, 0, buffer.Length)) > 0)
            {
                hash.AppendData(buffer, 0, lidos);
            }

            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        /// <summary>
        /// Abre o banco que esta em <c>dados</c> (conexao do aplicativo, <c>query_only</c>, fechada logo) e confere <c>quick_check</c>,
        /// <c>foreign_key_check</c> e a identidade. Com <paramref name="completo"/> (a troca acabou de acontecer e ninguem abriu o banco desde
        /// o preparo) confere tambem o SHA-256 contra o diario, a versao do esquema, as contagens e a presenca e o tamanho dos PDFs. null = ok.
        /// </summary>
        private string? ConferirBancoNovo(DiarioDaRestauracao diario, bool completo)
        {
            var banco = _pastas.ArquivoDoBanco;
            if (!File.Exists(banco))
            {
                return "o banco restaurado nao existe";
            }

            if (completo
                && (new FileInfo(banco).Length != diario.Banco.Tamanho
                    || !string.Equals(Sha256Do(banco, new byte[_opcoes.TamanhoDoBuffer]), diario.Banco.Sha256, StringComparison.Ordinal)))
            {
                return "o banco restaurado nao e o preparado (hash diferente)";
            }

            try
            {
                using var conexao = new FabricaDeConexaoSqlite(banco).Abrir();
                Escalar(conexao, "PRAGMA query_only = ON");
                if (VerificadorDeBanco.QuickCheck(conexao).Count > 0)
                {
                    return "quick_check encontrou problemas";
                }

                if (VerificadorDeBanco.ChavesEstrangeiras(conexao).Count > 0)
                {
                    return "foreign_key_check encontrou problemas";
                }

                if (Escalar(conexao, "PRAGMA application_id") != MigradorDeBanco.ApplicationIdAlexandria)
                {
                    return "o banco restaurado nao e do ALEXANDRIA";
                }

                if (completo)
                {
                    if (Escalar(conexao, "PRAGMA user_version") != diario.VersaoDoEsquema)
                    {
                        return "a versao do esquema do banco restaurado nao e a preparada";
                    }

                    var contagens = new ContagensDoBackup(
                        (int)Escalar(conexao, "SELECT count(*) FROM book"), (int)Escalar(conexao, "SELECT count(*) FROM bookmark"),
                        (int)Escalar(conexao, "SELECT count(*) FROM highlight"), (int)Escalar(conexao, "SELECT count(*) FROM note"));
                    if (contagens != diario.Contagens)
                    {
                        return "as contagens do banco restaurado nao sao as preparadas";
                    }
                }
            }
            catch (Exception e) when (Recuperavel(e) && e is SqliteException or FalhaDePersistenciaException or IOException or InvalidOperationException)
            {
                return $"o SQLite nao conseguiu conferir o banco restaurado ({e.GetType().Name})";
            }

            if (completo)
            {
                foreach (var pdf in diario.Pdfs)
                {
                    var destino = ExtratorDoPacote.ResolverDestino(Dados, pdf.Caminho);
                    if (destino is null || !File.Exists(destino) || new FileInfo(destino).Length != pdf.Tamanho)
                    {
                        return "um PDF da biblioteca restaurada nao esta no lugar";
                    }
                }
            }

            return null;

            static long Escalar(SqliteConnection conexao, string sql)
            {
                using var comando = conexao.CreateCommand();
                comando.CommandText = sql;
                return Convert.ToInt64(comando.ExecuteScalar() ?? 0L, CultureInfo.InvariantCulture);
            }
        }

        // ------------------------------------------------------------------ operacoes de disco

        /// <summary>Executa o passo com o gancho de teste antes e depois (a morte simulada entra aqui).</summary>
        private T Passo<T>(PassoDaRecuperacao passo, Func<T> acao)
        {
            _opcoes.Gancho?.Invoke(passo, false);
            var resultado = acao();
            _opcoes.Gancho?.Invoke(passo, true);
            return resultado;
        }

        private bool Gravar(AreaAchada area, DiarioDaRestauracao diario, PassoDaRecuperacao passo)
        {
            try
            {
                return Passo(passo, () =>
                {
                    ArquivoDoDiario.Gravar(
                        area.Pasta, diario, _opcoes.CriarTemporarioDoDiario,
                        () => _opcoes.Gancho?.Invoke(PassoDaRecuperacao.DiarioGravadoNoTemporario, true));
                    return true;
                });
            }
            catch (Exception e) when (Recuperavel(e) && e is IOException or UnauthorizedAccessException)
            {
                Registrar(true, $"Nao foi possivel gravar o estado '{TextoDoEstado.Para(diario.Estado)}' no diario: {e.GetType().Name} (HResult {e.HResult:X8})");
                return false;
            }
        }

        /// <summary>Renomeia pasta com tentativas: so "em uso" (violacao de compartilhamento, bloqueio, acesso negado) e repetido; disco cheio e o resto falham de uma vez.</summary>
        private bool Mover(string origem, string destino, PassoDaRecuperacao passo)
        {
            try
            {
                return Passo(passo, () =>
                {
                    var espera = _opcoes.EsperaInicial;
                    for (var tentativa = 1; ; tentativa++)
                    {
                        try
                        {
                            _opcoes.MoverPasta(origem, destino);
                            return true;
                        }
                        catch (Exception e) when (Recuperavel(e) && EhEmUso(e) && tentativa < _opcoes.Tentativas)
                        {
                            Registrar(false, $"Passo {passo}: arquivo em uso (tentativa {tentativa} de {_opcoes.Tentativas}); aguardando {espera.TotalMilliseconds:F0} ms");
                            _opcoes.Esperar(espera);
                            espera += espera;
                        }
                    }
                });
            }
            catch (Exception e) when (Recuperavel(e) && e is IOException or UnauthorizedAccessException)
            {
                Registrar(true, $"Passo {passo} falhou: {e.GetType().Name} (HResult {e.HResult:X8})");
                return false;
            }
        }

        /// <summary>"Em uso" (32 e 33: violacao de compartilhamento e de bloqueio) e acesso negado: antivirus, indexador e OneDrive soltam sozinhos.</summary>
        private static bool EhEmUso(Exception e) =>
            e is UnauthorizedAccessException || (e is IOException and not DirectoryNotFoundException && (e.HResult & 0xFFFF) is 32 or 33);

        private bool ApagarComTentativas(string pasta)
        {
            var espera = _opcoes.EsperaInicial;
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    if (Directory.Exists(pasta))
                    {
                        _opcoes.ApagarPasta(pasta);
                    }

                    return true;
                }
                catch (Exception e) when (Recuperavel(e) && e is IOException or UnauthorizedAccessException)
                {
                    if (tentativa >= _opcoes.Tentativas)
                    {
                        Registrar(true, $"Nao foi possivel apagar uma pasta da restauracao: {e.GetType().Name} (HResult {e.HResult:X8})");
                        return false;
                    }

                    _opcoes.Esperar(espera);
                    espera += espera;
                }
            }
        }

        private void ApagarArquivo(string caminho)
        {
            try
            {
                if (File.Exists(caminho))
                {
                    File.Delete(caminho);
                }
            }
            catch (Exception e) when (Recuperavel(e) && e is IOException or UnauthorizedAccessException)
            {
                Registrar(true, $"Nao foi possivel apagar um arquivo da restauracao: {e.GetType().Name}");
            }
        }

        /// <summary>O diario primeiro (sem diario a area deixa de ser "pendente"), depois a pasta da area com o que sobrou nela.</summary>
        private void ApagarDiarioEArea(AreaAchada area)
        {
            Passo(PassoDaRecuperacao.ApagarDiario, () =>
            {
                // O conteudo ainda nao usado da area (a biblioteca nova que nao foi aplicada) sai ANTES do diario: uma morte entre os dois
                // passos nao pode deixar uma area com dados e sem diario (que so a varredura de orfas, horas depois, removeria).
                var naoUsada = Path.Combine(area.Pasta, DiarioDaRestauracao.PastaDeDados);
                if (Directory.Exists(naoUsada))
                {
                    ApagarComTentativas(naoUsada);
                }

                ApagarArquivo(Path.Combine(area.Pasta, DiarioDaRestauracao.NomeDoArquivo));
                ApagarArquivo(Path.Combine(area.Pasta, DiarioDaRestauracao.NomeDoTemporario));
                return true;
            });
            Passo(PassoDaRecuperacao.ApagarArea, () => ApagarComTentativas(area.Pasta));
        }

        private static bool EhEsqueletoVazio(string pasta)
        {
            try
            {
                return !Directory.EnumerateFiles(pasta, "*", SearchOption.AllDirectories).Any()
                    && !new DirectoryInfo(pasta).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Any(i => (i.Attributes & FileAttributes.ReparsePoint) != 0);
            }
            catch (Exception e) when (Recuperavel(e) && LeitorDePacote.EhFalhaDeArquivo(e))
            {
                return false;
            }
        }
    }
}
