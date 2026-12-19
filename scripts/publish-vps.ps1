# Publica o frontend (e, opcionalmente, o APK Android) no VPS.
#
# Uso:
#   .\scripts\publish-vps.ps1                      -> só web (site + changelog)
#   .\scripts\publish-vps.ps1 -ApkPath <ficheiro>  -> web + APK em /app/ (atualização da app)
#
# O APK só é anunciado à app depois de publicado: o /app/version.json é escrito com a versão do build.

param(
  [string]$ApkPath,
  [string]$VpsHost = '192.168.40.100',
  [string]$ApiUrl = 'https://livingbank.livingtours.com'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$frontend = Join-Path $root 'frontend'
$dist = Join-Path $frontend 'dist'
$web = "\\$VpsHost\c$\LivingApps\LivingBank\web"

Push-Location $frontend
try {
  $env:VITE_API_URL = $ApiUrl
  cmd /c "npm run build 2>&1"  | Out-Host
  if ($LASTEXITCODE -ne 0) { throw 'Build do frontend falhou.' }
} finally {
  Pop-Location
}

$meta = Get-Content (Join-Path $dist 'version.json') -Raw | ConvertFrom-Json
Write-Host "Versão do build: $($meta.version)"

# Web: copia o dist por cima, sem apagar o web.config do IIS.
Get-ChildItem $dist -Recurse -File | ForEach-Object {
  $rel = $_.FullName.Substring($dist.Length)
  $target = Join-Path $web $rel
  New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
  Copy-Item $_.FullName $target -Force
}
Write-Host 'Web publicada.'

if ($ApkPath) {
  if (-not (Test-Path $ApkPath)) { throw "APK não encontrado: $ApkPath" }
  $appDir = Join-Path $web 'app'
  New-Item -ItemType Directory -Force -Path $appDir | Out-Null
  Copy-Item $ApkPath (Join-Path $appDir 'livingbank.apk') -Force
  # UTF-8 sem BOM: o axios não consegue ler JSON com BOM.
  $json = @{ version = $meta.version; builtAt = $meta.builtAt } | ConvertTo-Json
  [System.IO.File]::WriteAllText((Join-Path $appDir 'version.json'), $json, (New-Object System.Text.UTF8Encoding($false)))
  Write-Host "APK publicado em $ApiUrl/app/livingbank.apk (versão $($meta.version))."
}
