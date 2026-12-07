param(
    [Parameter(Mandatory = $true)][ValidateSet('x64', 'x86')][string]$Arch,
    [Parameter(Mandatory = $true)][string]$OutDir
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$dotNetUrl = 'https://download.visualstudio.microsoft.com/download/pr/7afca223-55d2-470a-8edc-6a1739ae3252/abd170b4b0ec15ad0222a809b761a036/ndp48-x86-x64-allos-enu.exe'
$dotNetExpectedBytes = 72721568
$dotNetExpectedMd5 = '4e7a8586d06ce1f8cebac0d4bc379e16'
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

Write-Host 'Téléchargement de .NET Framework 4.8 (hors ligne)...'
$dotNetPath = Join-Path $OutDir 'dotnet48.exe'
Invoke-WebRequest -Uri $dotNetUrl -OutFile $dotNetPath
if ((Get-Item $dotNetPath).Length -ne $dotNetExpectedBytes) {
    throw "Taille inattendue pour .NET 4.8 : $((Get-Item $dotNetPath).Length) octets."
}
$actualMd5 = (Get-FileHash -Path $dotNetPath -Algorithm MD5).Hash.ToLower()
if ($actualMd5 -ne $dotNetExpectedMd5) {
    throw "Empreinte MD5 inattendue pour .NET 4.8 : $actualMd5"
}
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
