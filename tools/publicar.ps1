# Publica o ALEXANDRIA para win-x64, autocontido, em pasta (E7-4; ARCHITECTURE 7e). Compativel com Windows PowerShell 5.1.
#
#   .\tools\publicar.ps1                      -> artefatos\publicacao\Alexandria-<versao>-<data-hora>\
#   .\tools\publicar.ps1 -Saida <pasta nova>  -> pasta de saida a escolher (nao pode existir ou tem de estar vazia)
#
# Regras:
#  - Versao: unica fonte e <Version> em Directory.Build.props (hoje provisoria; a de entrega e do G7).
#  - Nunca publica por cima de uma pasta existente com arquivos e NAO roda se Alexandria.exe/Alexandria.Extractor.exe
#    estiver em execucao (o app do gestor nao e tocado).
#  - Compila em artefatos\obj-publicacao (--artifacts-path): nao mexe nos bin\ e obj\ do dia a dia.
#  - Sem arquivo unico, sem trimming. ReadyToRun fica DESLIGADO por padrao (-ReadyToRun liga; exige baixar o pacote
#    crossgen do NuGet e nao foi medido: ver relatorio do E7-4).
#  - Os simbolos (.pdb) nao vao no pacote (-ManterSimbolos mantem).
#  - Termina rodando tools\verificar-publicacao.ps1; sai com 1 se a verificacao falhar.
param(
    [string]$Saida,
    [switch]$ReadyToRun,
    [switch]$ManterSimbolos
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$utf8 = New-Object System.Text.UTF8Encoding($false)

# 1. Nao tocar no app do gestor.
$emUso = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -in @('Alexandria', 'Alexandria.Extractor') })
if ($emUso.Count -gt 0) {
    Write-Host ('ABORTADO: ha processo do ALEXANDRIA em execucao (' + (($emUso | ForEach-Object { "$($_.ProcessName) pid $($_.Id)" }) -join ', ') + '). Feche-o (o script nao encerra nada) e rode de novo.')
    exit 2
}

# 2. Versao (fonte unica).
$props = [xml][System.IO.File]::ReadAllText((Join-Path $raiz 'Directory.Build.props'), $utf8)
$versao = [string]($props.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
if (-not $versao) { throw 'Directory.Build.props sem <Version>.' }

# 3. Pasta de saida: sempre nova.
if (-not $Saida) { $Saida = Join-Path $raiz ('artefatos\publicacao\Alexandria-{0}-{1}' -f $versao, (Get-Date -Format 'yyyyMMdd-HHmmss')) }
if (-not [System.IO.Path]::IsPathRooted($Saida)) { $Saida = Join-Path (Get-Location).Path $Saida }
if ((Test-Path $Saida) -and (@(Get-ChildItem -Path $Saida -Force).Count -gt 0)) { throw "A pasta de saida ja existe e nao esta vazia: $Saida (escolha outra; o script nao sobrescreve)." }
New-Item -ItemType Directory -Force -Path $Saida | Out-Null
$obj = Join-Path $raiz 'artefatos\obj-publicacao'

# 4. Os avisos de terceiros precisam estar em dia antes de publicar.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'gerar-avisos.ps1') -Verificar
if ($LASTEXITCODE -ne 0) { throw 'THIRD-PARTY-NOTICES.txt desatualizado: rode tools\gerar-avisos.ps1 e revise.' }

$comuns = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '--artifacts-path', $obj,
    '-p:PublishSingleFile=false', '-p:PublishTrimmed=false')
if ($ReadyToRun) { $comuns += '-p:PublishReadyToRun=true' } else { $comuns += '-p:PublishReadyToRun=false' }
if (-not $ManterSimbolos) { $comuns += @('-p:DebugType=None', '-p:DebugSymbols=false') }

# 5. Extractor autocontido em extractor\ (processo separado; PDFium nativo vem do bblanchon.PDFium.Win32 fixado).
Write-Host "== Publicando Alexandria.Extractor (autocontido) -> $Saida\extractor"
& dotnet publish (Join-Path $raiz 'src\Alexandria.Extractor\Alexandria.Extractor.csproj') @comuns '-o' (Join-Path $Saida 'extractor')
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish do Extractor falhou.' }

# 6. App. ExtratorPublicadoPorFora evita copiar o Extractor dependente do runtime instalado.
Write-Host "== Publicando Alexandria (autocontido) -> $Saida"
& dotnet publish (Join-Path $raiz 'src\Alexandria.Desktop\Alexandria.Desktop.csproj') @comuns '-o' $Saida '-p:ExtratorPublicadoPorFora=true'
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish do Alexandria falhou.' }

# 7. Poda: documentacao XML do SDK do WebView2 (nao e usada em execucao) e, se pedido, nada mais.
Get-ChildItem -Path $Saida -File -Filter 'Microsoft.Web.WebView2.*.xml' | Remove-Item -Force
if (-not $ManterSimbolos) { Get-ChildItem -Path $Saida -Recurse -File -Filter '*.pdb' | Remove-Item -Force }

# 8. Avisos de terceiros na publicacao (e, depois, na instalacao).
Copy-Item -Path (Join-Path $raiz 'THIRD-PARTY-NOTICES.txt') -Destination (Join-Path $Saida 'THIRD-PARTY-NOTICES.txt')
[System.IO.File]::WriteAllText((Join-Path $Saida 'VERSAO.txt'), "$versao`n", $utf8)

# 9. Verificacao automatica.
Write-Host '== Verificando a publicacao'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'verificar-publicacao.ps1') -Pasta $Saida
$codigo = $LASTEXITCODE
Write-Host "Saida: $Saida (versao $versao)"
exit $codigo
