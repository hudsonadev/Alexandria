using System.Globalization;
using Alexandria.Application.Backup;
using Alexandria.Application.Erros;
using Alexandria.Desktop.Estante;
using Alexandria.Domain;

namespace Alexandria.Desktop.Backup;

/// <summary>O que a pessoa pode fazer depois de um erro de backup (as acoes do aviso terracota).</summary>
public enum AcoesDoErroDeBackup
{
    /// <summary>So "Tentar de novo".</summary>
    TentarDeNovo,

    /// <summary>"Tentar de novo" e "Escolher outra pasta…".</summary>
    TentarOuEscolher,

    /// <summary>So "Escolher outra pasta…" (tentar de novo no mesmo lugar seria um laco).</summary>
    EscolherOutraPasta,
}

/// <summary>Titulo (1a linha) e corpo (2a linha) de um erro de backup.</summary>
public sealed record TextoDoErroDeBackup(string Titulo, string Detalhe, AcoesDoErroDeBackup Acoes);

/// <summary>
/// O que a recusa da inspecao mostra (6.4) e o que ela oferece. <see cref="Passo"/> e a ultima frase (so a "anterior pendente" tem), depois do
/// "Nada foi alterado.".
/// </summary>
public sealed record TextoDaRecusa(string Titulo, string Causa, string? Passo, bool OferecerMostrarNaPasta);

/// <summary>Titulo, corpo, passo e botoes do erro do preparo (7). Com "Tentar de novo" o botao de saida e "Fechar"; sem ele, "OK".</summary>
public sealed record TextoDoErroDePreparo(string Titulo, string Corpo, string Passo, bool OferecerLogs, bool OferecerTentarDeNovo);

/// <summary>
/// TODOS os textos das telas de backup e restauracao (E6-5), palavra por palavra como em BACKUP-RESTAURACAO.md. Funcoes puras: nada aqui toca
/// disco, relogio ou cultura do sistema. O texto do erro e escolhido pelo CODIGO e pela SUBCAUSA; o texto de catalogo da logica (ASCII, sem acento)
/// nunca aparece. Codigo ou subcausa desconhecidos caem num texto generico de reserva.
/// </summary>
public static class TextosDeBackup
{
    public const string Backup = "BACKUP";
    public const string PreparandoACopia = "Preparando a cópia";
    public const string Concluindo = "Concluindo";
    public const string DicaDoCancelar = "Para o backup e apaga o arquivo incompleto";
    public const string NenhumBackupAinda = "Nenhum backup ainda";
    public const string EspereOBackup = "Espere o backup terminar para importar";
    public const string IndisponivelAteOBackup = "Indisponível até o backup terminar";
    public const string RemoverIndisponivel = "Remover indisponível até o backup terminar";
    public const string NadaFoiAlterado = "Nada foi alterado.";
    public const string NaoPodeSerDesfeito = "Isso não pode ser desfeito.";
    public const string BibliotecaSubstituida = "A biblioteca atual é substituída pela do backup. O que não estiver nele é apagado.";
    public const string PerguntaContinua = "A pergunta de restaurar continua aqui depois.";
    public const string BackupFeitoAntes = "✓ Backup feito antes de restaurar";
    public const string PreparoGarantia = "A biblioteca atual só muda depois que tudo estiver conferido. Cancelar não altera nada.";
    public const string TituloDoPreparo = "Preparando a restauração";
    public const string TituloDoConferindo = "Conferindo o backup…";
    public const string TituloDoReiniciando = "Reiniciando para concluir a restauração";
    public const string TextoDoReiniciando = "O ALEXANDRIA fecha e abre de novo; a troca acontece na abertura.";
    public const string TituloDoReinicioFalhou = "Não deu para reiniciar o ALEXANDRIA";
    public const string CorpoDoReinicioFalhou = "A restauração está pronta e acontece na próxima vez que o ALEXANDRIA abrir.";
    public const string FirmeDoReinicioFalhou = "Feche e abra o ALEXANDRIA para concluir.";
    public const string RestauracaoCancelada = "Restauração cancelada";
    public const string BibliotecaContinuaComoEstava = "A biblioteca continua como estava.";
    public const string TituloDosAusentes = "PDFs que ficaram fora do backup";
    public const string IntroDosAusentes = "Estes livros entraram no backup com as anotações, mas sem o PDF, porque ele não estava na pasta da biblioteca.";
    public const string IntroDosDivergentes = "Mudou desde a importação e entrou como está hoje:";
    public const string TituloDosAusentesDaVolta = "Livros que voltaram sem o PDF";
    public const string IntroDosAusentesDaVolta = "Estes livros voltaram com as anotações, mas sem o PDF, porque ele não estava no backup.";
    public const string TituloDoSeletorDePasta = "Escolha a pasta do backup";
    public const string TituloDoSeletorDeArquivo = "Escolha o backup para restaurar";
    public const string FiltroDoSeletorDeArquivo = "Backup do ALEXANDRIA (*.alexandria-backup)|*.alexandria-backup|Todos os arquivos (*.*)|*.*";

    /// <summary>Tempo minimo que "Reiniciando" fica na tela para ser lido (8, resposta 2A).</summary>
    public static readonly TimeSpan TempoMinimoDoReiniciando = TimeSpan.FromMilliseconds(1500);

    /// <summary>"Conferindo o backup…" so aparece depois disto (a inspecao costuma ser instantanea).</summary>
    public static readonly TimeSpan AtrasoDoConferindo = TimeSpan.FromMilliseconds(300);

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    // Datas e numeros ----------------------------------------------------------------------------------------------------

    /// <summary>"hoje, 14:02", "ontem, 22:10", "5 dez, 09:30" (e "5 dez de 2025, 09:30" em outro ano), na hora local.</summary>
    public static string Quando(DateTimeOffset data, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        var local = TimeZoneInfo.ConvertTime(data, fuso);
        var hoje = TimeZoneInfo.ConvertTime(agora, fuso).Date;
        var hora = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (local.Date == hoje)
        {
            return $"hoje, {hora}";
        }

        return local.Date == hoje.AddDays(-1)
            ? $"ontem, {hora}"
            : $"{FormatadorDeTextos.DataCurta(data, agora, fuso)}, {hora}";
    }

    /// <summary>Sempre a data, sem "hoje"/"ontem": "5 dez, 09:30" (titulo da pergunta de restaurar e linhas do preparo).</summary>
    public static string DataDoBackup(DateTimeOffset data, DateTimeOffset agora, TimeZoneInfo fuso) =>
        $"{FormatadorDeTextos.DataCurta(data, agora, fuso)}, {TimeZoneInfo.ConvertTime(data, fuso).ToString("HH:mm", CultureInfo.InvariantCulture)}";

    /// <summary>"1,2 GB", "820 MB", "300 KB" (base 1024, uma casa so em GB).</summary>
    public static string Tamanho(long bytes)
    {
        const double Kb = 1024;
        const double Mb = Kb * 1024;
        const double Gb = Mb * 1024;
        if (bytes >= Gb)
        {
            return (bytes / Gb).ToString("0.0", PtBr) + " GB";
        }

        if (bytes >= Mb)
        {
            return Math.Round(bytes / Mb).ToString("0", PtBr) + " MB";
        }

        return bytes >= Kb ? Math.Round(bytes / Kb).ToString("0", PtBr) + " KB" : bytes.ToString("0", PtBr) + " bytes";
    }

    /// <summary>O que <see cref="Disco"/> devolve quando nao ha letra de unidade (compartilhamento de rede, caminho vazio).</summary>
    public const string DiscoSemLetra = "esse disco";

    /// <summary>A unidade do caminho ("D:" de "D:\Backups"); <see cref="DiscoSemLetra"/> quando nao ha letra (compartilhamento de rede).</summary>
    public static string Disco(string? caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho))
        {
            return DiscoSemLetra;
        }

        var raiz = SafePathRoot(caminho);
        return raiz.Length >= 2 && raiz[1] == ':' ? raiz[..2] : DiscoSemLetra;
    }

    /// <summary>"em D:" com letra; "nesse disco" sem letra (a contracao que "em esse disco" nao tem).</summary>
    private static string EmDisco(string disco) => disco == DiscoSemLetra ? "nesse disco" : "em " + disco;

    /// <summary>Titulo do aviso de erro inesperado do backup e da restauracao (R-1, BACKUP-RESTAURACAO.md 17.7).</summary>
    public const string TituloDoErroInesperado = "O backup ou a restauração parou por um erro inesperado";

    /// <summary>2a linha do aviso de erro inesperado (R-1): a acao e onde estao os detalhes.</summary>
    public const string DetalheDoErroInesperado = "Tente de novo pelo menu de três pontos, no alto da biblioteca. Os detalhes estão no log.";

    private static string SafePathRoot(string caminho)
    {
        try
        {
            return Path.GetPathRoot(caminho) ?? string.Empty;
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }

    /// <summary>Corta no meio com reticencias quando passa de <paramref name="maximo"/> caracteres (o inteiro vai na dica).</summary>
    public static string CortarNoMeio(string texto, int maximo)
    {
        if (texto.Length <= maximo || maximo < 5)
        {
            return texto;
        }

        var sobra = maximo - 1;
        var inicio = (sobra + 1) / 2;
        var fim = sobra - inicio;
        return texto[..inicio] + "…" + texto[^fim..];
    }

    /// <summary>"Elementos", "Elementos e Odisseia", "Elementos, Odisseia e mais 3" (ate 2 titulos).</summary>
    public static string NomesDosLivros(IReadOnlyList<string> titulos) => titulos.Count switch
    {
        0 => string.Empty,
        1 => titulos[0],
        2 => $"{titulos[0]} e {titulos[1]}",
        _ => $"{titulos[0]}, {titulos[1]} e mais {titulos.Count - 2}",
    };

    /// <summary>"11 livros, 4 marcadores, 6 destaques e 7 notas" (so as marcas que existem; livros sempre).</summary>
    public static string ContagemInteira(ContagensDoBackup c)
    {
        var partes = new List<string> { FormatadorDeTextos.Plural(c.Livros, "livro", "livros") };
        if (c.Marcadores > 0)
        {
            partes.Add(FormatadorDeTextos.Plural(c.Marcadores, "marcador", "marcadores"));
        }

        if (c.Destaques > 0)
        {
            partes.Add(FormatadorDeTextos.Plural(c.Destaques, "destaque", "destaques"));
        }

        if (c.Notas > 0)
        {
            partes.Add(FormatadorDeTextos.Plural(c.Notas, "nota", "notas"));
        }

        return partes.Count == 1 ? partes[0] : string.Join(", ", partes.Take(partes.Count - 1)) + " e " + partes[^1];
    }

    // Barra: backup em andamento -----------------------------------------------------------------------------------------

    /// <summary>O texto da etapa do backup na barra. <paramref name="curto"/>: abaixo de 1200 px a palavra "arquivos" sai.</summary>
    public static string EtapaDoBackup(EtapaDaOperacao etapa, int atual, int total, bool curto)
    {
        var arquivos = curto ? string.Empty : " arquivos";
        return etapa switch
        {
            EtapaDaOperacao.Snapshot => PreparandoACopia,
            EtapaDaOperacao.Empacotando => total > 0 ? $"Copiando {atual} de {total}{arquivos}" : "Copiando",
            EtapaDaOperacao.Verificando => total > 0 ? $"Conferindo {atual} de {total}{arquivos}" : "Conferindo",
            EtapaDaOperacao.Concluindo => Concluindo,
            _ => PreparandoACopia,
        };
    }

    /// <summary>O que o leitor de tela anuncia: so a troca de etapa, nunca cada arquivo.</summary>
    public static string AnuncioDaEtapaDoBackup(EtapaDaOperacao etapa) => etapa switch
    {
        EtapaDaOperacao.Snapshot => "Backup: preparando a cópia",
        EtapaDaOperacao.Empacotando => "Backup: copiando os arquivos",
        EtapaDaOperacao.Verificando => "Backup: conferindo os arquivos",
        EtapaDaOperacao.Concluindo => "Backup: concluindo",
        _ => "Backup: preparando a cópia",
    };

    /// <summary>"Backup: copiando 5 de 13 arquivos" (nome acessivel completo, minusculo depois dos dois pontos).</summary>
    public static string NomeAcessivelDoBackup(EtapaDaOperacao etapa, int atual, int total)
    {
        var texto = EtapaDoBackup(etapa, atual, total, curto: false);
        return "Backup: " + char.ToLowerInvariant(texto[0]) + texto[1..];
    }

    /// <summary>Fracao de 0 a 1 do backup inteiro (uma barra so): Preparando 0-5%, Copiando 5-75%, Conferindo 75-98%, Concluindo 98-100%.</summary>
    public static double FracaoDoBackup(EtapaDaOperacao etapa, double fracaoDaEtapa)
    {
        var f = Math.Clamp(fracaoDaEtapa, 0, 1);
        return etapa switch
        {
            EtapaDaOperacao.Snapshot => 0.05 * f,
            EtapaDaOperacao.Empacotando => 0.05 + 0.70 * f,
            EtapaDaOperacao.Verificando => 0.75 + 0.23 * f,
            EtapaDaOperacao.Concluindo => 0.98 + 0.02 * f,
            _ => 0,
        };
    }

    /// <summary>Preparo: Verificando 0-10%, Extraindo 10-95% (pelos bytes), Conferindo 95-100%.</summary>
    public static double FracaoDoPreparo(EtapaDaOperacao etapa, double fracaoDaEtapa)
    {
        var f = Math.Clamp(fracaoDaEtapa, 0, 1);
        return etapa switch
        {
            EtapaDaOperacao.Inspecionando or EtapaDaOperacao.VerificandoBanco => 0.10 * f,
            EtapaDaOperacao.Extraindo => 0.10 + 0.85 * f,
            EtapaDaOperacao.Conferindo => 0.95 + 0.05 * f,
            _ => 0,
        };
    }

    public static string EtapaDoPreparo(EtapaDaOperacao etapa, int atual, int total) => etapa switch
    {
        EtapaDaOperacao.Extraindo => total <= 1
            ? $"Extraindo {Math.Max(atual, total == 0 ? 0 : 1)} de {Math.Max(total, 1)} PDF"
            : $"Extraindo {atual} de {total} PDFs",
        EtapaDaOperacao.Conferindo => "Conferindo",
        _ => "Verificando o arquivo",
    };

    // Menu ... -----------------------------------------------------------------------------------------------------------

    public static string RotuloDoFazerBackup(bool temPastaLembrada) => temPastaLembrada ? "Fazer backup" : "Fazer backup…";

    public static string LinhaDoUltimoBackup(UltimoBackup? ultimo, DateTimeOffset agora, TimeZoneInfo fuso) =>
        ultimo is null ? NenhumBackupAinda : $"Último backup: {Quando(ultimo.Em, agora, fuso)}";

    /// <summary>O motivo escrito no menu quando backup e restauracao estao indisponiveis (a condicao vem de <c>MotivoDeBackupIndisponivel</c>).</summary>
    public static string MotivoDoMenu(EstadoDoBackup estado, bool importando) => estado switch
    {
        EstadoDoBackup.FazendoBackup => "Backup e restauração indisponíveis até o backup terminar",
        EstadoDoBackup.PreparandoRestauracao => "Backup e restauração indisponíveis até a restauração ser preparada",
        EstadoDoBackup.AguardandoReinicio => "Backup e restauração indisponíveis: a restauração espera o ALEXANDRIA reiniciar",
        _ => importando ? "Backup e restauração indisponíveis até a importação terminar" : "Backup e restauração indisponíveis agora",
    };

    /// <summary>O motivo curto dos itens do livro (Remover, Editar) e do Leitor, de acordo com a operacao que bloqueia.</summary>
    public static string MotivoDoLivro(EstadoDoBackup estado) => estado switch
    {
        EstadoDoBackup.FazendoBackup => IndisponivelAteOBackup,
        EstadoDoBackup.PreparandoRestauracao => "Indisponível até a restauração ser preparada",
        _ => "Indisponível até o ALEXANDRIA reiniciar",
    };

    public static string VeuDeArrastar(EstadoDoBackup estado) => estado switch
    {
        EstadoDoBackup.FazendoBackup => EspereOBackup,
        EstadoDoBackup.PreparandoRestauracao => "Espere a restauração ser preparada para importar",
        _ => "Espere o ALEXANDRIA reiniciar para importar",
    };

    public static string RemoverIndisponivelPara(EstadoDoBackup estado) => estado switch
    {
        EstadoDoBackup.FazendoBackup => RemoverIndisponivel,
        EstadoDoBackup.PreparandoRestauracao => "Remover indisponível até a restauração ser preparada",
        _ => "Remover indisponível até o ALEXANDRIA reiniciar",
    };

    // Backup concluido (5.1) ---------------------------------------------------------------------------------------------

    /// <summary>"Backup salvo" e variantes com PDFs ausentes e/ou divergentes. <paramref name="tituloAusentes"/>/<paramref name="tituloDivergentes"/>: titulos resolvidos (vazio se nao deu).</summary>
    public static (string Titulo, string? Detalhe, IReadOnlyList<string> Rodape) AvisoDoBackupConcluido(
        InfoBackup info, IReadOnlyList<string> tituloAusentes, IReadOnlyList<string> tituloDivergentes, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        var ausentes = info.Ausentes.Count;
        var divergentes = info.Divergentes.Count;
        var nomesAusentes = tituloAusentes.Count == ausentes ? NomesDosLivros(tituloAusentes) : string.Empty;
        var nomesDivergentes = tituloDivergentes.Count == divergentes ? NomesDosLivros(tituloDivergentes) : string.Empty;

        if (ausentes == 0 && divergentes == 0)
        {
            var resumo = $"{FormatadorDeTextos.Plural(info.Contagens.Livros, "livro", "livros")} · {Tamanho(info.TamanhoEmBytes)} · {Quando(info.CriadoEm, agora, fuso)}";
            return ("Backup salvo", null, [info.CaminhoDoArquivo, resumo]);
        }

        if (ausentes > 0)
        {
            var titulo = ausentes == 1
                ? "Backup salvo, mas 1 PDF não estava na pasta"
                : $"Backup salvo, mas {ausentes} PDFs não estavam na pasta";
            var sujeito = nomesAusentes.Length > 0 ? nomesAusentes : (ausentes == 1 ? "Ele" : "Eles");
            var verbo = ausentes == 1 ? "entrou" : "entraram";
            var detalhe = $"{sujeito} {verbo} com as anotações, sem o PDF.";
            if (divergentes > 0)
            {
                detalhe += " " + FraseDosDivergentes(nomesDivergentes, divergentes);
            }

            return (titulo, detalhe, [info.CaminhoDoArquivo]);
        }

        var tituloDiv = divergentes == 1
            ? "Backup salvo, mas 1 PDF mudou desde a importação"
            : $"Backup salvo, mas {divergentes} PDFs mudaram desde a importação";
        var final = nomesDivergentes.Length > 0
            ? $"{nomesDivergentes} {(divergentes == 1 ? "entrou como está hoje" : "entraram como estão hoje")}."
            : (divergentes == 1 ? "Ele entrou como está hoje." : "Eles entraram como estão hoje.");
        return (tituloDiv, final, [info.CaminhoDoArquivo]);
    }

    private static string FraseDosDivergentes(string nomes, int quantidade)
    {
        if (nomes.Length == 0)
        {
            return quantidade == 1
                ? "1 PDF mudou desde a importação e entrou como está hoje."
                : $"{quantidade} PDFs mudaram desde a importação e entraram como estão hoje.";
        }

        return quantidade == 1
            ? $"{nomes} mudou desde a importação e entrou como está hoje."
            : $"{nomes} mudaram desde a importação e entraram como estão hoje.";
    }

    // Erro de backup (5.2) -----------------------------------------------------------------------------------------------

    /// <summary>
    /// O texto do erro de backup pelo codigo e pela subcausa. <paramref name="pasta"/> e o destino pedido (nunca vazio no fluxo real).
    /// Codigo ou subcausa que a tela nao conhece: texto generico de reserva (as acoes continuam seguras).
    /// </summary>
    public static TextoDoErroDeBackup ErroDeBackup(Erro erro, string pasta)
    {
        var detalhe = erro.ObterDetalhe();
        var subcausa = detalhe?.Subcausa ?? SubcausaDoErro.Nenhuma;
        var destino = CortarNoMeio(pasta, 40);
        var disco = Disco(pasta);
        const string Abertura = "O backup não foi feito: ";

        if (erro.Codigo == CodigosDeErro.Backup.SemEspaco)
        {
            if (subcausa == SubcausaDoErro.EspacoInsuficienteNaPastaDoAplicativo)
            {
                return new TextoDoErroDeBackup(
                    Abertura + "falta espaço no disco da biblioteca",
                    "O ALEXANDRIA precisa de espaço temporário nesse disco para preparar a cópia. Libere espaço e tente de novo.",
                    AcoesDoErroDeBackup.TentarDeNovo);
            }

            var corpo = detalhe is { BytesNecessarios: { } necessarios, BytesLivres: { } livres }
                ? $"Ele precisa de cerca de {Tamanho(necessarios)}, e há {Tamanho(livres)} livres. Libere espaço ou escolha outra pasta."
                : "O backup precisa de mais espaço livre nesse disco. Libere espaço ou escolha outra pasta.";
            return new TextoDoErroDeBackup(Abertura + $"falta espaço {EmDisco(disco)}", corpo, AcoesDoErroDeBackup.TentarOuEscolher);
        }

        if (erro.Codigo == CodigosDeErro.Backup.DestinoInvalido)
        {
            switch (subcausa)
            {
                case SubcausaDoErro.PastaInexistente:
                    return new TextoDoErroDeBackup(
                        Abertura + $"a pasta {destino} não está disponível",
                        "O disco pode ter sido desconectado ou a pasta, apagada. Conecte o disco e tente de novo, ou escolha outra pasta.",
                        AcoesDoErroDeBackup.TentarOuEscolher);
                case SubcausaDoErro.SemPermissao:
                    return new TextoDoErroDeBackup(
                        Abertura + $"não é permitido gravar em {destino}",
                        "Essa pasta não aceita arquivos novos do seu usuário do Windows. Escolha outra pasta.",
                        AcoesDoErroDeBackup.EscolherOutraPasta);
                case SubcausaDoErro.DentroDoAplicativo:
                    return new TextoDoErroDeBackup(
                        Abertura + "essa é a pasta do próprio ALEXANDRIA",
                        "Um backup guardado aí se perderia junto com a biblioteca. Escolha uma pasta fora dela, de preferência em outro disco.",
                        AcoesDoErroDeBackup.EscolherOutraPasta);
                case SubcausaDoErro.ArquivoGrandeDemaisParaOVolume:
                    var tamanho = detalhe?.BytesNecessarios is { } b ? $"este backup teria {Tamanho(b)}" : "este backup seria maior que isso";
                    return new TextoDoErroDeBackup(
                        Abertura + $"o arquivo ficaria grande demais para {disco}",
                        $"Esse disco (FAT32) aceita arquivos de até 4 GB, e {tamanho}. Escolha uma pasta em outro disco.",
                        AcoesDoErroDeBackup.EscolherOutraPasta);
                default:
                    return new TextoDoErroDeBackup(
                        Abertura + $"a pasta {destino} não pode ser usada",
                        "Ela pode não existir mais, não aceitar arquivos do seu usuário ou estar num disco que não comporta o backup. Escolha outra pasta.",
                        AcoesDoErroDeBackup.TentarOuEscolher);
            }
        }

        if (erro.Codigo == CodigosDeErro.Backup.FalhaNoSnapshot)
        {
            return new TextoDoErroDeBackup(
                Abertura + "não deu para copiar a biblioteca com segurança",
                "Às vezes outro programa, como um antivírus, está usando o arquivo dela. Espere alguns segundos e tente de novo.",
                AcoesDoErroDeBackup.TentarDeNovo);
        }

        if (erro.Codigo == CodigosDeErro.Backup.FalhaAoEmpacotar)
        {
            return new TextoDoErroDeBackup(
                Abertura + $"a gravação em {destino} parou no meio",
                "O disco pode ter sido desconectado, ou um PDF da biblioteca estava em uso. Nada ficou pela metade na pasta. Tente de novo.",
                AcoesDoErroDeBackup.TentarOuEscolher);
        }

        if (erro.Codigo == CodigosDeErro.Backup.VerificacaoFalhou)
        {
            return new TextoDoErroDeBackup(
                Abertura + "o arquivo gravado não passou na conferência",
                "O que foi lido de volta não bate com o que foi gravado, e o arquivo foi apagado. O disco pode estar com defeito. Tente de novo ou escolha outra pasta.",
                AcoesDoErroDeBackup.TentarOuEscolher);
        }

        if (erro.Codigo == CodigosDeErro.Backup.Ocupado || erro.Codigo == CodigosDeErro.Backup.OperacaoBloqueada)
        {
            return new TextoDoErroDeBackup(
                Abertura + "há outra operação em andamento",
                "Espere a importação ou a restauração terminar e tente de novo. Nada foi alterado.",
                AcoesDoErroDeBackup.TentarDeNovo);
        }

        return new TextoDoErroDeBackup(
            Abertura + "aconteceu um erro inesperado",
            "Nada ficou pela metade na pasta. Os detalhes estão no log. Tente de novo ou escolha outra pasta.",
            AcoesDoErroDeBackup.TentarOuEscolher);
    }

    // Recusas da inspecao (6.4) ------------------------------------------------------------------------------------------

    /// <summary>
    /// O texto da recusa. <paramref name="nomeDoArquivo"/> vai entre aspas curvas (acima de 48 caracteres corta no meio).
    /// <paramref name="versaoDoApp"/> e a versao DESTE ALEXANDRIA (so a recusa "mais novo" a cita).
    /// </summary>
    public static TextoDaRecusa Recusa(Erro erro, string nomeDoArquivo, string versaoDoApp)
    {
        var nome = "“" + CortarNoMeio(nomeDoArquivo, 48) + "”";
        var codigo = erro.Codigo;

        if (codigo == CodigosDeErro.Restauracao.NaoEBackup)
        {
            return new TextoDaRecusa(
                "Este arquivo não é um backup do ALEXANDRIA",
                $"{nome} não tem o formato de um backup. Os backups do ALEXANDRIA terminam em .alexandria-backup.", null, false);
        }

        if (codigo == CodigosDeErro.Restauracao.ArquivoVazio)
        {
            return new TextoDaRecusa(
                "Este backup está vazio", $"{nome} tem 0 bytes. A cópia dele pode ter sido interrompida. Use outro backup.", null, false);
        }

        if (codigo == CodigosDeErro.Restauracao.ManifestoInvalido || codigo == CodigosDeErro.Restauracao.PacoteCorrompido)
        {
            return new TextoDaRecusa(
                "Este backup está danificado", "Uma parte dele não confere com o que foi gravado, e ele não pode ser usado. Use outro backup.", null, false);
        }

        if (codigo == CodigosDeErro.Restauracao.BackupMaisNovo || codigo == CodigosDeErro.Restauracao.FormatoDesconhecido)
        {
            var versao = string.IsNullOrWhiteSpace(versaoDoApp) ? string.Empty : $" ({versaoDoApp})";
            return new TextoDaRecusa(
                "Este backup é de uma versão mais nova",
                $"Ele foi feito por um ALEXANDRIA mais recente que este{versao}. Instale a versão mais recente e restaure por ela.", null, false);
        }

        if (codigo == CodigosDeErro.Restauracao.PacoteHostil)
        {
            return new TextoDaRecusa(
                "Este arquivo foi recusado por segurança",
                "Ele tem nomes de arquivo ou tamanhos que um backup do ALEXANDRIA nunca teria. Pode ter sido alterado por outro programa. Use outro backup.", null, false);
        }

        if (codigo == CodigosDeErro.Restauracao.ArquivoInacessivel)
        {
            return new TextoDaRecusa(
                "Não deu para ler este arquivo",
                "Ele pode estar em uso por outro programa, num disco desconectado ou sem permissão de leitura. Confira e escolha de novo.", null, false);
        }

        if (codigo == CodigosDeErro.Restauracao.AnteriorPendente)
        {
            return new TextoDaRecusa(
                "Antes, resolva uma restauração antiga",
                "Uma restauração antiga deixou a pasta “dados.anterior”, com a biblioteca de antes dela. Enquanto ela estiver lá, outra restauração não é feita, para não perdê-la.",
                "Mova essa pasta para fora da pasta do ALEXANDRIA (a Área de Trabalho serve) e restaure de novo. Assim nada se perde.", true);
        }

        return new TextoDaRecusa(
            "Não deu para conferir este backup", $"Algo inesperado impediu a conferência de {nome}. Os detalhes estão no log.", null, false);
    }

    /// <summary>Este codigo, vindo do preparo, e uma recusa da inspecao (usa o texto da tabela 6.4).</summary>
    public static bool EhRecusaDaInspecao(CodigoErro codigo) =>
        codigo == CodigosDeErro.Restauracao.NaoEBackup
        || codigo == CodigosDeErro.Restauracao.ArquivoVazio
        || codigo == CodigosDeErro.Restauracao.ManifestoInvalido
        || codigo == CodigosDeErro.Restauracao.FormatoDesconhecido
        || codigo == CodigosDeErro.Restauracao.BackupMaisNovo
        || codigo == CodigosDeErro.Restauracao.PacoteHostil
        || codigo == CodigosDeErro.Restauracao.ArquivoInacessivel
        || codigo == CodigosDeErro.Restauracao.AnteriorPendente;

    // Pergunta de restaurar (6.3) ----------------------------------------------------------------------------------------

    public static string TituloDaPergunta(DateTimeOffset criadoEm, DateTimeOffset agora, TimeZoneInfo fuso) =>
        $"Restaurar o backup de {DataDoBackup(criadoEm, agora, fuso)}?";

    public static string AvisoDeVersaoAnterior(string versaoDoApp) =>
        $"Este backup é de uma versão anterior do ALEXANDRIA ({versaoDoApp}). Ao restaurar, ele é atualizado para esta versão.";

    /// <summary>"2 livros do backup estão sem o PDF. Eles voltam com as anotações, mas sem as páginas." (so a contagem: T-4, decisao do gestor).</summary>
    public static string AvisoDeAusentesNoBackup(int quantidade) => quantidade == 1
        ? "1 livro do backup está sem o PDF. Ele volta com as anotações, mas sem as páginas."
        : $"{quantidade} livros do backup estão sem o PDF. Eles voltam com as anotações, mas sem as páginas.";

    public static string MetaDoPreparo(DateTimeOffset criadoEm, int livros, long bytes, DateTimeOffset agora, TimeZoneInfo fuso) =>
        $"Backup de {DataDoBackup(criadoEm, agora, fuso)} · {FormatadorDeTextos.Plural(livros, "livro", "livros")} · {Tamanho(bytes)}";

    public static string ConferidoDoReiniciando(DateTimeOffset criadoEm, ContagensDoBackup contagens, DateTimeOffset agora, TimeZoneInfo fuso) =>
        $"O backup de {DataDoBackup(criadoEm, agora, fuso)} foi conferido: {ContagemInteira(contagens)}.";

    // Erro do preparo (7) ------------------------------------------------------------------------------------------------

    /// <summary>
    /// O erro do preparo no mesmo dialogo. <paramref name="discoDosDados"/> e "C:" (a unidade da biblioteca); <paramref name="bytesDoBackup"/> e
    /// o tamanho do arquivo do backup (so serve de estimativa quando o erro nao traz o numero).
    /// </summary>
    public static TextoDoErroDePreparo ErroDePreparo(Erro erro, string discoDosDados, long bytesDoBackup, string? versaoDoBackup)
    {
        var codigo = erro.Codigo;
        var detalhe = erro.ObterDetalhe();
        var disco = string.IsNullOrWhiteSpace(discoDosDados) ? DiscoSemLetra : discoDosDados;
        var semLetra = disco == DiscoSemLetra;
        // Com letra: "no disco C:, onde fica a biblioteca"; sem letra: "no disco onde fica a biblioteca" (nunca "no disco esse disco").
        var discoDaBiblioteca = semLetra ? "no disco onde fica a biblioteca" : $"no disco {disco}, onde fica a biblioteca";

        if (codigo == CodigosDeErro.Restauracao.SemEspaco)
        {
            var precisa = Tamanho(detalhe?.BytesNecessarios ?? bytesDoBackup);
            var corpo = detalhe is { BytesLivres: { } livres }
                ? $"Ela precisa de cerca de {precisa} livres {discoDaBiblioteca}, e há {Tamanho(livres)}."
                : $"Ela precisa de cerca de {precisa} livres {discoDaBiblioteca}.";
            return new TextoDoErroDePreparo("Falta espaço para preparar a restauração", corpo, "Libere espaço e tente de novo.", false, true);
        }

        if (codigo == CodigosDeErro.Restauracao.PacoteCorrompido)
        {
            return new TextoDoErroDePreparo(
                "Este backup está danificado",
                "Um arquivo dentro dele não confere com o que foi gravado no backup, e a restauração parou antes de mudar qualquer coisa.",
                "Use outro backup.", false, false);
        }

        if (codigo == CodigosDeErro.Restauracao.FalhaNaArea)
        {
            return new TextoDoErroDePreparo(
                "Não deu para preparar a restauração",
                semLetra
                    ? "O ALEXANDRIA não conseguiu gravar na pasta temporária da biblioteca."
                    : $"O ALEXANDRIA não conseguiu gravar na pasta temporária do disco {disco}.",
                "Confira o espaço livre e tente de novo. Se o erro voltar, os detalhes estão no log.", true, true);
        }

        if (codigo == CodigosDeErro.Restauracao.MigracaoFalhou)
        {
            var versao = string.IsNullOrWhiteSpace(versaoDoBackup) ? string.Empty : $" ({versaoDoBackup})";
            return new TextoDoErroDePreparo(
                "Não deu para atualizar este backup",
                $"Ele é de uma versão anterior do ALEXANDRIA{versao} e precisava de um ajuste para esta; o ajuste não terminou.",
                "Os detalhes estão no log.", true, false);
        }

        if (codigo == CodigosDeErro.Restauracao.NaoAgendada)
        {
            return new TextoDoErroDePreparo(
                "Não deu para agendar a restauração",
                semLetra
                    ? "O registro dela não pôde ser gravado no disco da biblioteca."
                    : $"O registro dela não pôde ser gravado no disco {disco}.",
                "Confira o espaço livre e tente de novo.", false, true);
        }

        return new TextoDoErroDePreparo(
            "Não deu para preparar a restauração",
            "Algo inesperado impediu o preparo.",
            "Tente de novo. Se o erro voltar, os detalhes estão no log.", true, true);
    }

    // Avisos da volta (9) ------------------------------------------------------------------------------------------------

    /// <summary>A data do backup lida do NOME do arquivo (<c>ALEXANDRIA-AAAA-MM-DD-HHmm[-n].alexandria-backup</c>, hora local); nulo se nao bater.</summary>
    public static DateTimeOffset? DataDoNomeDoBackup(string? nome, TimeZoneInfo fuso)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            return null;
        }

        var arquivo = Path.GetFileName(nome);
        const string Prefixo = "ALEXANDRIA-";
        if (!arquivo.StartsWith(Prefixo, StringComparison.OrdinalIgnoreCase) || arquivo.Length < Prefixo.Length + 15)
        {
            return null;
        }

        var carimbo = arquivo.Substring(Prefixo.Length, 15);
        if (!DateTime.TryParseExact(carimbo, "yyyy-MM-dd-HHmm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return null;
        }

        return new DateTimeOffset(local, fuso.GetUtcOffset(local));
    }

    /// <summary>Primeira linha de "Restaurado: 11 livros do backup de 5 dez, 09:30" (a data some se o nome do arquivo nao a traz).</summary>
    public static string TituloDaVoltaRestaurada(int livros, DateTimeOffset? criadoEm, DateTimeOffset agora, TimeZoneInfo fuso)
    {
        var quantidade = FormatadorDeTextos.Plural(livros, "livro", "livros");
        return criadoEm is { } data
            ? $"Restaurado: {quantidade} do backup de {DataDoBackup(data, agora, fuso)}"
            : $"Restaurado: {quantidade} do backup";
    }

    /// <summary>"4 marcadores, 6 destaques e 7 notas." (so as que existem) e, se houver, "Elementos e Odisseia voltaram sem o PDF.".</summary>
    public static string? DetalheDaVoltaRestaurada(ContagensDoBackup? contagens, IReadOnlyList<string> semPdf, int totalSemPdf)
    {
        var partes = new List<string>(2);
        if (contagens is not null && FormatadorDeTextos.ContagemDeAnotacoes(contagens.Marcadores, contagens.Destaques, contagens.Notas) is { } marcas)
        {
            partes.Add(marcas + ".");
        }

        if (totalSemPdf > 0)
        {
            var nomes = semPdf.Count == totalSemPdf && totalSemPdf <= 100 ? NomesDosLivros(semPdf) : string.Empty;
            if (nomes.Length == 0)
            {
                partes.Add(totalSemPdf == 1 ? "1 livro voltou sem o PDF." : $"{totalSemPdf} livros voltaram sem o PDF.");
            }
            else
            {
                partes.Add($"{nomes} {(totalSemPdf == 1 ? "voltou" : "voltaram")} sem o PDF.");
            }
        }

        return partes.Count == 0 ? null : string.Join(" ", partes);
    }

    public const string TituloDaVoltaFalhou = "A restauração não terminou. Seus livros foram mantidos.";
    public const string DetalheDaVoltaFalhou = "A biblioteca é a mesma de antes de restaurar. Tente de novo pelo menu de três pontos, no alto da biblioteca. Se falhar outra vez, os detalhes estão no log.";
    public const string TituloDaVoltaNaoFeita = "A restauração não foi feita. Seus livros foram mantidos.";
    public const string DetalheDaVoltaAreaAlterada = "Os arquivos preparados para ela mudaram ou sumiram antes da troca; um antivírus ou uma limpeza de disco pode tê-los apagado. Restaure de novo pelo menu de três pontos, no alto da biblioteca.";
    public const string DetalheDaVoltaDiarioInvalido = "O registro da restauração estava danificado. Restaure de novo pelo menu de três pontos, no alto da biblioteca.";
    public const string TituloDaVoltaAmbigua = "A restauração foi interrompida e nada foi apagado";
    public const string DetalheDaVoltaAmbigua = "O ALEXANDRIA abriu a biblioteca que está na pasta de dados. Confira se os livros e as notas mais recentes estão aqui. Se faltar algo, não restaure de novo: os detalhes do que houve estão no log.";
    public const string DetalheDaVoltaAnteriorPendente = "Uma restauração antiga deixou a pasta “dados.anterior”, com a biblioteca de antes dela. Mova essa pasta para fora da pasta do ALEXANDRIA (a Área de Trabalho serve) e restaure de novo. Assim nada se perde.";

    /// <summary>Reserva para uma "nao restaurada" cujo codigo a tela nao conhece: como "nao feita", sem prometer causa.</summary>
    public const string DetalheDaVoltaGenerica = "Restaure de novo pelo menu de três pontos, no alto da biblioteca. Se falhar outra vez, os detalhes estão no log.";
}
