param([string]$Message = "", [string]$Version = "", [switch]$Auto)
# Envoie le plugin sur GitHub : vérification, envoi du code, puis publication (facultative).
Set-Location $PSScriptRoot
$ErrorActionPreference = "Continue"

Write-Host ""
Write-Host "1/4  Vérification de la compilation..." -ForegroundColor Cyan
dotnet build -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) {
    Write-Host "La compilation a échoué : rien n'est envoyé. Corrige l'erreur ci-dessus (ou envoie-la à Claude)." -ForegroundColor Red
    Read-Host "Appuie sur Entrée pour fermer"
    exit 1
}

Write-Host ""
Write-Host "2/4  Récupération des changements du robot GitHub..." -ForegroundColor Cyan
git pull --no-edit

Write-Host ""
$message = $Message
if (-not $Auto) { $message = Read-Host "Description du changement (Entrée = 'Mise à jour')" }
if ([string]::IsNullOrWhiteSpace($message)) { $message = "Mise à jour" }

Write-Host ""
Write-Host "3/4  Envoi du code..." -ForegroundColor Cyan
git add .
git commit -m $message
git push
if ($LASTEXITCODE -ne 0) {
    Write-Host "L'envoi a échoué. Envoie la capture à Claude." -ForegroundColor Red
    Read-Host "Appuie sur Entrée pour fermer"
    exit 1
}

Write-Host ""
$last = git describe --tags --abbrev=0 2>$null
if ($last) { Write-Host "Dernière version publiée : $last" -ForegroundColor Yellow }
$version = $Version
if (-not $Auto) { $version = Read-Host "4/4  Nouvelle version à publier (ex : 0.18.0). Entrée = ne pas publier" }
if (-not [string]::IsNullOrWhiteSpace($version)) {
    $version = $version.TrimStart("v")
    git tag "v$version"
    git push origin "v$version"
    if ($LASTEXITCODE -eq 0) {
        Write-Host "Version v$version envoyée : GitHub la compile (3 à 5 minutes, onglet Actions)." -ForegroundColor Green
    } else {
        Write-Host "La publication a échoué (numéro déjà utilisé ?)." -ForegroundColor Red
    }
} else {
    Write-Host "Code envoyé, pas de nouvelle version publiée." -ForegroundColor Green
}

Write-Host ""
if (-not $Auto) { Read-Host "Terminé. Appuie sur Entrée pour fermer" } else { Write-Host "Terminé. Tu peux fermer cette fenêtre." -ForegroundColor Green }
