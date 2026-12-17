using Alexandria.Extractor;

// Alexandria.Extractor: um processo por livro (ARCHITECTURE 4.3). Protocolo NDJSON em ProtocoloDoExtrator (Application).
// Nao usa argumentos de linha de comando: o comando e o caminho chegam por stdin.
using var inspetor = new InspetorPdfium();
var sessao = new SessaoDoExtrator(
    Console.OpenStandardInput(),
    Console.OpenStandardOutput(),
    Console.OpenStandardError(),
    inspetor.Inspecionar,
    inspetor.Extrair,
    inspetor.RenderizarCapa);

return sessao.Executar();
