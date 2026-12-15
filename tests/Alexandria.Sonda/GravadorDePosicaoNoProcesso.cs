using System.Globalization;
using Alexandria.Application.Leitura;
using Alexandria.Domain;
using Alexandria.Infrastructure.Persistencia;
using Microsoft.Extensions.Logging.Abstractions;

namespace Alexandria.Sonda;

/// <summary>
/// Modo --gravar-posicao: um processo SEPARADO que faz o papel do app que leu, gravou a posicao e foi encerrado (criterio 3 do
/// ARCHITECTURE 8.5). Usa os mesmos casos de uso do app (SalvarPosicao + GravadorDePosicao) sobre o banco que recebe.
/// Uso: --gravar-posicao &lt;arquivo-do-banco&gt; &lt;livroId&gt; &lt;pagina&gt; &lt;fracao&gt; &lt;zoom|ajustar&gt;
/// Saida: "GRAVOU" e codigo 0, ou "FALHOU &lt;codigo&gt;" e codigo 1.
/// </summary>
internal static class GravadorDePosicaoNoProcesso
{
    public static async Task<int> ExecutarAsync(string[] args)
    {
        if (args.Length != 6)
        {
            Console.Error.WriteLine("uso: --gravar-posicao <banco> <livroId> <pagina> <fracao> <zoom|ajustar>");
            return 2;
        }

        var livro = new LivroId(Guid.Parse(args[2]));
        var zoom = args[5] == "ajustar" ? ModoZoom.Ajustar : ModoZoom.ComFator(double.Parse(args[5], CultureInfo.InvariantCulture));
        var ponto = new PontoDeLeitura(new NumeroPagina(int.Parse(args[3], CultureInfo.InvariantCulture)), double.Parse(args[4], CultureInfo.InvariantCulture), zoom);

        var fabrica = new FabricaDeConexaoSqlite(args[1]);
        var salvar = new SalvarPosicao(new FabricaDeUnidadeDeTrabalho(fabrica), TimeProvider.System, NullLogger<SalvarPosicao>.Instance);
        await using var gravador = new GravadorDePosicao(salvar, livro, TimeProvider.System, NullLogger<GravadorDePosicao>.Instance);
        gravador.Registrar(ponto);
        var resultado = await gravador.DescarregarAsync();
        if (resultado.Falhou)
        {
            Console.Out.WriteLine("FALHOU " + resultado.Erro.Codigo);
            return 1;
        }

        Console.Out.WriteLine("GRAVOU");
        return 0;
    }
}
