# Run after build.ps1, before signing. No release credentials required.
$ErrorActionPreference = 'Stop'
$version = ([xml](Get-Content "$PSScriptRoot/src/PixelGrab.csproj" -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version' }
$name = 'PixelGrab-win-x64.zip'
$releases = 'https://github.com/mp678922/PixelGrab/releases'
foreach ($page in 'README.md','README.zh-TW.md','README.ja.md') {
    $text = Get-Content -LiteralPath "$PSScriptRoot/$page" -Raw
    if (!$text.Contains("]($releases/latest/download/$name)") -or !$text.Contains("]($releases)")) {
        throw "Missing stable download or release history in $page"
    }
}
$source = "$PSScriptRoot/publish/PixelGrab-$version-win-x64.zip"
$stable = "$PSScriptRoot/publish/$name"
Copy-Item -LiteralPath $source -Destination $stable -Force
if ((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $stable).Hash) {
    throw 'Stable download differs from the versioned package'
}
Write-Host "Verified $name and all three README links for $version"
