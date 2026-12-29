param([switch]$CI, [switch]$Offline, [switch]$VerifyFocus, [string]$Previous)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
$env:DOTNET_NOLOGO='1'
$env:DOTNET_CLI_HOME="$PSScriptRoot\.tools\cli"
$env:NUGET_PACKAGES="$PSScriptRoot\.tools\packages"
$dotnet = if (Test-Path .tools\net10\dotnet.exe) { (Resolve-Path .tools\net10\dotnet.exe).Path } else { (Get-Command dotnet.exe).Source }
$runtime = Split-Path $dotnet
$version = & $dotnet --version
if ($version -notlike '10.*') {throw "需要 .NET 10 SDK，目前是 $version"}
$env:DOTNET_ROOT = $runtime
$env:DOTNET_ROOT_X64 = $runtime
$release = ([xml](Get-Content src\PixelGrab.csproj -Raw)).Project.PropertyGroup.Version
$name = "PixelGrab-$release-win-x64"
$buildArgs = @('build','tests\PixelGrab.Checks.csproj','-c','Release','-p:UseSharedCompilation=false','-v:q')
if ($Offline) {
    [IO.Directory]::CreateDirectory($env:NUGET_PACKAGES) | Out-Null
    $buildArgs += "-p:RestoreSources=$env:NUGET_PACKAGES"
}
& $dotnet @buildArgs
if ($LASTEXITCODE) { throw "Build failed" }
$checks = @('--ui','--ocr','--media')
if ($CI) { $checks = @('--media') } # Hosted runners lack a user desktop and OCR language packs.
if ($VerifyFocus) { $checks += '--focus' }
& .\tests\bin\Release\net48\PixelGrab.Checks.exe @checks
if ($LASTEXITCODE) { throw "Checks failed" }

function Test-PixelGrabPackage([string]$Folder) {
    $proc = Start-Process -FilePath "$Folder\PixelGrab.exe" -WorkingDirectory $Folder -ArgumentList '--verify','--verify-layout' -WindowStyle Hidden -Wait -PassThru
    if ($proc.ExitCode -ne 0) { throw "Package failed verification $($proc.ExitCode)" }
}
$work = "$PSScriptRoot\artifacts\$([guid]::NewGuid().ToString('N'))"
$stage = "$work\$name"
$dest = "$PSScriptRoot\publish\$name"
[IO.Directory]::CreateDirectory($stage) | Out-Null
[IO.Directory]::CreateDirectory("$PSScriptRoot\publish") | Out-Null
$libs = ([xml](Get-Content Directory.Build.props -Raw)).Project.ItemGroup.Reference | Where-Object { $_.Private -eq 'true' }
$resources = "$stage\Resources"
foreach ($dir in 'Runtime','Documentation','Licenses') { [IO.Directory]::CreateDirectory("$resources\$dir") | Out-Null }
Copy-Item -LiteralPath src\bin\Release\net48\PixelGrab.exe -Destination $stage
[xml]$config = Get-Content -LiteralPath src\bin\Release\net48\PixelGrab.exe.config -Raw
$binding = $config.configuration.runtime.assemblyBinding
$probe = $config.CreateElement('probing','urn:schemas-microsoft-com:asm.v1')
$probe.SetAttribute('privatePath','Resources\Runtime')
[void]$binding.AppendChild($probe)
$config.Save("$stage\PixelGrab.exe.config")
foreach ($ref in $libs.Include.Split(';')) {
    Copy-Item -LiteralPath "src\bin\Release\net48\$([IO.Path]::GetFileName($ref))" -Destination "$resources\Runtime"
}
# Keep one documentation file so existing updaters can verify the package.
$guides = foreach ($file in 'GUIDE.md','GUIDE.ja.md','GUIDE.zh-TW.md') {
    $guide = Get-Content -LiteralPath $file -Raw -Encoding utf8
    # Help opens in Notepad. Keep the navigation readable without a Markdown renderer.
    $guide = $guide -replace '(?m)^\[English\].*$', 'https://github.com/mp678922/PixelGrab'
    $guide = $guide -replace '(?m)^(?:<a id=.*|</?details>|\|[-|]+\|)\r?\n', ''
    $guide = $guide -replace '<summary>(.*?)</summary>', '### $1'
    $guide = $guide -replace '\[([^\]]+)\]\(https://github.com/mp678922/PixelGrab/releases/latest\)', '$1 (https://github.com/mp678922/PixelGrab/releases/latest)'
    $guide = $guide -replace '\[([^\]]+)\]\(#[^)]+\)', '$1'
    $guide -replace '\*\*|`', ''
}
@('English  /  日本語  /  繁體中文', '') + $guides |
    Set-Content -LiteralPath "$resources\Documentation\README.md" -Encoding utf8
Copy-Item -LiteralPath NOTICE.txt,"$runtime\LICENSE.txt","$runtime\ThirdPartyNotices.txt" -Destination "$resources\Licenses"
$tools = [IO.Directory]::CreateDirectory("$work\$name-tools").FullName
Copy-Item -LiteralPath ACCEPTANCE.md -Destination $tools
$trial = (Get-Content -LiteralPath 首次啟動測試.bat -Raw).Replace('%~dp0PixelGrab.exe',"%~dp0..\$name\PixelGrab.exe")
Set-Content -LiteralPath "$tools\首次啟動測試.bat" -Value $trial -Encoding ascii -NoNewline
if (@(Get-ChildItem -LiteralPath $stage -Force).Count -ne 3) { throw 'Unexpected top-level entries' }
Test-PixelGrabPackage $stage
[IO.Compression.ZipFile]::CreateFromDirectory($stage,"$work\$name.zip",[IO.Compression.CompressionLevel]::Optimal,$true)
$unpack = "$work\中文 空白"
[IO.Compression.ZipFile]::ExtractToDirectory("$work\$name.zip",$unpack)
$items = @(Get-ChildItem -LiteralPath $stage -File -Recurse)
foreach ($file in $items) {
    $relative = [IO.Path]::GetRelativePath($stage,$file.FullName)
    if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath "$unpack\$name\$relative").Hash) { throw "Hash mismatch" }
}
Test-PixelGrabPackage "$unpack\$name"
if (Test-Path -LiteralPath $dest) { Move-Item -LiteralPath $dest -Destination "$work\previous-build" }
if (Test-Path -LiteralPath "$dest-tools") { Move-Item -LiteralPath "$dest-tools" -Destination "$work\previous-tools" }
Move-Item -LiteralPath $tools -Destination "$dest-tools"
Move-Item -LiteralPath $stage -Destination $dest
Move-Item -LiteralPath "$work\$name.zip" -Destination "$dest.zip" -Force
Write-Host "$($items.Count) files verified, $(($items | Measure-Object Length -Sum).Sum) bytes, ZIP $((Get-Item "$dest.zip").Length) bytes"
Get-FileHash -LiteralPath "$dest.zip" | Format-List
if ($Previous) { & "$PSScriptRoot\pack-update.ps1" -Previous $Previous -Current $dest }

# Local launch path, independent of versioned packages and their update tests.
if (!$CI) {
    $latest = Join-Path $PSScriptRoot 'publish\latest'
    $exe = Join-Path $latest 'PixelGrab.exe'
    if ((Get-Process -Name PixelGrab -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })) {
        Write-Warning "PixelGrab is running from $latest. Close it and rebuild to refresh this copy."
        return
    }
    if (Test-Path -LiteralPath $latest) {
        if ((Get-Item -LiteralPath $latest -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'publish\latest must be a local directory.'
        }
        if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Unexpected folder: $latest" }
        if ((Get-Item -LiteralPath $exe).VersionInfo.FileVersionRaw -gt [version]"$release.0") {
            Write-Warning "Keeping the newer version in $latest"
            return
        }
    }
    $candidate = Join-Path $work 'latest'
    $backup = Join-Path $work 'previous-latest'
    Copy-Item -LiteralPath $dest -Destination $candidate -Recurse
    Test-PixelGrabPackage $candidate
    if (Test-Path -LiteralPath $latest) { [IO.Directory]::Move($latest,$backup) }
    try { [IO.Directory]::Move($candidate,$latest) }
    catch {
        if ([IO.Directory]::Exists($backup) -and ![IO.Directory]::Exists($latest)) {
            [IO.Directory]::Move($backup,$latest)
        }
        throw
    }
    Write-Host "Latest: $exe"
}
