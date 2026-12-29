# Refresh the local launch path from the already checked package, without rebuilding.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/build-storage.ps1"
$release = ([xml](Get-Content "$PSScriptRoot/src/PixelGrab.csproj" -Raw)).Project.PropertyGroup.Version
if ($release -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version' }
$name = "PixelGrab-$release-win-x64"
$package = "$PSScriptRoot\publish\$name"
$latest = "$PSScriptRoot\publish\latest"
$exe = "$latest\PixelGrab.exe"
Assert-LocalTree $package
if ((Get-Item "$package\PixelGrab.exe").VersionInfo.FileVersionRaw -ne [version]"$release.0") {
    throw 'Package version mismatch'
}
function Get-PackageFiles([string]$Folder) {
    foreach ($file in (Get-ChildItem -LiteralPath $Folder -Recurse -File -Force)) {
        "$([IO.Path]::GetRelativePath($Folder,$file.FullName))|$((Get-FileHash -LiteralPath $file.FullName).Hash)"
    }
}
function Test-LocalPackage([string]$Folder) {
    $process = Start-Process -FilePath "$Folder\PixelGrab.exe" -WorkingDirectory $Folder -ArgumentList '--verify','--verify-layout' -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne 0) { throw "Startup check failed for $Folder" }
}
$expected = @(Get-PackageFiles $package)
if (Test-Path -LiteralPath $latest) {
    Assert-BuildReplacement $latest $package
    if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Unexpected folder: $latest" }
    if ((Get-Item -LiteralPath $exe).VersionInfo.FileVersionRaw -gt [version]"$release.0") {
        throw "Refusing to downgrade $latest"
    }
    if (!(Compare-Object $expected @(Get-PackageFiles $latest) -CaseSensitive)) {
        Test-LocalPackage $latest
        Write-Host "Latest already verified: $exe"
        return
    }
}
$work = New-BuildWorkspace
$candidate = "$work\latest"
$backup = "$work\previous-latest"
Copy-Item -LiteralPath $package -Destination $candidate -Recurse -Force
Test-LocalPackage $candidate
$running = @(Get-Process -Name PixelGrab -ErrorAction SilentlyContinue | Where-Object Path -eq $exe)
if ($running.Count -gt 1) {
    Remove-BuildWorkspace $work
    throw 'Multiple PixelGrab processes. Finish maintenance and retry ./sync-latest.ps1.'
}
if ($running.Count) {
    # The existing instance can refuse the handoff while editing or recording.
    $request = Start-Process -FilePath $exe -WorkingDirectory $latest -WindowStyle Hidden -PassThru
    if (!$request.WaitForExit(15000) -or !$running[0].HasExited) {
        if (!$request.HasExited) { $null = $request.CloseMainWindow() }
        Remove-BuildWorkspace $work
        throw 'PixelGrab busy. Finish current work and retry ./sync-latest.ps1.'
    }
}
try {
    if (Test-Path -LiteralPath $latest) { [IO.Directory]::Move($latest,$backup) }
    try {
        [IO.Directory]::Move($candidate,$latest)
        if (Compare-Object $expected @(Get-PackageFiles $latest) -CaseSensitive) { throw 'Latest package hash mismatch' }
        Test-LocalPackage $latest
    } catch {
        if ([IO.Directory]::Exists($latest) -and ![IO.Directory]::Exists($candidate)) {
            [IO.Directory]::Move($latest,$candidate)
        }
        if ([IO.Directory]::Exists($backup)) { [IO.Directory]::Move($backup,$latest) }
        throw
    }
} finally {
    if ($running.Count -and (Test-Path -LiteralPath $exe)) {
        $app = Start-Process -FilePath $exe -WorkingDirectory $latest -ArgumentList '--startup' -WindowStyle Hidden -PassThru
        if ($app.WaitForExit(2000)) { throw "Restart failed. Backup location: $backup" }
    }
}
Remove-BuildWorkspace $work
Write-Host "Latest verified: $exe ($($expected.Count) files)"
