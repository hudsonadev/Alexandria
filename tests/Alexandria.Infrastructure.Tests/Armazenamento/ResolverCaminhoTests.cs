using System.Diagnostics;
using Alexandria.Application.Armazenamento;
using Alexandria.Application.Erros;
using Alexandria.Domain;
using Alexandria.Infrastructure.Armazenamento;

namespace Alexandria.Infrastructure.Tests.Armazenamento;

public sealed class ResolverCaminhoTests : IDisposable
{
    private static readonly string Id = "0198e6a0-7b3c-7d11-9a2e-4f5b6c7d8e9f";

    private readonly AmbienteDeArmazenamento _ambiente = new();

    public void Dispose() => _ambiente.Dispose();

    public static TheoryData<string?> CaminhosHostis() => new()
    {
        null,
        "",
        " ",
        "livros",
        "livros/",
        $"livros/{Id}",
        $"livros/{Id}/",
        "../x.pdf",
        "livros/../x.pdf",
        $"livros/{Id}/../../x.pdf",
        $"livros/{Id}/..",
        $"livros/{Id}/...",
        $"livros/{Id}/./a.pdf",
        $"livros//{Id}/a.pdf",
        $"livros/{Id}//a.pdf",
        $"/livros/{Id}/a.pdf",
        $@"\livros\{Id}\a.pdf",
        $@"livros\{Id}\a.pdf",
        $@"livros/{Id}\a.pdf",
        $@"livros/{Id}/..\..\a.pdf",
        @"C:\Windows\win.ini",
        "C:/Windows/win.ini",
        "C:a.pdf",
        @"\\servidor\compartilhamento\a.pdf",
        "//servidor/compartilhamento/a.pdf",
        @"\\?\C:\Windows\win.ini",
        @"\\?\UNC\servidor\x\a.pdf",
        @"\\.\CON",
        $"livros/{Id}/CON.pdf",
        $"livros/{Id}/nul",
        $"livros/{Id}/COM1.pdf",
        $"livros/{Id}/lpt9.txt",
        $"livros/{Id}/a.pdf ",
        $"livros/{Id}/a.pdf.",
        $"livros/{Id}/ a.pdf",
        $"livros/{Id}/a:b.pdf",
        $"livros/{Id}/a.pdf:Zone.Identifier",
        $"livros/{Id}/a\0.pdf",
        $"livros/{Id}/a\n.pdf",
        $"livros/{Id}/a*.pdf",
        $"livros/{Id}/a?.pdf",
        $"livros/{Id}/a<b>.pdf",
        $"livros/{Id}/a|b.pdf",
        $"livros/{Id}/{new string('a', 256)}",
        $"livros/{Id}/a/b.pdf",
        $"outra/{Id}/a.pdf",
        $"LIVROS/{Id}/a.pdf",
        $"livros/{Id.ToUpperInvariant()}/a.pdf",
        "livros/nao-e-guid/a.pdf",
        "livros/00000000-0000-0000-0000-000000000000/a.pdf",
        $"livros/{Id.Replace("-", string.Empty)}/a.pdf",
    };

    [Theory]
    [MemberData(nameof(CaminhosHostis))]
    public async Task Caminho_hostil_e_recusado_sem_vazar_caminho(string? hostil)
    {
        var resultado = _ambiente.Armazenamento.ResolverCaminho(hostil!);

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.CaminhoInvalido, resultado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, _ambiente.Raiz);
        Assert.False(_ambiente.Armazenamento.Existe(hostil!));
    }

    [Fact]
    public async Task Caminho_valido_resolve_para_dentro_de_dados_livros()
    {
        var resultado = _ambiente.Armazenamento.ResolverCaminho($"livros/{Id}/Vol..1.pdf");

        Assert.True(resultado.Sucesso);
        Assert.Equal(Path.Combine(_ambiente.Pastas.Livros, Id, "Vol..1.pdf"), resultado.Valor);
    }

    [Fact]
    public async Task Nome_com_acentos_e_espacos_resolve()
    {
        var resultado = _ambiente.Armazenamento.ResolverCaminho($"livros/{Id}/relatório de leitura – edição nº 1.pdf");

        Assert.True(resultado.Sucesso);
    }

    [Fact]
    public async Task Junction_no_lugar_da_pasta_do_livro_e_recusada_e_nada_vaza_para_fora()
    {
        var fora = Path.Combine(_ambiente.Raiz, "fora");
        Directory.CreateDirectory(fora);
        File.WriteAllText(Path.Combine(fora, "a.pdf"), "alvo");
        using var junction = Junction.Criar(Path.Combine(_ambiente.Pastas.Livros, Id), fora);

        var resultado = _ambiente.Armazenamento.ResolverCaminho($"livros/{Id}/a.pdf");

        Assert.True(resultado.Falhou);
        Assert.Equal(CodigosDeErro.Armazenamento.PontoDeReanalise, resultado.Erro.Codigo);
        AmbienteDeArmazenamento.AssertSemCaminho(resultado.Erro, _ambiente.Raiz);
        Assert.False(_ambiente.Armazenamento.Existe($"livros/{Id}/a.pdf"));
    }

    [Fact]
    public async Task Junction_na_pasta_livros_e_recusada()
    {
        Directory.Delete(_ambiente.Pastas.Livros);
        var fora = Path.Combine(_ambiente.Raiz, "fora");
        Directory.CreateDirectory(Path.Combine(fora, Id));
        using var junction = Junction.Criar(_ambiente.Pastas.Livros, fora);

        var resultado = _ambiente.Armazenamento.ResolverCaminho($"livros/{Id}/a.pdf");

        Assert.Equal(CodigosDeErro.Armazenamento.PontoDeReanalise, resultado.Erro.Codigo);
    }

    [Fact]
    public async Task Arquivo_que_e_symlink_ou_junction_nao_e_seguido_pela_remocao_definitiva()
    {
        var fora = Path.Combine(_ambiente.Raiz, "fora");
        Directory.CreateDirectory(fora);
        var alvo = Path.Combine(fora, "importante.txt");
        File.WriteAllText(alvo, "nao apague");
        using var junction = Junction.Criar(Path.Combine(_ambiente.Pastas.Livros, Id), fora);

        var apagado = await _ambiente.Armazenamento.ApagarDefinitivamenteAsync($"livros/{Id}/importante.txt", CancellationToken.None);

        Assert.Equal(CodigosDeErro.Armazenamento.PontoDeReanalise, apagado.Erro.Codigo);
        Assert.True(File.Exists(alvo));
    }

    /// <summary>Junction NTFS (nao exige privilegio de administrador). Descartar remove so o atalho.</summary>
    private sealed class Junction : IDisposable
    {
        private readonly string _atalho;

        private Junction(string atalho) => _atalho = atalho;

        public static Junction Criar(string atalho, string alvo)
        {
            var info = new ProcessStartInfo("cmd.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            info.ArgumentList.Add("/c");
            info.ArgumentList.Add("mklink");
            info.ArgumentList.Add("/J");
            info.ArgumentList.Add(atalho);
            info.ArgumentList.Add(alvo);
            using var processo = Process.Start(info)!;
            processo.StandardOutput.ReadToEnd();
            processo.StandardError.ReadToEnd();
            processo.WaitForExit();
            Assert.Equal(0, processo.ExitCode);
            return new Junction(atalho);
        }

        public void Dispose()
        {
            if (Directory.Exists(_atalho))
            {
                Directory.Delete(_atalho, recursive: false);
            }
        }
    }
}
