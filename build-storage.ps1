# Only successful builds own a receipt. Never infer ownership from a folder name alone.
function Assert-LocalTree([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $Path" }
    if ($item.PSIsContainer -and (Get-ChildItem -LiteralPath $Path -Recurse -Force -Attributes ReparsePoint -ErrorAction Stop | Select-Object -First 1)) {
        throw "Linked content: $Path"
    }
}

function New-BuildWorkspace {
    foreach ($folder in 'publish','artifacts') {
        $dir = [IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot $folder))
        if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $dir" }
    }
    [IO.Directory]::CreateDirectory("$PSScriptRoot\artifacts\$([guid]::NewGuid().ToString('N'))").FullName
}

function Remove-BuildWorkspace([string]$Path) {
    if ([IO.Path]::GetDirectoryName($Path) -ne "$PSScriptRoot\artifacts" -or
        [IO.Path]::GetFileName($Path) -notmatch '^[a-f0-9]{32}$') { throw "Unexpected workspace: $Path" }
    Assert-LocalTree $Path
    Remove-Item -LiteralPath $Path -Recurse -Force
}

function Assert-BuildReplacement([string]$Existing, [string]$Candidate) {
    if (!(Test-Path -LiteralPath $Existing)) { return }
    Assert-LocalTree $Existing
    foreach ($file in Get-ChildItem -LiteralPath $Existing -File -Recurse -Force) {
        $relative = [IO.Path]::GetRelativePath($Existing, $file.FullName)
        if (!(Test-Path -LiteralPath (Join-Path $Candidate $relative) -PathType Leaf)) {
            throw "Refusing to discard extra file: $($file.FullName)"
        }
    }
}

function Get-BuildInventory([string]$Version) {
    $base = "PixelGrab-$Version-win-x64"
    $root = "$PSScriptRoot\publish"
    foreach ($item in (Get-ChildItem -LiteralPath $root -Force | Sort-Object Name)) {
        if ($item.Name -notin @($base,"$base-tools","$base.zip") -and
            $item.Name -notmatch ('^'+[regex]::Escape($base)+'-from-PixelGrab-\d+\.\d+\.\d+-win-x64\.zip$')) { continue }
        Assert-LocalTree $item.FullName
        $files = if ($item.PSIsContainer) { Get-ChildItem -LiteralPath $item.FullName -Recurse -Force -File | Sort-Object FullName } else { $item }
        foreach ($file in $files) {
            "$([IO.Path]::GetRelativePath($root,$file.FullName))|$((Get-FileHash -LiteralPath $file.FullName).Hash)"
        }
    }
}

function Save-BuildInventory([version]$Version) {
    $receipts = "$PSScriptRoot\artifacts"
    $inventory = @(Get-BuildInventory $Version)
    $receipt = "$receipts\build-$Version.txt"
    if (Test-Path -LiteralPath $receipt) { Assert-LocalTree $receipt }
    Set-Content -LiteralPath $receipt -Value $inventory
    $protected = @(Get-Process -Name PixelGrab -ErrorAction SilentlyContinue | ForEach-Object { $_.Path })
    $startup = [Environment]::GetFolderPath('Startup')
    if ($startup -and (Test-Path -LiteralPath "$startup\PixelGrab.lnk")) {
        $shortcut = "$startup\PixelGrab.lnk"
        $protected += (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut).TargetPath
    }
    foreach ($file in (Get-ChildItem -LiteralPath $receipts -File -Filter 'build-*.txt')) {
        if ($file.Name -notmatch '^build-(\d+\.\d+\.\d+)\.txt$') { continue }
        $old = $Matches[1]
        if ([version]$old -ge $Version) { continue }
        $base = "$PSScriptRoot\publish\PixelGrab-$old-win-x64"
        if ($protected -contains "$base\PixelGrab.exe") { continue }
        try {
            Assert-LocalTree $file.FullName
            $before = @(Get-Content -LiteralPath $file.FullName)
            $now = @(Get-BuildInventory $old)
            if (!$before.Count -or (Compare-Object $before $now -CaseSensitive)) {
                Write-Warning "Keeping modified build $old"
                continue
            }
            # Derive deletion paths from the verified local scan, never from receipt text.
            foreach ($entry in $now) {
                $path = Join-Path "$PSScriptRoot\publish" ($entry.Split('|')[0])
                Remove-Item -LiteralPath $path -Force
            }
            foreach ($dir in $base,"$base-tools") {
                if (!(Test-Path -LiteralPath $dir -PathType Container)) { continue }
                Get-ChildItem -LiteralPath $dir -Directory -Recurse -Force | Sort-Object FullName -Descending |
                    ForEach-Object { [IO.Directory]::Delete($_.FullName) }
                [IO.Directory]::Delete($dir)
            }
            Remove-Item -LiteralPath $file.FullName
        } catch { Write-Warning "Could not clean build $old. $_" }
    }
}
