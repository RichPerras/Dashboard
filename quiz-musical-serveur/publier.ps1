# Publie l'app dans .\publish, prête à copier dans le dossier du site IIS.
# Usage, depuis ce dossier :  .\publier.ps1
$ErrorActionPreference = "Stop"
dotnet publish -c Release -o publish
Write-Host ""
Write-Host "Publié dans .\publish — copie ce contenu dans le dossier physique du site IIS, puis recycle le pool d'applications."
