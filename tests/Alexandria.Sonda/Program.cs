using Alexandria.Infrastructure.Instancia;
using Alexandria.Sonda;

// Uso: Alexandria.Sonda <identificador>
// Linha 1 na saida: PRIMEIRA (segura o mutex e espera uma linha na entrada padrao para sair)
//                   ou SEGUNDA ativou=True|False (avisa a primeira e sai).
// Como primeira, imprime ATIVADA a cada pedido de ativacao recebido.
// Modos --falso-*: extrator de mentira que fala (ou desrespeita) o protocolo NDJSON do E2-2. Ver ExtratorFalso.
// Modo --gravar-posicao: grava a posicao de leitura de um livro num banco e sai (criterio 3 da aceitacao, E3-2). Ver GravadorDePosicaoNoProcesso.
if (args.Length > 0 && args[0] == "--gravar-posicao")
{
    return await GravadorDePosicaoNoProcesso.ExecutarAsync(args);
}

// Modo --reiniciada <identificador> <pasta-de-sinais>: faz o que o NOVO processo de um reinicio faz na partida (E6-5), sem janela:
// espera o processo anterior terminar (ALEXANDRIA_REINICIO_AGUARDAR_PID, ate 30 s), adquire a instancia unica e deixa sinais em arquivos
// (pid.txt, iniciou.txt, resultado.txt = PRIMEIRA|SEGUNDA); depois espera o arquivo "sair" (ate 60 s) e encerra.
if (args.Length == 3 && args[0] == "--reiniciada")
{
    return ReiniciadaNoProcesso.Executar(args[1], args[2]);
}

if (args.Length > 0 && args[0].StartsWith("--falso-", StringComparison.Ordinal))
{
    return await ExtratorFalso.ExecutarAsync(args);
}

if (args.Length != 1)
{
    Console.Error.WriteLine("uso: Alexandria.Sonda <identificador>");
    return 2;
}

using var instancia = InstanciaUnica.Adquirir(args[0]);
if (instancia.EhPrimeira)
{
    instancia.AtivacaoSolicitada += (_, _) => Console.Out.WriteLine("ATIVADA");
    Console.Out.WriteLine("PRIMEIRA");
    Console.In.ReadLine();
    return 0;
}

var ativou = instancia.AtivarPrimeira(TimeSpan.FromSeconds(5));
Console.Out.WriteLine($"SEGUNDA ativou={ativou}");
return ativou ? 0 : 1;
