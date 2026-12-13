$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '../..')
$stage = Join-Path (Get-Location) ('_zip_stage/' + [guid]::NewGuid().ToString('N'))
$folder = Join-Path $stage 'BiliDesk'
$zip = 'dist/BiliDesk-win-x64-Portable.zip'

dotnet publish src/BiliDesk/BiliDesk.csproj -c Release -r win-x64 --self-contained true -o $folder `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
if ($LASTEXITCODE) { throw "dotnet publish failed ($LASTEXITCODE)" }
Copy-Item -LiteralPath browser-extension -Destination $folder -Recurse
foreach ($name in @('BiliDesk.exe', 'Assets/Player/player.html', 'Assets/Player/player.js',
                     'Assets/Player/player.css', 'browser-extension/manifest.json')) {
    if (!(Test-Path -LiteralPath (Join-Path $folder $name))) { throw "Missing $name" }
}
New-Item -ItemType Directory -Path dist -Force | Out-Null
Compress-Archive -LiteralPath $folder -DestinationPath $zip -CompressionLevel Optimal -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$zip.sha256" -Value "$hash  BiliDesk-win-x64-Portable.zip`n" -Encoding ascii -NoNewline
Write-Output "$zip $hash"
