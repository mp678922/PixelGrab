# PowerShell 7. Build first. Never print or persist the signing input.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$version=([xml](Get-Content src/PixelGrab.csproj -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') {throw 'Invalid release version'}
$file="PixelGrab-$version-win-x64.zip"
$zip=Get-Item -LiteralPath "publish/$file"
$prior=git describe --tags --abbrev=0 --match 'v[0-9]*' 'HEAD^' 2>$null
$range=if ($prior) {"$prior..HEAD"} else {'HEAD'}
$subjects=@(git -c i18n.logOutputEncoding=utf-8 log --reverse --no-merges --format=%s $range)
if ($LASTEXITCODE) {throw 'Cannot read history'}
$notes=@()
foreach($group in '新增','改善','修正','其他'){
    $lines=@(foreach($line in $subjects){
        if($line -match '^(ci|test|docs|chore|build|release)(\(.+\))?[:：]'){continue}
        $kind='其他'
        if($line -match '^(feat|新增)[:：]'){$kind='新增'}
        elseif($line -match '^(perf|改善|優化)[:：]'){$kind='改善'}
        elseif($line -match '^(fix|修正)[:：]'){$kind='修正'}
        if($kind -eq $group){
            $clean=($line -replace '^(feat|新增|perf|改善|優化|fix|修正)[:：]\s*','').Replace('@','＠')
            "- $clean"
        }
    })
    if($lines.Count){$notes+="### $group";$notes+=($lines | Select-Object -Unique);$notes+=''}
}
if(!$notes.Count){$notes=@('- 例行維護與發行流程更新。')}
$summary=($notes -join [Environment]::NewLine).Trim()
$sha=(Get-FileHash -LiteralPath $zip.FullName -Algorithm SHA256).Hash
if ((Get-FileHash -LiteralPath 'publish/PixelGrab-win-x64.zip' -Algorithm SHA256).Hash -ne $sha) {
    throw 'Stable download differs from the versioned package'
}
$doc=[ordered]@{version=$version;size=$zip.Length;sha256=$sha;notes=$summary}
$bytes=[Text.Encoding]::UTF8.GetBytes(($doc|ConvertTo-Json -Compress))
if($bytes.Length -gt 65536){throw 'Release notes too large'}
$key=[Security.Cryptography.RSA]::Create()
try{
    $secret=[Convert]::FromBase64String($env:PIXELGRAB_RELEASE_KEY)
    $env:PIXELGRAB_RELEASE_KEY=$null
    $key.ImportPkcs8PrivateKey($secret,[ref]$null)
    if($key.ToXmlString($false) -cne (Get-Content src/ReleasePublicKey.xml -Raw).Trim()){throw 'Public key mismatch'}
    $signature=$key.SignData($bytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    [IO.File]::WriteAllBytes("$PWD/publish/update.json",$bytes)
    [IO.File]::WriteAllBytes("$PWD/publish/update.sig",$signature)
}finally{$key.Dispose()}
$link="https://github.com/mp678922/PixelGrab/releases/download/v$version/$file"
@"
**[下載 Windows x64 免安裝版]($link)**

兩個 ZIP 內容相同，下載其中一個即可。完整解壓後執行 PixelGrab.exe。update.json 和 update.sig 供程式驗證更新。

## 更新日誌

$summary

SHA-256

    $sha
"@ | Set-Content publish/changes.md -Encoding utf8NoBOM
