# Сборка приложения и установщика. Запуск: build.cmd
param([switch]$SkipInstaller)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Не найден .NET SDK. Установите .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0'
}
if (-not (dotnet --list-sdks | Where-Object { [int]($_.Split('.')[0]) -ge 10 })) {
    throw 'Нужен .NET SDK версии 10: https://dotnet.microsoft.com/download/dotnet/10.0'
}

Write-Host '== 1/3 Сборка приложения' -ForegroundColor Cyan
if (Test-Path 'dist\publish') { Remove-Item 'dist\publish' -Recurse -Force }
dotnet publish 'src\NotesApp.App\NotesApp.App.csproj' -c Release -r win-x64 --self-contained true -o 'dist\publish'
if ($LASTEXITCODE -ne 0) { throw 'Сборка не удалась. Сообщения об ошибках выше.' }
Write-Host "Готово: $PSScriptRoot\dist\publish\NotesApp.exe"

if ($SkipInstaller) { return }

Write-Host '== 2/3 Загрузка установщика WebView2' -ForegroundColor Cyan
$bootstrapper = 'installer\redist\MicrosoftEdgeWebview2Setup.exe'
if (-not (Test-Path $bootstrapper)) {
    try {
        New-Item -ItemType Directory -Force 'installer\redist' | Out-Null
        Invoke-WebRequest -Uri 'https://go.microsoft.com/fwlink/p/?LinkId=2124703' -OutFile $bootstrapper -UseBasicParsing
    }
    catch {
        Write-Warning "Не удалось скачать WebView2: $($_.Exception.Message). Установщик соберётся без него."
    }
}
if ((Test-Path $bootstrapper) -and ((Get-AuthenticodeSignature $bootstrapper).Status -ne 'Valid')) {
    Remove-Item $bootstrapper -Force
    throw 'У скачанного установщика WebView2 неверная подпись. Файл удалён.'
}

Write-Host '== 3/3 Сборка установщика' -ForegroundColor Cyan
$roots = @($env:ProgramFiles, ${env:ProgramFiles(x86)}, "$env:LOCALAPPDATA\Programs") | Where-Object { $_ }
$candidates = foreach ($version in 7, 6) {
    foreach ($root in $roots) { Join-Path $root "Inno Setup $version\ISCC.exe" }
}
$iscc = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { $iscc = (Get-Command iscc -ErrorAction SilentlyContinue).Source }
if (-not $iscc) { throw 'Не найден Inno Setup: https://jrsoftware.org/isdl.php' }

[xml]$props = Get-Content 'Directory.Build.props' -Encoding UTF8
$version = $props.Project.PropertyGroup.Version
& $iscc "/DAppVersion=$version" 'installer\NotesApp.iss'
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup вернул ошибку.' }

Write-Host "Установщик: $PSScriptRoot\dist\NotesApp-Setup-$version.exe" -ForegroundColor Green
