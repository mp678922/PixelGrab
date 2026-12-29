$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$version=([xml](Get-Content src/PixelGrab.csproj -Raw)).Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid version'}
if((git remote get-url origin) -notmatch 'github\.com[:/]mp678922/PixelGrab(\.git)?$'){throw 'Unexpected repository'}
if((git branch --show-current) -ne 'main' -or (git status --porcelain)){throw 'Commit intended changes on a clean main branch first'}
git fetch origin main --tags
if($LASTEXITCODE -or (git rev-parse HEAD) -ne (git rev-parse origin/main)){throw 'Push main first'}
$tag="v$version"
if(git tag --list $tag){throw "$tag already exists"}
git tag $tag
if($LASTEXITCODE){throw 'Cannot create tag'}
git push origin "refs/tags/$tag"
if($LASTEXITCODE){throw "Tag exists locally. Retry git push origin refs/tags/$tag"}
Write-Host "Follow the release at https://github.com/mp678922/PixelGrab/actions"
