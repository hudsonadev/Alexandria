# Gera o instalador do ALEXANDRIA (Inno Setup 6.x) a partir de uma pasta publicada (E7-4 parte B; ARCHITECTURE 7e).
# Compativel com Windows PowerShell 5.1. NAO baixa nada, NAO instala nada, NAO assina o Setup.
#
#   .\tools\gerar-instalador.ps1 -Pasta artefatos\publicacao\Alexandria-0.1.0-<data-hora>
#   .\tools\gerar-instalador.ps1 -Pasta <pasta publicada> -Saida <pasta de saida>   (padrao: artefatos\instalador)
#
# Regras:
#  - Precisa do ISCC.exe (compilador do Inno Setup 6). Procura, nesta ordem: variavel de ambiente ALEXANDRIA_ISCC e
#    as pastas padrao de instalacao por usuario e por maquina. Se nao achar, aborta explicando como instalar.
#  - Exige pasta publicada valida: roda tools\verificar-publicacao.ps1 nela e aborta se falhar.
#  - A versao vem do VERSAO.txt da pasta publicada e tem de coincidir com <Version> em Directory.Build.props.
#  - Gera <saida>\Alexandria-<versao>-Setup.exe e <...>.sha256. NUNCA sobrescreve: se algum dos dois ja existir, aborta.
#  - Nao roda se Alexandria.exe/Alexandria.Extractor.exe estiver em execucao (nao encerra nada). A lista de nomes de processo
#    checados e o padrao 'Alexandria;Alexandria.Extractor'; so os TESTES automaticos a trocam, pela variavel de ambiente
#    ALEXANDRIA_PROCESSOS_A_CHECAR (nomes separados por ';', sem .exe). A checagem nunca e desligada: sem a variavel vale o padrao.
#  - Codigos de saida: 0 ok; 2 app em execucao; 3 ISCC nao encontrado; 4 pasta publicada inexistente; 5 verificacao da
#    publicacao falhou; 6 versao inconsistente; 7 saida ja existe; 8 ISCC falhou ou nao gerou o Setup.
#  - -PularVerificacaoSoParaTestes existe apenas para os testes automaticos (que usam um ISCC falso); nunca use na entrega.
param(
    [Parameter(Mandatory = $true)][string]$Pasta,
    [string]$Saida,
    [switch]$PularVerificacaoSoParaTestes
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$utf8 = New-Object System.Text.UTF8Encoding($false)

# 1. Nao tocar no app do gestor.
$nomesChecados = @('Alexandria', 'Alexandria.Extractor')
if ($env:ALEXANDRIA_PROCESSOS_A_CHECAR) { $nomesChecados = @($env:ALEXANDRIA_PROCESSOS_A_CHECAR.Split(';') | Where-Object { $_.Trim() } | ForEach-Object { $_.Trim() }) }
$emUso = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -in $nomesChecados })
if ($emUso.Count -gt 0) {
    Write-Host ('ABORTADO: ha processo do ALEXANDRIA em execucao (' + (($emUso | ForEach-Object { "$($_.ProcessName) pid $($_.Id)" }) -join ', ') + '). Feche-o (o script nao encerra nada) e rode de novo.')
    exit 2
}

# 2. Localiza o ISCC.exe.
$iscc = $null
if ($env:ALEXANDRIA_ISCC) {
    if (-not (Test-Path -LiteralPath $env:ALEXANDRIA_ISCC -PathType Leaf)) {
        Write-Host ('ABORTADO: a variavel de ambiente ALEXANDRIA_ISCC aponta para um arquivo que nao existe: ' + $env:ALEXANDRIA_ISCC)
        exit 3
    }
    $iscc = $env:ALEXANDRIA_ISCC
} else {
    $candidatos = @()
    if ($env:LOCALAPPDATA) { $candidatos += (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe') }
    if (${env:ProgramFiles(x86)}) { $candidatos += (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe') }
    if ($env:ProgramFiles) { $candidatos += (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe') }
    $iscc = $candidatos | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (-not $iscc) {
    Write-Host 'ABORTADO: o compilador do Inno Setup 6 (ISCC.exe) nao foi encontrado.'
    Write-Host '  Como resolver: instale o Inno Setup 6 a partir do site oficial https://jrsoftware.org (pagina "Inno Setup", download do'
    Write-Host '  instalador "innosetup-6.x.x.exe"). Este script nao baixa nem instala nada. Instalacao padrao ("somente para mim") ou para'
    Write-Host '  todos os usuarios servem: os dois caminhos sao procurados. Se instalou em outro lugar, defina a variavel de ambiente'
    Write-Host '  ALEXANDRIA_ISCC com o caminho completo do ISCC.exe e rode de novo.'
    exit 3
}
Write-Host "ISCC: $iscc"

# 3. Pasta publicada valida.
if (-not (Test-Path -LiteralPath $Pasta -PathType Container)) {
    Write-Host "ABORTADO: a pasta publicada nao existe: $Pasta (gere-a com tools\publicar.ps1)."
    exit 4
}
$pasta = (Resolve-Path -LiteralPath $Pasta).Path.TrimEnd('\')
if ($PularVerificacaoSoParaTestes) {
    Write-Host 'AVISO: verificacao da publicacao PULADA (so para testes automaticos).'
} else {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'verificar-publicacao.ps1') -Pasta $pasta
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'ABORTADO: a pasta publicada nao passou na verificacao (tools\verificar-publicacao.ps1). Gere-a de novo com tools\publicar.ps1.'
        exit 5
    }
}

# 4. Versao: VERSAO.txt da pasta publicada, coerente com Directory.Build.props (fonte unica).
$arquivoDaVersao = Join-Path $pasta 'VERSAO.txt'
if (-not (Test-Path -LiteralPath $arquivoDaVersao)) { Write-Host 'ABORTADO: a pasta publicada nao tem VERSAO.txt.'; exit 6 }
$versao = [System.IO.File]::ReadAllText($arquivoDaVersao, $utf8).Trim()
if ($versao -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { Write-Host "ABORTADO: versao invalida em VERSAO.txt: '$versao'."; exit 6 }
$props = [xml][System.IO.File]::ReadAllText((Join-Path $raiz 'Directory.Build.props'), $utf8)
$versaoDoProjeto = [string]($props.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if ($versao -ne $versaoDoProjeto) {
    Write-Host "ABORTADO: a publicacao e da versao $versao, mas Directory.Build.props diz $versaoDoProjeto. Publique de novo com tools\publicar.ps1."
    exit 6
}

# 5. Saida: nunca sobrescreve.
if (-not $Saida) { $Saida = Join-Path $raiz 'artefatos\instalador' }
if (-not [System.IO.Path]::IsPathRooted($Saida)) { $Saida = Join-Path (Get-Location).Path $Saida }
$Saida = $Saida.TrimEnd('\')
$nomeBase = "Alexandria-$versao-Setup"
$setup = Join-Path $Saida ($nomeBase + '.exe')
$arquivoHash = $setup + '.sha256'
foreach ($existente in @($setup, $arquivoHash)) {
    if (Test-Path -LiteralPath $existente) { Write-Host "ABORTADO: ja existe $existente (o script nao sobrescreve; apague-o ou escolha outra -Saida)."; exit 7 }
}
New-Item -ItemType Directory -Force -Path $Saida | Out-Null

# 6. Compila. Versao e pasta vao por /D; o .iss nao tem nenhum valor fixo.
$roteiro = Join-Path $raiz 'instalador\Alexandria.iss'
Write-Host "== Compilando $roteiro (versao $versao)"
& $iscc "/DVersao=$versao" "/DPastaPublicada=$pasta" "/O$Saida" "/F$nomeBase" $roteiro
if ($LASTEXITCODE -ne 0) { Write-Host "ABORTADO: o ISCC terminou com codigo $LASTEXITCODE."; exit 8 }
if (-not (Test-Path -LiteralPath $setup)) { Write-Host "ABORTADO: o ISCC terminou sem erro mas $setup nao existe."; exit 8 }

# 7. SHA-256 (mesmo formato do MANIFESTO.sha256: hash minusculo, dois espacos, nome).
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $setup).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText($arquivoHash, "$hash  $nomeBase.exe`n", $utf8)
$tamanho = (Get-Item -LiteralPath $setup).Length
Write-Host ('Setup: {0} ({1:N1} MB)' -f $setup, ($tamanho / 1MB))
Write-Host "SHA-256: $hash"
Write-Host "Arquivo de hash: $arquivoHash"
Write-Host 'O Setup NAO e assinado: o SmartScreen avisara na primeira execucao (esperado; ARCHITECTURE 7e item 6).'
exit 0
