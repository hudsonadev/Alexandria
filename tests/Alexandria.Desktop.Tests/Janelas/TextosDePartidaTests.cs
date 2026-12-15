using Alexandria.Desktop.Composicao;
using Alexandria.Desktop.Janelas;

namespace Alexandria.Desktop.Tests.Janelas;

/// <summary>Os textos de PARTIDA.md secao 3, palavra por palavra (criterio de aceite 2), e o caminho do log sem o nome do usuario (3).</summary>
public sealed class TextosDePartidaTests
{
    private static readonly string Logs = @"C:\Users\fulano\AppData\Local\ALEXANDRIA\logs";

    private static ModeloDaJanelaDePartida Modelo(MotivoDaFalhaDePartida motivo, string? raiz = null) =>
        TextosDePartida.Para(new FalhaDePartida(motivo, Logs, raiz, "1.0.0"));

    private static string[] Paragrafos(ModeloDaJanelaDePartida m) => [.. m.Blocos.OfType<ParagrafoDePartida>().Select(p => p.Texto)];

    [Fact]
    public void WebView2_ausente_tem_endereco_copiavel_e_nao_tem_botao_de_logs()
    {
        var m = Modelo(MotivoDaFalhaDePartida.WebView2Ausente);

        Assert.Equal("Falta o WebView2 Runtime", m.Titulo);
        Assert.Equal(
            [
                "O ALEXANDRIA usa o Microsoft Edge WebView2 Runtime para mostrar as páginas dos livros. Ele não está instalado neste computador.",
                "Nada foi baixado nem alterado.",
                "Instale pelo site da Microsoft (gratuito) e abra o ALEXANDRIA de novo:",
                "Na página, escolha “Evergreen Bootstrapper”.",
            ],
            Paragrafos(m));
        Assert.Equal(PapelDoParagrafo.Firme, m.Blocos.OfType<ParagrafoDePartida>().Single(p => p.Texto.StartsWith("Nada foi baixado")).Papel);
        Assert.Equal("https://developer.microsoft.com/microsoft-edge/webview2/", Assert.Single(m.Blocos.OfType<EnderecoDePartida>()).Url);
        Assert.Equal(SequenciaDePartida.UrlDoWebView2, m.Url);
        Assert.False(m.TemPastaDeLogs);
        Assert.Equal(480, m.Largura);
        // O endereco fica entre a instrucao e a dica da pagina.
        Assert.IsType<EnderecoDePartida>(m.Blocos[3]);
    }

    [Fact]
    public void Banco_alheio_danificado_em_uso_e_atualizacao_usam_os_textos_aprovados()
    {
        Assert.Equal("A biblioteca não foi reconhecida", Modelo(MotivoDaFalhaDePartida.BancoAlheio).Titulo);
        Assert.Equal(
            [
                "O arquivo alexandria.db, na pasta de dados, foi criado por outro programa ou está danificado.",
                "Nada foi alterado.",
                "Para começar uma biblioteca vazia, tire esse arquivo da pasta e abra o ALEXANDRIA de novo. Se tiver um backup, restaure depois pelo menu de três pontos, no alto da biblioteca.",
                @"Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs",
            ],
            Paragrafos(Modelo(MotivoDaFalhaDePartida.BancoAlheio)));

        var danificado = Modelo(MotivoDaFalhaDePartida.BancoDanificado);
        Assert.Equal("A biblioteca está danificada", danificado.Titulo);
        Assert.Equal(
            "O banco de dados, onde ficam marcadores, destaques e notas, está danificado e não pode ser lido. Seus PDFs ficam em outra pasta e não são afetados.",
            Paragrafos(danificado)[0]);
        Assert.Equal(
            "Para voltar a usar, tire o arquivo alexandria.db da pasta de dados e abra o ALEXANDRIA de novo. A biblioteca recomeça vazia; um backup (.alexandria-backup) traz tudo de volta pelo menu de três pontos, no alto da biblioteca.",
            Paragrafos(danificado)[2]);

        var emUso = Modelo(MotivoDaFalhaDePartida.BancoEmUso);
        Assert.Equal("A biblioteca está em uso por outro programa", emUso.Titulo);
        Assert.Equal("Outro programa está com o arquivo alexandria.db aberto. Em geral é um antivírus ou uma ferramenta de backup, e ele solta o arquivo sozinho.", Paragrafos(emUso)[0]);
        Assert.Equal("Espere um minuto e abra o ALEXANDRIA de novo. Se continuar, reinicie o computador.", Paragrafos(emUso)[2]);

        var atualizacao = Modelo(MotivoDaFalhaDePartida.AtualizacaoFalhou);
        Assert.Equal("Não deu para atualizar a biblioteca", atualizacao.Titulo);
        Assert.Equal(
            "Esta versão do ALEXANDRIA precisava ajustar o banco de dados, e o ajuste não terminou. A biblioteca voltou a ser como era antes.",
            Paragrafos(atualizacao)[0]);
        Assert.Equal("Abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log.", Paragrafos(atualizacao)[2]);
    }

    /// <summary>Texto da falha da copia de seguranca (E7-5, Q-10 c): APROVADO pelo gestor com o desenho das lacunas (DEC-049) e igual ao de PARTIDA.md. Este teste o trava.</summary>
    [Fact]
    public void Copia_de_seguranca_falhou_usa_o_texto_proposto()
    {
        var m = Modelo(MotivoDaFalhaDePartida.CopiaDeSegurancaFalhou);

        Assert.Equal("Não deu para proteger a biblioteca antes de atualizar", m.Titulo);
        Assert.Equal(
            "Antes de ajustar o banco de dados, o ALEXANDRIA guarda uma cópia de segurança dele, e essa cópia não pôde ser feita. Em geral falta espaço livre no disco, ou a pasta de dados não aceita gravação.",
            Paragrafos(m)[0]);
        Assert.Equal("Libere espaço no disco e abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log.", Paragrafos(m)[2]);
    }

    [Fact]
    public void Banco_mais_novo_cita_a_versao_do_aplicativo()
    {
        var m = TextosDePartida.Para(new FalhaDePartida(MotivoDaFalhaDePartida.BancoMaisNovo, Logs, null, "2.5.1"));

        Assert.Equal("A biblioteca é de uma versão mais nova", m.Titulo);
        Assert.Equal("Ela foi aberta por um ALEXANDRIA mais recente e mudou de formato. Esta versão (2.5.1) não consegue lê-la.", Paragrafos(m)[0]);
        Assert.Equal("Instale a versão mais recente do ALEXANDRIA e abra de novo.", Paragrafos(m)[2]);
    }

    [Theory]
    [InlineData(MotivoDaFalhaDePartida.BancoAlheio)]
    [InlineData(MotivoDaFalhaDePartida.BancoMaisNovo)]
    [InlineData(MotivoDaFalhaDePartida.BancoDanificado)]
    [InlineData(MotivoDaFalhaDePartida.BancoEmUso)]
    [InlineData(MotivoDaFalhaDePartida.AtualizacaoFalhou)]
    [InlineData(MotivoDaFalhaDePartida.CopiaDeSegurancaFalhou)]
    public void Janelas_de_banco_tem_Nada_foi_alterado_em_marmore_e_o_log_em_tinta3_sem_o_nome_do_usuario(MotivoDaFalhaDePartida motivo)
    {
        var m = Modelo(motivo);

        var firme = Assert.Single(m.Blocos.OfType<ParagrafoDePartida>(), p => p.Papel == PapelDoParagrafo.Firme);
        Assert.Equal("Nada foi alterado.", firme.Texto);
        var log = Assert.Single(m.Blocos.OfType<ParagrafoDePartida>(), p => p.Papel == PapelDoParagrafo.Log);
        Assert.Equal(@"Detalhes no log: %LOCALAPPDATA%\ALEXANDRIA\logs", log.Texto);
        Assert.DoesNotContain("fulano", string.Join(' ', Paragrafos(m)));
        Assert.True(m.TemPastaDeLogs);
        Assert.Equal(Logs, m.PastaDeLogs); // o Explorer recebe a pasta real; so o texto e saneado
        Assert.Equal("Fechar", m.RotuloDaSaida);
        Assert.Null(m.Url);
    }

    [Fact]
    public void Com_a_variavel_de_desenvolvimento_o_caminho_mostrado_e_a_raiz_da_variavel()
    {
        var m = Modelo(MotivoDaFalhaDePartida.BancoEmUso, raiz: @"D:\dev\dados");

        Assert.Equal(@"Detalhes no log: D:\dev\dados\logs", Paragrafos(m).Last());
        Assert.Equal(@"%LOCALAPPDATA%\ALEXANDRIA\logs", TextosDePartida.CaminhoExibidoDosLogs(null));
        Assert.Equal(@"%LOCALAPPDATA%\ALEXANDRIA\logs", TextosDePartida.CaminhoExibidoDosLogs("  "));
    }

    [Fact]
    public void Segunda_instancia_tem_400_de_largura_e_so_Fechar()
    {
        var m = Modelo(MotivoDaFalhaDePartida.SegundaInstanciaSemResposta);

        Assert.Equal("O ALEXANDRIA já está aberto", m.Titulo);
        Assert.Equal(400, m.Largura);
        Assert.Equal(
            ["A janela aberta não respondeu. Espere alguns segundos e abra de novo. Se não adiantar, feche o ALEXANDRIA pelo Gerenciador de Tarefas. Uma nota que estava sendo digitada pode se perder."],
            Paragrafos(m));
        Assert.False(m.TemPastaDeLogs);
        Assert.False(m.TemEndereco);
    }

    [Theory]
    [InlineData(MotivoDaFalhaDePartida.Pastas)]
    [InlineData(MotivoDaFalhaDePartida.Log)]
    [InlineData(MotivoDaFalhaDePartida.RaizInvalida)]
    public void Pastas_e_log_usam_a_janela_pequena_com_so_Fechar_e_sem_pasta_de_logs(MotivoDaFalhaDePartida motivo)
    {
        var m = Modelo(motivo);

        Assert.False(m.TemPastaDeLogs, "ainda nao ha log para abrir");
        Assert.Equal("Fechar", m.RotuloDaSaida);
        Assert.Single(Paragrafos(m));
    }

    [Fact]
    public void Falha_geral_que_continua_e_que_fecha_seguem_o_texto_aprovado()
    {
        var continua = TextosDePartida.FalhaGeralQueContinua(Logs);
        Assert.Equal("O ALEXANDRIA encontrou um erro", continua.Titulo);
        Assert.Equal(
            ["O que você estava fazendo pode não ter terminado.", "O que já estava salvo continua salvo.", "Se acontecer de novo, os detalhes estão no log."],
            Paragrafos(continua));
        Assert.Equal("Continuar", continua.RotuloDaSaida);
        Assert.Equal(440, continua.Largura);
        Assert.False(continua.MostrarMarca);
        Assert.True(continua.TemPastaDeLogs);

        var fecha = TextosDePartida.FalhaGeralQueFecha(Logs);
        Assert.Equal("O ALEXANDRIA precisa fechar", fecha.Titulo);
        Assert.Equal(
            [
                "Um erro inesperado impediu o app de continuar.",
                "O que já estava salvo continua salvo: livros, marcadores, destaques e notas.",
                "Uma nota que estava sendo digitada pode não ter sido salva.",
                "Abra o ALEXANDRIA de novo. Se o erro voltar, os detalhes estão no log.",
            ],
            Paragrafos(fecha));
        Assert.Equal("Fechar", fecha.RotuloDaSaida);
    }

    [Fact]
    public void Todos_os_motivos_tem_modelo_sem_MessageBox_e_sem_caminho_do_usuario()
    {
        foreach (var motivo in Enum.GetValues<MotivoDaFalhaDePartida>())
        {
            var m = Modelo(motivo);

            Assert.False(string.IsNullOrWhiteSpace(m.Titulo), motivo.ToString());
            Assert.NotEmpty(m.Blocos);
            Assert.DoesNotContain("fulano", string.Join(' ', Paragrafos(m)));
        }
    }
}
