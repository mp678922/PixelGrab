param([Parameter(Mandatory)][string]$Previous, [Parameter(Mandatory)][string]$Current)
$ErrorActionPreference = 'Stop'
$old = Get-Item -LiteralPath $Previous
$new = Get-Item -LiteralPath $Current
$zip = "$($new.FullName).zip"
$prior = @(Get-ChildItem -LiteralPath $old.FullName -File -Recurse -Force)
$files = @(Get-ChildItem -LiteralPath $new.FullName -File -Recurse -Force)
if (@($prior | Where-Object { !(Test-Path -LiteralPath (Join-Path $new.FullName ([IO.Path]::GetRelativePath($old.FullName,$_.FullName))) -PathType Leaf) }).Count) {
    Write-Host "Layout changed. Use full package $zip"
    return
}
. "$PSScriptRoot\build-storage.ps1"
$work = New-BuildWorkspace
try {
$patch = [IO.Directory]::CreateDirectory("$work\delta").FullName
$check = [IO.Directory]::CreateDirectory("$work\reconstructed").FullName
foreach ($file in $files) {
    $relative = [IO.Path]::GetRelativePath($new.FullName,$file.FullName)
    $base = Join-Path $old.FullName $relative
    if ((Test-Path -LiteralPath $base) -and (Get-FileHash -LiteralPath $base).Hash -eq (Get-FileHash -LiteralPath $file.FullName).Hash) {
        $target = Join-Path $check $relative
        $source = $base
    } else {
        $target = Join-Path $patch $relative
        $source = $file.FullName
    }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    Copy-Item -LiteralPath $source -Destination $target
}
$count = @(Get-ChildItem -LiteralPath $patch -File -Recurse).Count
if (!$count) { Write-Host 'No changes'; return }
[IO.Compression.ZipFile]::CreateFromDirectory($patch,"$work\delta.zip")
[IO.Compression.ZipFile]::ExtractToDirectory("$work\delta.zip",$check)
foreach ($file in $files) {
    if ((Get-FileHash -LiteralPath "$check\$([IO.Path]::GetRelativePath($new.FullName,$file.FullName))").Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) { throw 'Invalid update' }
}
if ((Get-Item "$work\delta.zip").Length -ge (Get-Item -LiteralPath $zip).Length) { Write-Host "Use full package $zip"; return }
$out = "$($new.FullName)-from-$($old.Name).zip"
Move-Item -LiteralPath "$work\delta.zip" -Destination $out -Force
Write-Host "Verified $count changed files, $out"
} finally {
    Remove-BuildWorkspace $work
}
