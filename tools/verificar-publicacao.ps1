# Verifica uma pasta gerada por tools\publicar.ps1 (E7-4). Compativel com Windows PowerShell 5.1. So le (e roda o
# Extractor da propria pasta publicada com stdin vazio, para provar que ele sobe). Sai com 0 se tudo passou, 1 se algo falhou.
#   .\tools\verificar-publicacao.ps1 -Pasta artefatos\publicacao\<pasta>
param(
    [Parameter(Mandatory = $true)][string]$Pasta,
    [switch]$SemExecutarExtractor
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$pasta = (Resolve-Path $Pasta).Path
$utf8 = New-Object System.Text.UTF8Encoding($false)
$falhas = New-Object System.Collections.ArrayList
function Falha([string]$msg) { [void]$falhas.Add($msg); Write-Host "  FALHA: $msg" }
function Ok([string]$msg) { Write-Host "  ok: $msg" }

Write-Host "Verificando $pasta"

# 1. Arquivos obrigatorios (caminhos relativos a pasta publicada).
$obrigatorios = @(
    'Alexandria.exe', 'Alexandria.dll', 'Alexandria.deps.json', 'Alexandria.runtimeconfig.json',
    'Alexandria.Application.dll', 'Alexandria.Domain.dll', 'Alexandria.Infrastructure.dll',
    'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll', 'System.Private.CoreLib.dll', 'PresentationFramework.dll', 'wpfgfx_cor3.dll',
    'WebView2Loader.dll', 'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.Wpf.dll',
    'e_sqlite3.dll', 'Microsoft.Data.Sqlite.dll', 'Dapper.dll', 'Serilog.dll',
    'extractor\Alexandria.Extractor.exe', 'extractor\Alexandria.Extractor.dll', 'extractor\Alexandria.Extractor.deps.json',
    'extractor\Alexandria.Extractor.runtimeconfig.json', 'extractor\pdfium.dll', 'extractor\PDFiumCore.dll',
    'extractor\hostfxr.dll', 'extractor\hostpolicy.dll', 'extractor\coreclr.dll', 'extractor\System.Private.CoreLib.dll',
    'Viewer\index.html', 'Viewer\viewer.js', 'Viewer\leitor.js', 'Viewer\protocolo.js', 'Viewer\viewer.css',
    'Viewer\pdfjs\pdf.mjs', 'Viewer\pdfjs\pdf.worker.mjs', 'Viewer\pdfjs\MANIFESTO.sha256', 'Viewer\pdfjs\LICENSE',
    'THIRD-PARTY-NOTICES.txt'
)
$faltando = @($obrigatorios | Where-Object { -not (Test-Path (Join-Path $pasta $_)) })
if ($faltando.Count -gt 0) { foreach ($f in $faltando) { Falha "arquivo obrigatorio ausente: $f" } } else { Ok "$($obrigatorios.Count) arquivos obrigatorios presentes" }

# 2. Autocontido: runtimeconfig com includedFrameworks no app e no extractor.
foreach ($rc in @('Alexandria.runtimeconfig.json', 'extractor\Alexandria.Extractor.runtimeconfig.json')) {
    $caminho = Join-Path $pasta $rc
    if (-not (Test-Path $caminho)) { continue }
    $j = [System.IO.File]::ReadAllText($caminho, $utf8) | ConvertFrom-Json
    if (-not $j.runtimeOptions.includedFrameworks) { Falha "$rc nao e autocontido (sem includedFrameworks)" }
    else { Ok ("$rc autocontido: " + (($j.runtimeOptions.includedFrameworks | ForEach-Object { "$($_.name) $($_.version)" }) -join ', ')) }
}

# 3. Nada de teste, simbolos ou documentacao de pacotes.
$indesejados = @(Get-ChildItem -Path $pasta -Recurse -File | Where-Object {
    $_.Name -match '\.pdb$' -or $_.Name -match '(?i)xunit|testhost|\.Tests\.|TestPlatform|coverlet|Alexandria\.Sonda' -or
    ($_.Name -match '^Microsoft\.Web\.WebView2\..*\.xml$')
})
if ($indesejados.Count -gt 0) { foreach ($f in $indesejados) { Falha ('arquivo indesejado: ' + $f.FullName.Substring($pasta.Length + 1)) } } else { Ok 'sem .pdb, sem arquivos de teste, sem .xml de documentacao' }

# 4. Hashes do PDF.js contra o manifesto vendorizado (e contra o do repositorio).
$pastaPdfjs = Join-Path $pasta 'Viewer\pdfjs'
$manifesto = Join-Path $pastaPdfjs 'MANIFESTO.sha256'
if (Test-Path $manifesto) {
    $linhas = @([System.IO.File]::ReadAllText($manifesto, $utf8).Split("`n") | Where-Object { $_.Trim().Length -gt 0 })
    $conhecidos = @{}
    $ruins = 0
    foreach ($linha in $linhas) {
        $hash = $linha.Substring(0, 64); $rel = $linha.Substring(66).Trim()
        $conhecidos[$rel] = $true
        $arq = Join-Path $pastaPdfjs ($rel.Replace('/', '\'))
        if (-not (Test-Path $arq)) { Falha "pdfjs: falta $rel"; $ruins++ }
        elseif ((Get-FileHash -Algorithm SHA256 -Path $arq).Hash.ToLowerInvariant() -ne $hash) { Falha "pdfjs: hash diferente em $rel"; $ruins++ }
    }
    $extras = @(Get-ChildItem -Path $pastaPdfjs -Recurse -File | Where-Object { $_.Name -ne 'MANIFESTO.sha256' } | ForEach-Object { $_.FullName.Substring($pastaPdfjs.Length + 1).Replace('\', '/') } | Where-Object { -not $conhecidos.ContainsKey($_) })
    foreach ($e in $extras) { Falha "pdfjs: arquivo fora do manifesto: $e"; $ruins++ }
    $original = Join-Path $raiz 'src\Alexandria.Desktop\Viewer\Web\pdfjs\MANIFESTO.sha256'
    if ((Test-Path $original) -and ((Get-FileHash $original).Hash -ne (Get-FileHash $manifesto).Hash)) { Falha 'MANIFESTO.sha256 publicado difere do do repositorio' }
    if ($ruins -eq 0) { Ok "pdfjs: $($linhas.Count) arquivos conferem com o manifesto, nenhum extra" }
}

# 5. Avisos de terceiros: copia identica a da raiz e todo pacote dos deps.json consta.
$avisosRaiz = Join-Path $raiz 'THIRD-PARTY-NOTICES.txt'
$avisosPub = Join-Path $pasta 'THIRD-PARTY-NOTICES.txt'
if ((Test-Path $avisosRaiz) -and (Test-Path $avisosPub)) {
    if ((Get-FileHash $avisosRaiz).Hash -ne (Get-FileHash $avisosPub).Hash) { Falha 'THIRD-PARTY-NOTICES.txt publicado difere do da raiz' } else { Ok 'THIRD-PARTY-NOTICES.txt identico ao da raiz' }
    $linhasAvisos = @([System.IO.File]::ReadAllText($avisosPub, $utf8).Replace("`r`n", "`n").Split("`n") | ForEach-Object { $_.Trim() })
    $pacotesCopiados = @{}
    foreach ($deps in @('Alexandria.deps.json', 'extractor\Alexandria.Extractor.deps.json')) {
        $caminho = Join-Path $pasta $deps
        if (-not (Test-Path $caminho)) { continue }
        $j = [System.IO.File]::ReadAllText($caminho, $utf8) | ConvertFrom-Json
        foreach ($lib in $j.libraries.PSObject.Properties) {
            if ($lib.Value.type -eq 'package') { $pacotesCopiados[$lib.Name.Replace('/', ' ')] = $deps }
        }
    }
    $semAviso = @($pacotesCopiados.Keys | Where-Object { $linhasAvisos -notcontains ('* ' + $_) })
    foreach ($p in $semAviso) { Falha "pacote copiado sem aviso em THIRD-PARTY-NOTICES.txt: $p (de $($pacotesCopiados[$p]))" }
    if ($semAviso.Count -eq 0) { Ok "$($pacotesCopiados.Count) pacotes NuGet dos deps.json constam dos avisos" }
    $configDoApp = Join-Path $pasta 'Alexandria.runtimeconfig.json'
    if (Test-Path $configDoApp) {
        $runtimeVersao = (([System.IO.File]::ReadAllText($configDoApp, $utf8) | ConvertFrom-Json).runtimeOptions.includedFrameworks | Where-Object { $_.name -eq 'Microsoft.NETCore.App' }).version
        foreach ($rp in @('Microsoft.NETCore.App.Runtime.win-x64', 'Microsoft.WindowsDesktop.App.Runtime.win-x64')) {
            if ($linhasAvisos -notcontains ("* $rp $runtimeVersao")) { Falha "runtime pack sem aviso: $rp $runtimeVersao" }
        }
    }
}

# 6. O Extractor sobe a partir da pasta publicada (stdin vazio; deve terminar com um dos codigos documentados 0 a 6).
if (-not $SemExecutarExtractor) {
    $exe = Join-Path $pasta 'extractor\Alexandria.Extractor.exe'
    if (Test-Path $exe) {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $exe; $psi.UseShellExecute = $false; $psi.RedirectStandardInput = $true
        $psi.RedirectStandardOutput = $true; $psi.RedirectStandardError = $true; $psi.CreateNoWindow = $true
        $psi.WorkingDirectory = (Join-Path $pasta 'extractor')
        $p = [System.Diagnostics.Process]::Start($psi)   # processo criado aqui; encerrado aqui
        try {
            $p.StandardInput.Close()
            if (-not $p.WaitForExit(20000)) { Falha 'Extractor nao terminou em 20 s com stdin vazio'; $p.Kill() }
            elseif ($p.ExitCode -gt 6) { Falha ("Extractor terminou com codigo inesperado {0} (0x{1:X})" -f $p.ExitCode, $p.ExitCode) }
            else { Ok "Extractor da pasta publicada sobe e termina com codigo $($p.ExitCode) (stdin vazio)" }
        } finally { if (-not $p.HasExited) { $p.Kill() }; $p.Dispose() }
    }
}

# 7. Tamanho medido.
$arquivos = @(Get-ChildItem -Path $pasta -Recurse -File)
$total = ($arquivos | Measure-Object -Property Length -Sum).Sum
Write-Host ("  tamanho total: {0:N1} MB em {1} arquivos" -f ($total / 1MB), $arquivos.Count)
foreach ($sub in @('extractor', 'Viewer')) {
    if (-not (Test-Path (Join-Path $pasta $sub))) { continue }
    $t = (Get-ChildItem -Path (Join-Path $pasta $sub) -Recurse -File | Measure-Object -Property Length -Sum).Sum
    Write-Host ("    {0}\ : {1:N1} MB" -f $sub, ($t / 1MB))
}
$cultura = @(Get-ChildItem -Path $pasta -Directory | Where-Object { $_.Name -match '^[a-z]{2}(-[A-Za-z]+)?$' })
$tc = 0; foreach ($d in $cultura) { $tc += (Get-ChildItem -Path $d.FullName -Recurse -File | Measure-Object -Property Length -Sum).Sum }
Write-Host ("    satelites de idioma ({0} pastas): {1:N1} MB" -f $cultura.Count, ($tc / 1MB))

if ($falhas.Count -gt 0) { Write-Host "VERIFICACAO FALHOU: $($falhas.Count) problema(s)."; exit 1 }
Write-Host 'VERIFICACAO OK.'
exit 0
