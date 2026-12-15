using Alexandria.Infrastructure.Logs;

namespace Alexandria.Infrastructure.Tests.Logs;

public sealed class SaneadorDeTextoTests
{
    [Theory]
    [InlineData(@"Could not find file 'C:\Users\Maria da Silva\Documents\Dom Casmurro.pdf'.")]
    [InlineData(@"Falha em C:\Users\h\AppData\Local\ALEXANDRIA\dados\alexandria.db")]
    [InlineData("Falha em C:/Users/h/AppData/Local/ALEXANDRIA/dados/alexandria.db")]
    [InlineData(@"Acesso negado a '\\servidor\compartilhado\livros\Memorias Postumas.pdf'")]
    [InlineData("Abrindo file:///C:/Users/h/Documents/Meu%20Livro.pdf agora")]
    [InlineData(@"   at Foo.Bar() in C:\Projetos\Alexandria\Foo.cs:line 42")]
    [InlineData(@"Nao achei livros\0192abcd\Grande Sertao Veredas.pdf")]
    [InlineData("Nao achei Grande Sertao Veredas.pdf no disco")]
    [InlineData(@"d:\x\y.txt")]
    public void Caminhos_viram_marcador_e_nao_sobra_nome_nem_pasta(string texto)
    {
        var saneado = SaneadorDeTexto.Sanear(texto);

        Assert.Contains("<", saneado, StringComparison.Ordinal);
        foreach (var vazamento in new[]
                 {
                     "Users", "Maria", "Silva", "Casmurro", "Documents", "AppData", "servidor", "compartilhado",
                     "Postumas", "Memorias", "Sertao", "Veredas", "Meu%20", "Projetos", "alexandria.db", "0192abcd", "x\\y",
                 })
        {
            Assert.DoesNotContain(vazamento, saneado, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Pilha_mantem_o_metodo_e_o_numero_da_linha()
    {
        var saneado = SaneadorDeTexto.Sanear(@"   at Alexandria.Foo.Bar(Int32 x) in C:\Projetos\Alexandria\Foo.cs:line 42");

        Assert.Contains("Alexandria.Foo.Bar(Int32 x)", saneado, StringComparison.Ordinal);
        Assert.Contains(":line 42", saneado, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Livro 0192e1f4 importado em 350 ms")]
    [InlineData("Paginas 3/4 processadas")]
    [InlineData("Tipo System.IO.FileNotFoundException na etapa 2")]
    [InlineData("")]
    public void Texto_sem_caminho_passa_intacto(string texto)
    {
        Assert.Equal(texto, SaneadorDeTexto.Sanear(texto));
    }

    [Fact]
    public void Saneamento_e_idempotente()
    {
        var uma = SaneadorDeTexto.Sanear(@"x C:\a\b.pdf y");

        Assert.Equal(uma, SaneadorDeTexto.Sanear(uma));
    }

    [Fact]
    public void Texto_hostil_enorme_e_processado_em_tempo_razoavel()
    {
        var hostil = new string('\\', 20000) + new string('a', 20000) + "C:" + new string('/', 20000);

        var relogio = System.Diagnostics.Stopwatch.StartNew();
        SaneadorDeTexto.Sanear(hostil);

        Assert.True(relogio.Elapsed < TimeSpan.FromSeconds(5));
    }
}
