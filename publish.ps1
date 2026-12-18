# Builds a self-contained, single-file Windows x64 release of the overlay and zips it.
# Usage:  ./publish.ps1            (version defaults to 'dev', exe name defaults to random 8-char string)
#         ./publish.ps1 v0.1.0
#         ./publish.ps1 -Version v0.1.0 -ExeName POE2Radar.Overlay
param(
    [string]$Version = "dev",
    [string]$ExeName = ""
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($ExeName)) {
    $letters = 'abcdefghijklmnopqrstuvwxyz'
    $chars = 'abcdefghijklmnopqrstuvwxyz0123456789'
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] 8
    $rng.GetBytes($bytes)
    $rng.Dispose()
    $ExeName = $letters[$bytes[0] % $letters.Length] +
        (-join (1..7 | ForEach-Object { $chars[$bytes[$_] % $chars.Length] }))
}

dotnet publish "$root/src/POE2Radar.Overlay/POE2Radar.Overlay.csproj" `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none -p:DebugSymbols=false `
    -p:Deterministic=true -p:ContinuousIntegrationBuild=true `
    -o "$root/publish"

# Belt-and-suspenders: never ship .pdb (they embed the build path / dev username).
Remove-Item "$root/publish/*.pdb" -Force -ErrorAction SilentlyContinue

$exeFile = "$ExeName.exe"
$exePath = Join-Path "$root/publish" $exeFile
if ($exeFile -ne 'POE2Radar.Overlay.exe') {
    Remove-Item $exePath -Force -ErrorAction SilentlyContinue
    Move-Item (Join-Path "$root/publish" 'POE2Radar.Overlay.exe') $exePath -Force
}

Copy-Item "$root/README.md", "$root/LICENSE" "$root/publish/" -Force
$zip = "$root/POE2Radar-$Version-win-x64.zip"
$releaseFiles = @($exeFile, 'README.md', 'LICENSE') | ForEach-Object { Join-Path "$root/publish" $_ }
Compress-Archive -LiteralPath $releaseFiles -DestinationPath $zip -Force
Write-Host "Built: $exePath"
Write-Host "Zipped: $zip"
