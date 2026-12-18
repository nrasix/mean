#requires -Version 5.1
<#
.SYNOPSIS
    Устанавливает mean из последнего GitHub Release.

.DESCRIPTION
    Скачивает портативную сборку для Windows, проверяет SHA-256 по данным GitHub
    и распаковывает приложение в профиль пользователя. Права администратора
    не требуются.

.EXAMPLE
    irm https://raw.githubusercontent.com/nrasix/mean/master/install.ps1 | iex

.EXAMPLE
    .\install.ps1 -Version v1.2.0

.NOTES
    Скрипт не требует API-токена. Публичный GitHub API имеет лимит запросов,
    поэтому при массовой установке лучше скачать архив напрямую со страницы Releases.
#>
[CmdletBinding()]
param(
    [string]$Repo = "nrasix/mean",
    [string]$Version = "latest"
)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"

function Write-Step {
    param([string]$Message)
    Write-Host "==> $Message" -ForegroundColor Cyan
}

$apiUrl = if ($Version -eq "latest") {
    "https://api.github.com/repos/$Repo/releases/latest"
} else {
    $tag = if ($Version.StartsWith("v")) { $Version } else { "v$Version" }
    "https://api.github.com/repos/$Repo/releases/tags/$tag"
}

Write-Step "Получаю информацию о релизе ($Version)"

try {
    $release = Invoke-RestMethod -Uri $apiUrl -Headers @{
        "User-Agent" = "mean-installer"
        "Accept"     = "application/vnd.github+json"
    }
} catch {
    throw "Не удалось получить релиз из $apiUrl. Проверьте интернет и имя репозитория. $($_.Exception.Message)"
}

$asset = $release.assets |
    Where-Object { $_.name -match "windows-x64-portable\.zip$" } |
    Select-Object -First 1

if (-not $asset) {
    throw "В релизе $($release.tag_name) не найден архив *-windows-x64-portable.zip."
}

$archivePath = Join-Path $env:TEMP $asset.name

Write-Step "Скачиваю $($asset.name) ($([math]::Round($asset.size / 1MB, 2)) МБ)"
Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $archivePath -UseBasicParsing

if ($asset.digest -and $asset.digest -match "^sha256:(?<hash>[0-9a-fA-F]{64})$") {
    Write-Step "Проверяю SHA-256"
    $expected = $Matches["hash"].ToUpperInvariant()
    $actual = (Get-FileHash -Path $archivePath -Algorithm SHA256).Hash.ToUpperInvariant()

    if ($actual -ne $expected) {
        Remove-Item -Path $archivePath -Force -ErrorAction SilentlyContinue
        throw "SHA-256 не совпадает. Ожидалось $expected, получено $actual. Установка отменена."
    }
} else {
    Write-Warning "GitHub не вернул digest для файла — пропускаю проверку SHA-256."
}

$installDir = Join-Path $env:LOCALAPPDATA "Programs\mean"
$stagingDir = Join-Path $env:TEMP ("mean-install-" + [guid]::NewGuid().ToString("N"))

Write-Step "Распаковываю в $installDir"
try {
    Expand-Archive -Path $archivePath -DestinationPath $stagingDir -Force
    New-Item -ItemType Directory -Force -Path $installDir | Out-Null
    Copy-Item -Path (Join-Path $stagingDir "*") -Destination $installDir -Recurse -Force
} finally {
    Remove-Item -Path $stagingDir -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -Path $archivePath -Force -ErrorAction SilentlyContinue
}

$exePath = Join-Path $installDir "mean.exe"
if (-not (Test-Path $exePath)) {
    throw "После распаковки не найден $exePath."
}

Write-Host ""
Write-Host "Готово. mean установлен: $exePath" -ForegroundColor Green
Write-Host "Запустите mean.exe или нажмите Shift+Alt+T."
