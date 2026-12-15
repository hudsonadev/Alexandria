# Regrava src\Alexandria.Desktop\Viewer\Web\pdfjs\MANIFESTO.sha256 com o SHA-256 de cada arquivo vendorizado do pdfjs-dist.
# Atualizar o PDF.js e uma acao deliberada (ARCHITECTURE 3.3 e 8.1): copie os arquivos do pacote fixado, rode este script
# e a regressao do viewer (categoria Viewer). O teste ViewerWebTests confere o manifesto contra os arquivos.
$pasta = (Resolve-Path (Join-Path $PSScriptRoot '..\src\Alexandria.Desktop\Viewer\Web\pdfjs')).Path
$saida = Join-Path $pasta 'MANIFESTO.sha256'
$entradas = Get-ChildItem -Path $pasta -Recurse -File |
    Where-Object { $_.Name -ne 'MANIFESTO.sha256' } |
    ForEach-Object {
        $relativo = $_.FullName.Substring($pasta.Length + 1).Replace([string][char]92, '/')
        "$((Get-FileHash -Algorithm SHA256 -Path $_.FullName).Hash.ToLowerInvariant())  $relativo"
    }
# Ordem ordinal pelo caminho (o que o teste espera), nao a da cultura do Windows.
$linhas = [string[]]$entradas
[System.Array]::Sort($linhas, [System.Comparison[string]] { param($a, $b) [string]::CompareOrdinal($a.Substring(66), $b.Substring(66)) })
[System.IO.File]::WriteAllText($saida, (($linhas -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Manifesto gravado com $($linhas.Count) arquivos."
