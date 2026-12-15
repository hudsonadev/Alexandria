using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Alexandria.Desktop.Controles;
using Alexandria.Desktop.Leitor;

namespace Alexandria.Desktop.Views;

/// <summary>
/// A tela de erro de tela cheia (E3-5, LEITOR-ERROS.md seções 2.2, 3, 6 e 7), só de apresentação: lê <see cref="LeitorViewModel.ApresentacaoDoErro"/>
/// (nunca <see cref="LeitorViewModel.MensagemDoErro"/>) e monta parágrafos, botões na hierarquia pedida e o bloco Detalhes. Quando a
/// apresentação muda sem mudar de forma (a posição gravada de "Reabrir na p. N" chega depois da queda) os botões são atualizados no lugar, para
/// o foco não se perder.
/// </summary>
public partial class LeitorView
{
    private ApresentacaoDoErro? _erroMostrado;
    private string _formaDosBotoes = string.Empty;
    private bool _eraErro;
    private readonly List<Button> _botoesDoErro = [];
    private BotaoDeDetalhes? _botaoDeDetalhes;
    private Button? _botaoCopiar;

    /// <summary>Os botões do bloco de erro (esquerda, direita) para os testes, na ordem da apresentação; Detalhes é <see cref="BotaoDosDetalhes"/>.</summary>
    internal IReadOnlyList<Button> BotoesDoErro => _botoesDoErro;

    internal BotaoDeDetalhes? BotaoDosDetalhes => _botaoDeDetalhes;

    internal Button? BotaoDeCopiar => _botaoCopiar;

    internal Panel ParagrafosDoBlocoDeErro => ParagrafosDoErro;

    internal Panel LinhasDosDetalhes => LinhasDeDetalhes;

    internal Panel AcoesDentroDosDetalhes => AcoesDosDetalhes;

    internal FrameworkElement BlocoDeErro => BlocoDoErro;

    internal FrameworkElement RegiaoDeDetalhes => DetalhesDoErro;

    internal TextBlock TituloDoBlocoDeErro => TituloDoErro;

    private void ConfigurarOErro()
    {
        // O bloco nunca passa de (area - 48): em janelas estreitas o texto quebra em vez de sair da tela.
        AreaDaPagina.SizeChanged += (_, e) => BlocoDoErro.MaxWidth = Math.Max(200, e.NewSize.Width - 48);
    }

    private void AtualizarOErro(FaseDaTela fase)
    {
        var apresentacao = fase == FaseDaTela.Erro ? _vm?.ApresentacaoDoErro : null;
        var entrando = fase == FaseDaTela.Erro && !_eraErro;
        _eraErro = fase == FaseDaTela.Erro;
        if (apresentacao is null || ReferenceEquals(apresentacao, _erroMostrado))
        {
            if (entrando && _botaoDeDetalhes is not null)
            {
                _botaoDeDetalhes.IsChecked = false;
            }

            return;
        }

        var forma = FormaDosBotoes(apresentacao);
        _erroMostrado = apresentacao;
        MostrarOsParagrafos(apresentacao);
        if (forma != _formaDosBotoes)
        {
            _formaDosBotoes = forma;
            ReconstruirOsBotoes(apresentacao);
        }
        else
        {
            AtualizarOsBotoes(apresentacao);
        }

        MostrarOsDetalhes(apresentacao);
        if (entrando && _botaoDeDetalhes is not null)
        {
            _botaoDeDetalhes.IsChecked = false;
        }

        DetalhesDoErro.Visibility = apresentacao.TemDetalhes && _botaoDeDetalhes?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string FormaDosBotoes(ApresentacaoDoErro a) =>
        string.Join(
            "|",
            a.Acoes.Select(b => $"{b.Hierarquia}:{b.AlinhadoADireita}:{(b.Acao == AcaoDoErro.Reabrir ? AcaoDoErro.TentarDeNovo : b.Acao)}"))
        + "/" + string.Join("|", a.AcoesDosDetalhes.Select(b => b.Acao));

    private void MostrarOsParagrafos(ApresentacaoDoErro a)
    {
        ParagrafosDoErro.Children.Clear();
        for (var i = 0; i < a.Paragrafos.Count; i++)
        {
            var p = a.Paragrafos[i];
            ParagrafosDoErro.Children.Add(new TextBlock
            {
                Text = p.Texto,
                FontFamily = (System.Windows.Media.FontFamily)FindResource("FonteTexto"),
                FontSize = 14,
                LineHeight = 20,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                TextWrapping = TextWrapping.Wrap,
                Foreground = (System.Windows.Media.Brush)FindResource(p.Firme ? "Marmore" : "Tinta2"),
                Margin = new Thickness(0, 0, 0, i == a.Paragrafos.Count - 1 ? 0 : 12),
            });
        }
    }

    private void ReconstruirOsBotoes(ApresentacaoDoErro a)
    {
        AcoesAEsquerda.Children.Clear();
        AcoesADireita.Children.Clear();
        AcoesDosDetalhes.Children.Clear();
        _botoesDoErro.Clear();
        _botaoDeDetalhes = null;
        _botaoCopiar = null;
        foreach (var b in a.Acoes)
        {
            var grupo = b.AlinhadoADireita ? AcoesADireita : AcoesAEsquerda;
            var margem = grupo.Children.Count == 0 ? 0 : 8;
            if (b.Acao == AcaoDoErro.Detalhes)
            {
                _botaoDeDetalhes = CriarOBotaoDeDetalhes(b);
                _botaoDeDetalhes.Margin = new Thickness(margem, 0, 0, 0);
                grupo.Children.Add(_botaoDeDetalhes);
                continue;
            }

            var botao = CriarOBotao(b, pequeno: false);
            botao.Margin = new Thickness(margem, 0, 0, 0);
            grupo.Children.Add(botao);
            _botoesDoErro.Add(botao);
        }

        foreach (var b in a.AcoesDosDetalhes)
        {
            var botao = CriarOBotao(b, pequeno: true);
            botao.Margin = new Thickness(AcoesDosDetalhes.Children.Count == 0 ? 0 : 8, 0, 0, 0);
            AcoesDosDetalhes.Children.Add(botao);
            if (b.Acao == AcaoDoErro.Copiar)
            {
                _botaoCopiar = botao;
            }
        }
    }

    private void AtualizarOsBotoes(ApresentacaoDoErro a)
    {
        var i = 0;
        foreach (var b in a.Acoes.Where(x => x.Acao != AcaoDoErro.Detalhes))
        {
            if (i < _botoesDoErro.Count)
            {
                var botao = _botoesDoErro[i++];
                botao.Content = b.Rotulo;
                botao.Tag = b.Acao;
                AutomationProperties.SetName(botao, b.NomeAcessivel);
            }
        }
    }

    private Button CriarOBotao(BotaoDoErro b, bool pequeno)
    {
        var estilo = b.Hierarquia switch
        {
            HierarquiaDoBotao.Principal => "BotaoPrimario",
            HierarquiaDoBotao.Secundario => "BotaoSecundario",
            HierarquiaDoBotao.PerigoContorno => "BotaoPerigoContorno",
            _ => "BotaoFantasma",
        };
        var botao = new Button { Style = (Style)FindResource(estilo), Content = b.Rotulo, Tag = b.Acao };
        if (pequeno)
        {
            botao.Height = 28;
            botao.Padding = new Thickness(12, 0, 12, 0);
        }

        AutomationProperties.SetName(botao, b.NomeAcessivel);
        if (b.AjudaAcessivel is { } ajuda)
        {
            AutomationProperties.SetHelpText(botao, ajuda);
        }

        if (_vm is not { } vm)
        {
            return botao;
        }

        switch (b.Acao)
        {
            case AcaoDoErro.TentarDeNovo or AcaoDoErro.Reabrir:
                botao.Command = vm.TentarDeNovoCommand;
                break;
            case AcaoDoErro.VoltarABiblioteca:
                botao.Command = vm.VoltarCommand;
                break;
            case AcaoDoErro.AbrirPastaDoLivro:
                botao.Command = vm.AbrirPastaDoLivroCommand;
                botao.SetBinding(VisibilityProperty, new Binding(nameof(LeitorViewModel.PodeAbrirPastaDoLivro)) { Source = vm, Converter = ConversorDeVisibilidade() }); // some se o Explorer falhar
                break;
            case AcaoDoErro.AbrirPastaDeLogs:
                botao.Command = vm.AbrirPastaDeLogsCommand;
                botao.SetBinding(VisibilityProperty, new Binding(nameof(LeitorViewModel.PodeAbrirPastaDeLogs)) { Source = vm, Converter = ConversorDeVisibilidade() });
                break;
            case AcaoDoErro.Copiar:
                botao.SetBinding(ContentProperty, new Binding(nameof(LeitorViewModel.RotuloDoCopiar)) { Source = vm, Mode = BindingMode.OneWay });
                botao.Command = vm.CopiarDetalhesCommand;
                AutomationProperties.SetLiveSetting(botao, AutomationLiveSetting.Polite);
                break;
            case AcaoDoErro.Remover:
                // Backup em andamento: desligado, com o motivo escrito (tooltip e texto de ajuda do leitor de tela).
                botao.SetBinding(IsEnabledProperty, new Binding(nameof(LeitorViewModel.RemoverLivroLiberado)) { Source = vm });
                botao.SetBinding(ToolTipProperty, new Binding(nameof(LeitorViewModel.MotivoDoBloqueio)) { Source = vm });
                ToolTipService.SetShowOnDisabled(botao, true);
                // Sem bloqueio o motivo e null: volta a dica fixa do descritor (nao pode apagar "Abre a confirmacao").
                botao.SetBinding(AutomationProperties.HelpTextProperty, new Binding(nameof(LeitorViewModel.MotivoDoBloqueio)) { Source = vm, TargetNullValue = b.AjudaAcessivel });
                // Sem Command: o comando se desliga enquanto o dialogo esta aberto e o botao (que abriu o dialogo) perderia o foco que deve receber de volta.
                botao.Click += (_, _) =>
                {
                    if (vm.RemoverLivroCommand.CanExecute(null))
                    {
                        vm.RemoverLivroCommand.Execute(null);
                    }
                };
                break;
        }

        return botao;
    }

    private IValueConverter ConversorDeVisibilidade() => (IValueConverter)FindResource("BoolParaVisibilidade");

    private BotaoDeDetalhes CriarOBotaoDeDetalhes(BotaoDoErro b)
    {
        var botao = new BotaoDeDetalhes { Style = (Style)FindResource("BotaoFantasmaDeDetalhes"), Content = b.Rotulo, Tag = b.Acao };
        AutomationProperties.SetName(botao, b.NomeAcessivel);
        botao.Checked += (_, _) => DetalhesDoErro.Visibility = _erroMostrado?.TemDetalhes == true ? Visibility.Visible : Visibility.Collapsed;
        botao.Unchecked += (_, _) => DetalhesDoErro.Visibility = Visibility.Collapsed;
        return botao;
    }

    private void MostrarOsDetalhes(ApresentacaoDoErro a)
    {
        LinhasDeDetalhes.Children.Clear();
        for (var i = 0; i < a.LinhasDeDetalhes.Count; i++)
        {
            LinhasDeDetalhes.Children.Add(new TextBlock
            {
                Text = a.LinhasDeDetalhes[i],
                FontFamily = (System.Windows.Media.FontFamily)FindResource("FonteTexto"),
                FontSize = 12,
                LineHeight = 16,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Foreground = (System.Windows.Media.Brush)FindResource("Tinta3"),
                TextWrapping = TextWrapping.Wrap,
                Typography = { NumeralAlignment = FontNumeralAlignment.Tabular },
                Margin = new Thickness(0, 0, 0, i == a.LinhasDeDetalhes.Count - 1 ? 0 : 4),
            });
        }
    }

    /// <summary>O foco inicial é o primeiro botão do bloco (a ação que a apresentação marca).</summary>
    private void FocarOBotaoInicialDoErro()
    {
        if (!IsVisible || Fase != FaseDaTela.Erro)
        {
            return;
        }

        var alvo = _botoesDoErro.FirstOrDefault(b => b.Tag is AcaoDoErro acao && acao == _erroMostrado?.FocoInicial && b.IsVisible) ?? _botoesDoErro.FirstOrDefault(b => b.IsVisible);
        if (alvo is not null)
        {
            Keyboard.Focus(alvo);
            alvo.Focus();
        }
        else
        {
            BotaoVoltar.Focus();
        }
    }

    /// <summary>F6 na fase Erro alterna só barra e bloco do erro.</summary>
    private void AlternarRegiaoDoErro()
    {
        if (Barra.IsKeyboardFocusWithin)
        {
            FocarOBotaoInicialDoErro();
        }
        else
        {
            BotaoVoltar.Focus();
        }
    }

    /// <summary>O leitor de tela anuncia o título ao entrar no erro (região viva Assertive do título).</summary>
    private void AnunciarOErro()
    {
        if (UIElementAutomationPeer.CreatePeerForElement(TituloDoErro) is { } par)
        {
            par.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    private void AnunciarOCopiado()
    {
        if (_botaoCopiar is null)
        {
            return;
        }

        AutomationProperties.SetName(_botaoCopiar, _vm?.Copiado == true ? "Copiado" : "Copiar detalhes do erro");
        if (_vm?.Copiado == true && UIElementAutomationPeer.CreatePeerForElement(_botaoCopiar) is { } par)
        {
            par.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>Anuncio Polite do painel ("Marcador da página 97 excluído."); cada atribuição anuncia, mesmo com o mesmo texto.</summary>
    private void AnunciarNoPainel()
    {
        AnuncioDoPainelBloco.Text = _vm?.AnuncioDoPainel ?? string.Empty;
        if (UIElementAutomationPeer.CreatePeerForElement(AnuncioDoPainelBloco) is { } par)
        {
            par.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    internal string TextoDoAnuncioDoPainel => AnuncioDoPainelBloco.Text;
}
