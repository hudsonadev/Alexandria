# Gera THIRD-PARTY-NOTICES.txt (raiz do projeto) a partir do modelo tools\avisos-fixos.txt e dos pacotes restaurados.
# Compativel com Windows PowerShell 5.1. So le: cache do NuGet, obj\project.assets.json, nuspec, arquivos de licenca dos pacotes.
# Nunca inventa texto de licenca: o que nao for lido de um arquivo vira "NAO VERIFICADO" ou "TEXTO-PADRAO" (ver o modelo).
#
# Uso:
#   .\tools\gerar-avisos.ps1                 grava THIRD-PARTY-NOTICES.txt na raiz
#   .\tools\gerar-avisos.ps1 -Verificar      nao grava; sai com 1 se o arquivo da raiz difere do que seria gerado
# Pre-requisito: dotnet restore feito (obj\project.assets.json) e os runtime packs win-x64 no cache (dotnet publish autocontido).
param(
    [string]$Saida,
    [string]$CacheNuGet,
    [string]$VersaoDoRuntime,
    [switch]$Verificar
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $Saida) { $Saida = Join-Path $raiz 'THIRD-PARTY-NOTICES.txt' }
if (-not $CacheNuGet) {
    if ($env:NUGET_PACKAGES) { $CacheNuGet = $env:NUGET_PACKAGES } else { $CacheNuGet = Join-Path $env:USERPROFILE '.nuget\packages' }
}
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Ler-Texto([string]$caminho) {
    $t = [System.IO.File]::ReadAllText($caminho, $utf8)
    $t = $t.Replace("`r`n", "`n").Replace("`r", "`n").TrimEnd("`n", ' ', "`t")
    return $t
}

# ---- textos de licenca deduplicados por conteudo ----
$textos = New-Object System.Collections.ArrayList   # @{ Id; Hash; Nome; Texto; Origens }
function Registrar-Texto([string]$caminho, [string]$origem) {
    $texto = Ler-Texto $caminho
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $hash = [BitConverter]::ToString($sha.ComputeHash($utf8.GetBytes($texto))).Replace('-', '')
    foreach ($t in $textos) {
        if ($t.Hash -eq $hash) { if ($t.Origens -notcontains $origem) { [void]$t.Origens.Add($origem) }; return $t.Id }
    }
    $id = 'L{0:00}' -f ($textos.Count + 1)
    $o = New-Object System.Collections.ArrayList
    [void]$o.Add($origem)
    [void]$textos.Add([pscustomobject]@{ Id = $id; Hash = $hash; Nome = [System.IO.Path]::GetFileName($caminho); Texto = $texto; Origens = $o })
    return $id
}

function Nuspec-De([string]$pastaDoPacote) {
    $arq = Get-ChildItem -Path $pastaDoPacote -Filter '*.nuspec' -File | Select-Object -First 1
    if (-not $arq) { throw "nuspec nao encontrado em $pastaDoPacote" }
    [xml]$xml = [System.IO.File]::ReadAllText($arq.FullName, $utf8)
    $m = $xml.package.metadata
    $lic = $m.license
    $tipo = ''; $valor = ''
    if ($lic) { $tipo = [string]$lic.type; $valor = [string]$lic.'#text' }
    return [pscustomobject]@{
        Licenca   = $valor; TipoLicenca = $tipo
        Copyright = ([string]$m.copyright).Trim()
        Url       = ([string]$m.projectUrl).Trim()
    }
}

function Arquivos-De-Licenca([string]$pastaDoPacote) {
    return @(Get-ChildItem -Path $pastaDoPacote -File | Where-Object { $_.Name -match '^(LICEN[SC]E|NOTICE|THIRD[-_ ]?PARTY|COPYING)' } | Sort-Object Name)
}

# ---- textos-padrao (referencia para pacotes que declaram so o SPDX) ----
$versoes = @(Get-ChildItem -Path (Join-Path $CacheNuGet 'microsoft.netcore.app.runtime.win-x64') -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '10.*' } | Sort-Object { [version]($_.Name -replace '[^0-9.].*$', '') } )
if (-not $VersaoDoRuntime) {
    if ($versoes.Count -eq 0) { throw 'Runtime pack microsoft.netcore.app.runtime.win-x64 10.x nao esta no cache: rode um dotnet publish autocontido antes (tools\publicar.ps1).' }
    $VersaoDoRuntime = $versoes[$versoes.Count - 1].Name
}
$pastaNetCore = Join-Path $CacheNuGet "microsoft.netcore.app.runtime.win-x64\$VersaoDoRuntime"
$pastaDesktop = Join-Path $CacheNuGet "microsoft.windowsdesktop.app.runtime.win-x64\$VersaoDoRuntime"
foreach ($p in @($pastaNetCore, $pastaDesktop)) { if (-not (Test-Path $p)) { throw "Runtime pack ausente no cache: $p" } }

$idMit = Registrar-Texto (Join-Path $pastaNetCore 'LICENSE.TXT') 'texto-padrao MIT (LICENSE.TXT do runtime pack .NET)'
$idApache = Registrar-Texto (Join-Path $raiz 'src\Alexandria.Desktop\Viewer\Web\pdfjs\LICENSE') 'texto-padrao Apache-2.0 (LICENSE do pdfjs-dist)'

function Descrever-Pacote([string]$id, [string]$versao, [string]$pasta, [bool]$distribuido, [string]$titulo) {
    $n = Nuspec-De $pasta
    $arquivos = Arquivos-De-Licenca $pasta
    $l = New-Object System.Collections.ArrayList
    [void]$l.Add("* $id $versao")
    if ($titulo) { [void]$l.Add("    $titulo") }
    if ($n.TipoLicenca -eq 'expression') { [void]$l.Add("    Licenca declarada (SPDX, no nuspec): $($n.Licenca)") }
    elseif ($n.TipoLicenca -eq 'file') { [void]$l.Add("    Licenca declarada: arquivo $($n.Licenca) do pacote") }
    else { [void]$l.Add('    Licenca declarada: [NAO VERIFICADO] o nuspec nao declara licenca') }
    if ($n.Copyright) { [void]$l.Add("    Copyright (nuspec): $($n.Copyright)") }
    if ($n.Url) { [void]$l.Add("    Origem: $($n.Url)") }
    if ($distribuido) { [void]$l.Add('    Distribuido: sim') } else { [void]$l.Add('    Distribuido: nao (nenhum arquivo deste pacote vai na publicacao)') }
    $refsLicenca = @(); $refsAvisos = @()
    foreach ($a in $arquivos) {
        $ref = "{0} ({1})" -f (Registrar-Texto $a.FullName "$id $versao"), $a.Name
        if ($a.Name -match '^(LICEN[SC]E|COPYING)') { $refsLicenca += $ref } else { $refsAvisos += $ref }
    }
    if ($refsLicenca.Count -gt 0) { [void]$l.Add('    Texto [TEXTO NO PACOTE]: ' + ($refsLicenca -join '; ')) }
    elseif ($n.TipoLicenca -eq 'expression' -and $n.Licenca -eq 'MIT') { [void]$l.Add("    Texto [TEXTO-PADRAO]: MIT, ver $idMit; o pacote nao traz o arquivo de licenca") }
    elseif ($n.TipoLicenca -eq 'expression' -and $n.Licenca -eq 'Apache-2.0') { [void]$l.Add("    Texto [TEXTO-PADRAO]: Apache-2.0, ver $idApache; o pacote nao traz o arquivo de licenca") }
    else { [void]$l.Add('    Texto [NAO VERIFICADO]: sem arquivo de licenca no pacote e sem SPDX conhecido; conferir a origem') }
    if ($refsAvisos.Count -gt 0) { [void]$l.Add('    Avisos de terceiros do pacote [TEXTO NO PACOTE]: ' + ($refsAvisos -join '; ')) }
    return ($l -join "`n")
}

# ---- runtime packs ----
$secaoRuntime = @(
    (Descrever-Pacote 'Microsoft.NETCore.App.Runtime.win-x64' $VersaoDoRuntime $pastaNetCore $true '.NET runtime (CoreCLR e bibliotecas base)'),
    (Descrever-Pacote 'Microsoft.WindowsDesktop.App.Runtime.win-x64' $VersaoDoRuntime $pastaDesktop $true 'WPF e Windows Desktop (WindowsBase, PresentationFramework etc.)')
) -join "`n`n"

# ---- pacotes NuGet das dependencias ----
$pacotes = @{}   # chave "id|versao" -> distribuido
foreach ($projeto in @('Alexandria.Desktop', 'Alexandria.Extractor')) {
    $arq = Join-Path $raiz "src\$projeto\obj\project.assets.json"
    if (-not (Test-Path $arq)) { throw "Falta $arq : rode dotnet restore." }
    $j = [System.IO.File]::ReadAllText($arq, $utf8) | ConvertFrom-Json
    $alvos = @($j.targets.PSObject.Properties)
    $alvo = $alvos | Where-Object { $_.Name -like '*/win-x64' } | Select-Object -First 1
    if (-not $alvo) { $alvo = $alvos | Select-Object -First 1 }
    foreach ($lib in $alvo.Value.PSObject.Properties) {
        if ($lib.Value.type -ne 'package') { continue }
        $partes = $lib.Name.Split('/')
        $dist = $false
        # Distribuido = algum arquivo real de runtime/native/resource (o marcador "_._" do NuGet nao e copiado).
        foreach ($k in @('runtime', 'native', 'runtimeTargets', 'resource')) {
            if ($lib.Value.PSObject.Properties[$k]) {
                foreach ($a in $lib.Value.$k.PSObject.Properties) { if (-not $a.Name.EndsWith('/_._')) { $dist = $true } }
            }
        }
        $chave = $partes[0] + '|' + $partes[1]
        if (-not $pacotes.ContainsKey($chave)) { $pacotes[$chave] = $dist } elseif ($dist) { $pacotes[$chave] = $true }
    }
}
$chaves = [string[]]@($pacotes.Keys)
[System.Array]::Sort($chaves, [System.StringComparer]::OrdinalIgnoreCase)
$blocos = New-Object System.Collections.ArrayList
foreach ($c in $chaves) {
    $p = $c.Split('|')
    $pasta = Join-Path $CacheNuGet ($p[0].ToLowerInvariant() + '\' + $p[1])
    if (-not (Test-Path $pasta)) { throw "Pacote $($p[0]) $($p[1]) nao esta no cache ($pasta)." }
    [void]$blocos.Add((Descrever-Pacote $p[0] $p[1] $pasta $pacotes[$c] ''))
}
$secaoPacotes = $blocos -join "`n`n"

# ---- modelo ----
$modelo = Ler-Texto (Join-Path $PSScriptRoot 'avisos-fixos.txt')
$props = [xml][System.IO.File]::ReadAllText((Join-Path $raiz 'Directory.Build.props'), $utf8)
$versaoApp = [string]($props.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
$pdfjs = (Get-Content -Raw -Path (Join-Path $raiz 'src\Alexandria.Desktop\Viewer\Web\pdfjs\PACKAGE.json') | ConvertFrom-Json).version

# Textos de licenca (secao 10): ordem pelo Id.
$sb = New-Object System.Text.StringBuilder
foreach ($t in $textos) {
    [void]$sb.Append("----- $($t.Id): $($t.Nome) -----`n")
    [void]$sb.Append("Origem: " + ($t.Origens -join '; ') + "`n`n")
    [void]$sb.Append($t.Texto + "`n`n")
}
# Inclusoes literais do modelo (secao 5) nao entram na secao 10.
$saidaTexto = [regex]::Replace($modelo, '@@INCLUIR (.+?)@@', {
    param($m)
    return (Ler-Texto (Join-Path $raiz $m.Groups[1].Value))
})
# Os Ids so ficam estaveis depois de percorrer pacotes; a secao 10 e montada por ultimo.
$saidaTexto = $saidaTexto.Replace('@@VERSAO@@', $versaoApp).Replace('@@VERSAOPDFJS@@', $pdfjs).Replace('@@RUNTIME@@', $secaoRuntime).Replace('@@PACOTES@@', $secaoPacotes).Replace('@@TEXTOS@@', $sb.ToString().TrimEnd("`n"))
$saidaTexto = $saidaTexto.TrimEnd("`n") + "`n"

if ($Verificar) {
    if (-not (Test-Path $Saida)) { Write-Host "FALTA: $Saida"; exit 1 }
    $atual = [System.IO.File]::ReadAllText($Saida, $utf8).Replace("`r`n", "`n")
    if ($atual -ne $saidaTexto) { Write-Host "DIFERE: $Saida nao corresponde ao que o gerador produz agora. Rode tools\gerar-avisos.ps1."; exit 1 }
    Write-Host "OK: $Saida esta em dia ($($chaves.Count) pacotes NuGet + 2 runtime packs, $($textos.Count) textos)."
    exit 0
}
[System.IO.File]::WriteAllText($Saida, $saidaTexto, $utf8)
Write-Host "Gravado $Saida : $($chaves.Count) pacotes NuGet + 2 runtime packs (versao $VersaoDoRuntime), $($textos.Count) textos de licenca, $($saidaTexto.Length) caracteres."
