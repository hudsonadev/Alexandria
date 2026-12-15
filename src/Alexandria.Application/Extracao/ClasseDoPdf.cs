namespace Alexandria.Application.Extracao;

/// <summary>
/// Resultado da inspecao de um PDF (ARCHITECTURE 2.4 e 4.5). So <see cref="Ok"/> pode virar livro.
/// "Truncado" e "corrompido" nao sao classes a parte: ambos sao <see cref="Danificado"/> quando o PDFium nao
/// consegue abrir (quando consegue e acha paginas, a classe e <see cref="Ok"/> e a perda aparece na extracao, E5).
/// </summary>
public enum ClasseDoPdf
{
    /// <summary>Abriu e tem paginas. Inclui PDF protegido so pelo dono (DEC-021: copiar/imprimir proibidos nao impedem a importacao).</summary>
    Ok,

    /// <summary>Exige senha para abrir; e recusado (DEC-021, Q-04).</summary>
    ProtegidoPorSenha,

    /// <summary>Tem a assinatura de PDF, mas o PDFium nao conseguiu abrir (truncado, sem trailer, corrompido) ou nao achou paginas.</summary>
    Danificado,

    /// <summary>O arquivo nao comeca com a assinatura <c>%PDF-</c>.</summary>
    NaoEPdf,

    /// <summary>Arquivo de zero byte.</summary>
    Vazio,

    /// <summary>Falha do PDFium que nao e nenhuma das anteriores (codigo no detalhe tecnico).</summary>
    ErroInesperado,
}
