# Monta src\Alexandria.Desktop\Alexandria.ico a partir dos PNG do farol (design\alexandria\icone\final\png). G6.
# Compativel com Windows PowerShell 5.1; usa so System.Drawing (nenhuma ferramenta nem pacote externo).
#
#   .\tools\gerar-icone.ps1                      -> escreve src\Alexandria.Desktop\Alexandria.ico (sobrescreve; o .ico e versionado)
#   .\tools\gerar-icone.ps1 -Saida <arquivo.ico> -> escreve em outro lugar (os testes usam isto)
#
# Formato do .ico (8 imagens, na ordem 16, 20, 24, 32, 40, 48, 64, 256):
#  - 256: o PNG original embutido sem recodificar (padrao do Windows para 256 px; um DIB de 256 pesaria ~260 KB a mais).
#  - demais: DIB (BITMAPINFOHEADER + pixels BGRA 32 bpp de baixo para cima + mascara AND de 1 bpp). Escolhido em vez de PNG
#    porque e o formato que todo leitor de .ico aceita (recurso Win32, Explorer, Inno Setup, ferramentas antigas), custa poucos
#    KB e preserva o alfa. Nenhum tamanho e redimensionado: cada imagem vem do PNG do tamanho exato.
#  - Saida deterministica (sem data nem metadados): rodar duas vezes gera os mesmos bytes.
# Falha (exit 1) com mensagem clara se faltar um PNG, se as dimensoes nao forem as esperadas ou se nao for RGBA 8 bits.
param(
    [string]$Saida
)
$ErrorActionPreference = 'Stop'
$raiz = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$pastaPng = Join-Path $raiz 'design\alexandria\icone\final\png'
if (-not $Saida) { $Saida = Join-Path $raiz 'src\Alexandria.Desktop\Alexandria.ico' }
if (-not [System.IO.Path]::IsPathRooted($Saida)) { $Saida = Join-Path (Get-Location).Path $Saida }
$tamanhos = @(16, 20, 24, 32, 40, 48, 64, 256)

function Stop-Icone([string]$mensagem) {
    Write-Host "ERRO: $mensagem"
    exit 1
}

Add-Type -AssemblyName System.Drawing

# 1. Le e valida cada PNG antes de escrever qualquer coisa.
$imagens = @()
foreach ($t in $tamanhos) {
    $arquivo = Join-Path $pastaPng "alexandria-icone-$t.png"
    if (-not (Test-Path -LiteralPath $arquivo -PathType Leaf)) { Stop-Icone "falta o PNG de ${t}px: $arquivo" }
    $bytes = [System.IO.File]::ReadAllBytes($arquivo)
    # Cabecalho PNG (8 bytes) + IHDR: largura [16..19], altura [20..23] (big endian), profundidade [24], tipo de cor [25].
    $assinatura = @(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
    if ($bytes.Length -lt 33) { Stop-Icone "$arquivo nao e um PNG valido (curto demais)." }
    for ($i = 0; $i -lt 8; $i++) { if ($bytes[$i] -ne $assinatura[$i]) { Stop-Icone "$arquivo nao e um PNG valido (assinatura)." } }
    $largura = ([int]$bytes[16] -shl 24) -bor ([int]$bytes[17] -shl 16) -bor ([int]$bytes[18] -shl 8) -bor [int]$bytes[19]
    $altura = ([int]$bytes[20] -shl 24) -bor ([int]$bytes[21] -shl 16) -bor ([int]$bytes[22] -shl 8) -bor [int]$bytes[23]
    if ($largura -ne $t -or $altura -ne $t) { Stop-Icone "$arquivo tem ${largura}x${altura}; o esperado e ${t}x${t} (o script nao redimensiona)." }
    if ($bytes[24] -ne 8 -or $bytes[25] -ne 6) { Stop-Icone "$arquivo nao e RGBA de 8 bits por canal (32 bpp): profundidade $($bytes[24]), tipo de cor $($bytes[25])." }

    $bmp = New-Object System.Drawing.Bitmap($arquivo)
    try {
        if ($bmp.Width -ne $t -or $bmp.Height -ne $t) { Stop-Icone "${arquivo}: o System.Drawing leu $($bmp.Width)x$($bmp.Height)." }
        if (-not [System.Drawing.Image]::IsAlphaPixelFormat($bmp.PixelFormat)) { Stop-Icone "${arquivo} nao tem canal alfa ($($bmp.PixelFormat))." }
        $pixels = New-Object byte[] ($t * $t * 4)
        $area = New-Object System.Drawing.Rectangle(0, 0, $t, $t)
        $dados = $bmp.LockBits($area, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            # Stride positivo: linhas de cima para baixo, BGRA. Copia linha a linha (stride pode ter folga).
            for ($y = 0; $y -lt $t; $y++) {
                [System.Runtime.InteropServices.Marshal]::Copy([IntPtr]($dados.Scan0.ToInt64() + [int64]$y * $dados.Stride), $pixels, $y * $t * 4, $t * 4)
            }
        } finally { $bmp.UnlockBits($dados) }
    } finally { $bmp.Dispose() }
    $imagens += [pscustomobject]@{ Tamanho = $t; Png = $bytes; Pixels = $pixels }
}

# 2. Monta o conteudo de cada entrada.
function New-Dib([int]$t, [byte[]]$pixels) {
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter($ms)
    # BITMAPINFOHEADER: altura dobrada (XOR + AND), 1 plano, 32 bpp, sem compressao.
    $w.Write([int]40); $w.Write([int]$t); $w.Write([int]($t * 2)); $w.Write([int16]1); $w.Write([int16]32)
    $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0); $w.Write([int]0)
    # Pixels de baixo para cima.
    for ($y = $t - 1; $y -ge 0; $y--) { $w.Write($pixels, $y * $t * 4, $t * 4) }
    # Mascara AND (1 = transparente): linhas de baixo para cima, alinhadas a 4 bytes; transparente onde alfa = 0.
    $bytesPorLinha = [int]([math]::Ceiling($t / 32.0) * 4)
    for ($y = $t - 1; $y -ge 0; $y--) {
        $linha = New-Object byte[] $bytesPorLinha
        for ($x = 0; $x -lt $t; $x++) {
            if ($pixels[($y * $t + $x) * 4 + 3] -eq 0) { $linha[[int][math]::Floor($x / 8)] = $linha[[int][math]::Floor($x / 8)] -bor (0x80 -shr ($x % 8)) }
        }
        $w.Write($linha)
    }
    $w.Flush()
    return , $ms.ToArray()
}

$blocos = @()
foreach ($img in $imagens) {
    if ($img.Tamanho -eq 256) { $blocos += , $img.Png } else { $blocos += , (New-Dib $img.Tamanho $img.Pixels) }
}

# 3. Escreve: ICONDIR + entradas + dados.
$saidaMs = New-Object System.IO.MemoryStream
$ws = New-Object System.IO.BinaryWriter($saidaMs)
$ws.Write([int16]0); $ws.Write([int16]1); $ws.Write([int16]$imagens.Count)
$deslocamento = 6 + 16 * $imagens.Count
for ($i = 0; $i -lt $imagens.Count; $i++) {
    $t = $imagens[$i].Tamanho
    $ws.Write([byte]($(if ($t -ge 256) { 0 } else { $t })))   # largura (0 = 256)
    $ws.Write([byte]($(if ($t -ge 256) { 0 } else { $t })))   # altura
    $ws.Write([byte]0); $ws.Write([byte]0)                     # paleta, reservado
    $ws.Write([int16]1); $ws.Write([int16]32)                  # planos, bits por pixel
    $ws.Write([int]$blocos[$i].Length); $ws.Write([int]$deslocamento)
    $deslocamento += $blocos[$i].Length
}
foreach ($b in $blocos) { $ws.Write([byte[]]$b) }
$ws.Flush()

$pastaSaida = Split-Path -Parent $Saida
if (-not (Test-Path -LiteralPath $pastaSaida)) { New-Item -ItemType Directory -Force -Path $pastaSaida | Out-Null }
[System.IO.File]::WriteAllBytes($Saida, $saidaMs.ToArray())
Write-Host ('Icone gerado: {0} ({1:N0} bytes, {2} imagens: {3})' -f $Saida, $saidaMs.Length, $imagens.Count, (($tamanhos) -join ', '))
exit 0
