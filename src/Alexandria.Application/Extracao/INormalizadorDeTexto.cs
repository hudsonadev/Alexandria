namespace Alexandria.Application.Extracao;

/// <summary>Normalizacao do texto de uma pagina para o indice (ARCHITECTURE 4.6). Pura: sem relogio, disco nem estado.</summary>
public interface INormalizadorDeTexto
{
    /// <summary>Nunca lanca, qualquer que seja o texto (inclusive substitutos soltos e nao-caracteres). Nulo vira vazio.</summary>
    string Normalizar(string? textoBruto);

    /// <summary>Entra na versao do indice (<c>book_file.normalizer_version</c>, inteiro no DATA-MODEL 2.4). Sobe a cada mudanca de regra.</summary>
    int VersaoDoNormalizador { get; }
}
