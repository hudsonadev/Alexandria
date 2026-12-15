using Alexandria.Application.Erros;
using Alexandria.Domain;
using Microsoft.Extensions.Logging;

namespace Alexandria.Application.Catalogo;

/// <summary>
/// Lote sequencial sobre <see cref="IImportarUmLivro"/> (ARCHITECTURE 4.1). Um unico lote por vez (a instancia e unica no
/// app). Garantias: a falha ou excecao de um item vira <see cref="FalhaDoItem"/> e o lote segue; o cancelamento desfaz o
/// item corrente (quem limpa e o <see cref="IImportarUmLivro"/>), nao comeca os outros e devolve o resumo parcial; nada
/// que vai para o log ou para o progresso contem caminho absoluto.
/// </summary>
public sealed class ImportarLivros : IImportarLivros
{
    private const string NomeDeItemSemCaminho = "(sem nome)";

    private readonly IImportarUmLivro _importarUm;
    private readonly IListadorDePastas _pastas;
    private readonly ILogger<ImportarLivros> _log;
    private readonly MaquinaDeEstadosDoLote _maquina = new();

    public ImportarLivros(IImportarUmLivro importarUm, IListadorDePastas pastas, ILogger<ImportarLivros> log)
    {
        _importarUm = importarUm ?? throw new ArgumentNullException(nameof(importarUm));
        _pastas = pastas ?? throw new ArgumentNullException(nameof(pastas));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public EstadoDoLote Estado => _maquina.Estado;

    public async Task<Resultado<ResumoDoLote>> ExecutarAsync(
        IReadOnlyList<string> caminhos, IResolvedorDeDuplicata? duplicatas, IProgress<ProgressoDoLote>? progresso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(caminhos);

        if (!_maquina.Aplicar(EventoDoLote.Iniciar))
        {
            return Resultado<ResumoDoLote>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Lote.LoteEmAndamento));
        }

        try
        {
            // O cancelamento muda o estado na hora, de qualquer thread; o laco o enxerga no proximo ponto de checagem.
            // Todo o lote (inclusive o resolvedor de duplicata) usa um token PROPRIO, cancelado so depois da transicao para
            // Cancelando. Com o token do chamador a ordem dos callbacks nao e garantida (rodam em LIFO, por particao de
            // thread): quem registrasse depois, como o resolvedor, veria o cancelamento ainda em AguardandoDecisao.
            using var interno = new CancellationTokenSource();
            using var registro = ct.Register(() =>
            {
                _maquina.Aplicar(EventoDoLote.Cancelar);
                interno.Cancel();
            });
            var execucao = new Execucao(this, duplicatas, progresso, interno.Token);
            return Resultado<ResumoDoLote>.Ok(await execucao.RodarAsync(caminhos).ConfigureAwait(false));
        }
        finally
        {
            _maquina.Aplicar(EventoDoLote.Concluir);
        }
    }

    private sealed record Item(string Caminho, string Nome, CodigoErro? FalhaDeEntrada);

    /// <summary>Estado de UM lote: contagens, decisao "para todos" e o relatorio de progresso.</summary>
    private sealed class Execucao
    {
        private readonly ImportarLivros _pai;
        private readonly IResolvedorDeDuplicata? _duplicatas;
        private readonly IProgress<ProgressoDoLote>? _progresso;
        private readonly CancellationToken _ct;

        private readonly List<ItemImportado> _importados = [];
        private readonly List<ItemPulado> _pulados = [];
        private readonly List<FalhaDoItem> _falhas = [];
        private readonly List<string> _cancelados = [];
        private AcaoDeDuplicata? _decisaoParaTodos;
        private int _repetidosIgnorados;

        private int _total;
        private int _indice;
        private string _nome = string.Empty;
        private long _bytes;
        private FaseDoItem _fase;

        public Execucao(ImportarLivros pai, IResolvedorDeDuplicata? duplicatas, IProgress<ProgressoDoLote>? progresso, CancellationToken ct)
        {
            _pai = pai;
            _duplicatas = duplicatas;
            _progresso = progresso;
            _ct = ct;
        }

        public async Task<ResumoDoLote> RodarAsync(IReadOnlyList<string> caminhos)
        {
            var itens = Expandir(caminhos);
            _total = itens.Count;

            for (var i = 0; i < itens.Count; i++)
            {
                if (_ct.IsCancellationRequested)
                {
                    MarcarCancelados(itens, i);
                    break;
                }

                if (!await ProcessarAsync(itens[i], i + 1).ConfigureAwait(false))
                {
                    MarcarCancelados(itens, i);
                    break;
                }
            }

            return new ResumoDoLote(_total, _importados, _pulados, _falhas, _cancelados, _repetidosIgnorados);
        }

        private void MarcarCancelados(List<Item> itens, int primeiro)
        {
            _cancelados.AddRange(itens.Skip(primeiro).Select(i => i.Nome));
            _pai._log.LogInformation("Importacao em lote cancelada: {NaoImportados} de {Total} arquivos nao entraram.", _cancelados.Count, _total);
        }

        /// <summary>Lista os itens da fila: arquivos como vieram, pastas expandidas (sem recursao), repetidos da lista ignorados.</summary>
        private List<Item> Expandir(IReadOnlyList<string> caminhos)
        {
            var itens = new List<Item>();
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var caminho in caminhos)
            {
                if (string.IsNullOrWhiteSpace(caminho))
                {
                    itens.Add(new Item(string.Empty, NomeDeItemSemCaminho, CodigosDeErro.Armazenamento.OrigemInvalida));
                    continue;
                }

                if (!vistos.Add(Normalizar(caminho)))
                {
                    _repetidosIgnorados++;
                    continue;
                }

                switch (_pai._pastas.Classificar(caminho))
                {
                    case TipoDeOrigem.Pasta:
                        AdicionarPdfsDaPasta(caminho, itens, vistos);
                        break;
                    case TipoDeOrigem.Arquivo:
                        itens.Add(new Item(caminho, NomeDe(caminho), null));
                        break;
                    default: // pasta ou arquivo que nao existe: falha so dele, sem tentar copiar
                        itens.Add(new Item(caminho, NomeDe(caminho), CodigosDeErro.Armazenamento.OrigemInexistente));
                        break;
                }
            }

            return itens;
        }

        private void AdicionarPdfsDaPasta(string pasta, List<Item> itens, HashSet<string> vistos)
        {
            IReadOnlyList<string> pdfs;
            try
            {
                pdfs = _pai._pastas.ListarPdfs(pasta);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _pai._log.LogWarning(e, "Importacao em lote: nao foi possivel listar a pasta {Nome}.", NomeDe(pasta));
                itens.Add(new Item(pasta, NomeDe(pasta), CodigosDeErro.Lote.PastaIlegivel));
                return;
            }

            foreach (var pdf in pdfs)
            {
                if (vistos.Add(Normalizar(pdf)))
                {
                    itens.Add(new Item(pdf, NomeDe(pdf), null));
                }
                else
                {
                    _repetidosIgnorados++;
                }
            }
        }

        /// <summary>Processa um item. Devolve false se o cancelamento interrompeu o item (e nenhum outro deve comecar).</summary>
        private async Task<bool> ProcessarAsync(Item item, int indice)
        {
            _indice = indice;
            _nome = item.Nome;
            _bytes = 0;
            _fase = FaseDoItem.Copiando;

            try
            {
                var falha = item.FalhaDeEntrada is { } codigo ? codigo : await ImportarOuPularAsync(item).ConfigureAwait(false);
                if (falha is { } erro)
                {
                    RegistrarFalha(item, erro);
                }
                return true;
            }
            catch (OperationCanceledException) when (_ct.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _pai._log.LogError(e, "Importacao em lote: erro inesperado em {Nome}.", item.Nome);
                RegistrarFalha(item, CodigosDeErro.Lote.ErroInesperado);
                return true;
            }
        }

        /// <summary>Devolve o codigo da falha, ou null se o item terminou bem (importado ou pulado por decisao).</summary>
        private async Task<CodigoErro?> ImportarOuPularAsync(Item item)
        {
            var primeira = await _pai._importarUm.ExecutarAsync(item.Caminho, false, new Andamento(this), _ct).ConfigureAwait(false);
            if (primeira.Falhou)
            {
                return primeira.Erro.Codigo;
            }

            if (primeira.Valor.Desfecho == DesfechoDaImportacao.Importado)
            {
                RegistrarImportado(item, primeira.Valor.Livro);
                return null;
            }

            var decisao = await DecidirAsync(item, primeira.Valor.Livro).ConfigureAwait(false);
            if (decisao.Falhou)
            {
                return decisao.Erro.Codigo;
            }

            if (decisao.Valor == AcaoDeDuplicata.Pular)
            {
                _pulados.Add(new ItemPulado(item.Nome, primeira.Valor.Livro.Titulo));
                _pai._log.LogInformation("Importacao em lote: {Nome} pulado por duplicata.", item.Nome);
                Relatar(FaseDoItem.Concluido, null);
                return null;
            }

            var segunda = await _pai._importarUm.ExecutarAsync(item.Caminho, true, new Andamento(this), _ct).ConfigureAwait(false);
            if (segunda.Falhou)
            {
                return segunda.Erro.Codigo;
            }

            RegistrarImportado(item, segunda.Valor.Livro);
            return null;
        }

        /// <summary>
        /// A decisao ja dada "para os outros" vale sem perguntar; sem resolvedor a politica segura e pular. Excecao do
        /// resolvedor vira falha do item (o lote segue e a proxima duplicata pergunta de novo); cancelamento propaga.
        /// </summary>
        private async Task<Resultado<AcaoDeDuplicata>> DecidirAsync(Item item, Livro existente)
        {
            if (_decisaoParaTodos is { } paraTodos)
            {
                return Resultado<AcaoDeDuplicata>.Ok(paraTodos);
            }

            if (_duplicatas is null)
            {
                return Resultado<AcaoDeDuplicata>.Ok(AcaoDeDuplicata.Pular);
            }

            _ct.ThrowIfCancellationRequested();
            if (!_pai._maquina.Aplicar(EventoDoLote.PedirDecisao))
            {
                _ct.ThrowIfCancellationRequested(); // so recusa se o cancelamento chegou entre a checagem e o pedido
                throw new InvalidOperationException("O lote nao estava em andamento ao pedir a decisao de duplicata.");
            }

            try
            {
                Relatar(FaseDoItem.AguardandoDecisao, null);
                var restantes = _total - _indice;
                var decisao = await _duplicatas.ResolverAsync(existente, item.Caminho, restantes, _ct).ConfigureAwait(false);
                if (!Enum.IsDefined(decisao.Acao))
                {
                    throw new InvalidOperationException("O resolvedor devolveu uma acao de duplicata invalida.");
                }

                if (decisao.AplicarAosDemais)
                {
                    _decisaoParaTodos = decisao.Acao;
                }

                return Resultado<AcaoDeDuplicata>.Ok(decisao.Acao);
            }
            catch (OperationCanceledException) when (_ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                _pai._log.LogWarning(e, "Importacao em lote: a decisao de duplicata falhou para {Nome}.", item.Nome);
                return Resultado<AcaoDeDuplicata>.Falha(CodigosDeErro.ErroPadrao(CodigosDeErro.Lote.DecisaoDeDuplicataFalhou));
            }
            finally
            {
                _pai._maquina.Aplicar(EventoDoLote.ReceberDecisao);
            }
        }

        private void RegistrarImportado(Item item, Livro livro)
        {
            _importados.Add(new ItemImportado(item.Nome, livro));
            Relatar(FaseDoItem.Concluido, null);
        }

        private void RegistrarFalha(Item item, CodigoErro codigo)
        {
            var falha = new FalhaDoItem(item.Nome, codigo);
            _falhas.Add(falha);
            _pai._log.LogWarning("Importacao em lote: {Nome} nao entrou ({Codigo}).", item.Nome, codigo.Valor);
            Relatar(FaseDoItem.Concluido, falha);
        }

        private void Relatar(FaseDoItem fase, FalhaDoItem? ultimaFalha)
        {
            _fase = fase;
            _progresso?.Report(new ProgressoDoLote(
                _pai._maquina.Estado, _indice, _total, _nome, fase, _bytes,
                _importados.Count, _pulados.Count, _falhas.Count, ultimaFalha));
        }

        /// <summary>Andamento do livro corrente: bytes so crescem dentro do item (a segunda copia de um repetido nao os faz recuar).</summary>
        private sealed class Andamento(Execucao execucao) : IProgress<AndamentoDoLivro>
        {
            public void Report(AndamentoDoLivro andamento)
            {
                execucao._bytes = Math.Max(execucao._bytes, andamento.BytesCopiados);
                execucao.Relatar(Converter(andamento.Fase), null);
            }

            private static FaseDoItem Converter(FaseDaImportacao fase) => fase switch
            {
                FaseDaImportacao.Copiando => FaseDoItem.Copiando,
                FaseDaImportacao.Inspecionando => FaseDoItem.Inspecionando,
                FaseDaImportacao.Extraindo => FaseDoItem.Extraindo,
                FaseDaImportacao.Gravando => FaseDoItem.Gravando,
                _ => throw new ArgumentOutOfRangeException(nameof(fase)),
            };
        }
    }

    private static string NomeDe(string caminho) => Path.GetFileName(caminho.TrimEnd('\\', '/')) is { Length: > 0 } nome ? nome : NomeDeItemSemCaminho;

    private static string Normalizar(string caminho)
    {
        try
        {
            return Path.GetFullPath(caminho).TrimEnd('\\', '/');
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return caminho; // caminho invalido: a falha vem do armazenamento, com codigo tipado
        }
    }
}
