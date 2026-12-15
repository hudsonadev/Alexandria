namespace Alexandria.Domain.Tests;

public class MarcadorTests
{
    private static readonly DateTimeOffset Agora = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Novo_gera_id_versao_7_e_guarda_os_dados()
    {
        var livro = LivroId.Novo();

        var m = Marcador.Novo(livro, new NumeroPagina(7), Agora);

        Assert.True(IdentificadoresV7.EhVersao7(m.Id));
        Assert.Equal(livro, m.LivroId);
        Assert.Equal(7, m.Pagina.Valor);
        Assert.Equal(Agora, m.CriadoEm);
    }

    [Fact]
    public void Rejeita_id_vazio()
    {
        Assert.Throws<ArgumentException>(() => new Marcador(Guid.Empty, LivroId.Novo(), new NumeroPagina(1), Agora));
    }
}
