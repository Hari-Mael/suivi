param(
    [Parameter(Mandatory = $true)][ValidateSet('x64', 'x86')][string]$Arch,
    [Parameter(Mandatory = $true)][string]$OutDir
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$dotNetUrl = 'https://go.microsoft.com/fwlink/?LinkId=2085155'
$vcRedistUrl = "https://aka.ms/vs/16/release/vc_redist.${Arch}.exe"
$webView2Url = "https://github.com/westinyang/WebView2RuntimeArchive/releases/download/109.0.1518.78/Microsoft.WebView2.FixedVersionRuntime.109.0.1518.78.${Arch}.cab"

function Assert-MicrosoftSigned {
    param([string]$Path)
    $signature = Get-AuthenticodeSignature -FilePath $Path
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft') {
        throw "Signature Microsoft invalide pour $Path (statut : $($signature.Status))."
    }
}

function Assert-MinimumSize {
    param([string]$Path, [int64]$MinimumBytes)
    if ((Get-Item $Path).Length -lt $MinimumBytes) {
        throw "Fichier trop petit, téléchargement probablement incomplet : $Path"
    }
}

Write-Host 'Téléchargement de .NET Framework 4.8...'
$dotNetPath = Join-Path $OutDir 'dotnet48.exe'
Invoke-WebRequest -Uri $dotNetUrl -OutFile $dotNetPath
Assert-MinimumSize $dotNetPath 50MB
Assert-MicrosoftSigned $dotNetPath

Write-Host "Téléchargement de Visual C++ ($Arch)..."
$vcPath = Join-Path $OutDir "vc_redist.${Arch}.exe"
Invoke-WebRequest -Uri $vcRedistUrl -OutFile $vcPath
Assert-MinimumSize $vcPath 5MB
Assert-MicrosoftSigned $vcPath

Write-Host "Téléchargement de WebView2 Fixed Version 109 ($Arch)..."
$cab = Join-Path $env:RUNNER_TEMP "webview2-${Arch}.cab"
$extract = Join-Path $env:RUNNER_TEMP "webview2-${Arch}"
Invoke-WebRequest -Uri $webView2Url -OutFile $cab
Assert-MinimumSize $cab 100MB

New-Item -ItemType Directory -Force -Path $extract | Out-Null
expand.exe -F:* $cab $extract | Out-Null

$edge = Get-ChildItem -Path $extract -Recurse -Filter 'msedgewebview2.exe' | Select-Object -First 1
if (-not $edge) {
    throw 'msedgewebview2.exe introuvable dans le cab WebView2.'
}
Assert-MicrosoftSigned $edge.FullName

$runtimeTarget = Join-Path $OutDir 'WebView2Runtime'
Copy-Item -Path $edge.Directory.FullName -Destination $runtimeTarget -Recurse -Force
Write-Host "Dépendances $Arch prêtes dans $OutDir"
