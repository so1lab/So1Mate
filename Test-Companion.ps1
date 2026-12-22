# Verify the Unity input, manager image and optional player/package before release.
[CmdletBinding()]
param([string]$PlayerRoot,[string]$Archive)
$ErrorActionPreference='Stop'
$portrait='546D46311162CBB3297A629385080356748A48103CB8D50914761FAE109FBC6B'
$resources=Join-Path $PSScriptRoot 'UnityProject/Assets'
$source=Join-Path $resources 'Resources/Companion.vrm'
$official=(Test-Path -LiteralPath $source -PathType Leaf) -and (Get-FileHash -LiteralPath $source).Hash -eq '1C53AE96A283AEDF6B3E198A153FC643A3B64969D7E3E71A00F660B00C3270EB'
if($official){
$portraits=@('companion-preview.png','workwear-preview.png') | ForEach-Object {
    $path=Join-Path $PSScriptRoot "UnityProject/NativeManager/Assets/$_"
    if(Test-Path -LiteralPath $path -PathType Leaf){$path}
}
if(!$portraits){throw 'Missing management portrait'}
foreach($picture in $portraits){
    if((Get-FileHash -LiteralPath $picture).Hash -ne $portrait){throw "Unexpected default portrait in $picture"}
}
}
function Test-SingleAvatar([string]$Folder,[string]$RelativeFile) {
    $file=Join-Path $Folder $RelativeFile
    $found=@(Get-ChildItem -LiteralPath $Folder -Recurse -File -Force | Where-Object {$_.Extension -eq '.vrm'})
    if($found.Count -ne 1 -or $found[0].FullName -ne [IO.Path]::GetFullPath($file)){
        throw "Expected one VRM at $RelativeFile in $Folder. Check for missing files or extra avatars."
    }
}
Test-SingleAvatar $resources 'Resources/Companion.vrm'
if($PlayerRoot){
    $loose=Get-ChildItem -LiteralPath $PlayerRoot -Recurse -File -Force | Where-Object {$_.Extension -eq '.vrm'}
    if($loose){throw "Player contains a loose VRM: $($loose.FullName)"}
    if($official){foreach($filename in 'LICENSE-current-model.txt','So1Mate_Data/StreamingAssets/LICENSE-current-model.txt'){
        if((Get-FileHash -LiteralPath (Join-Path $PlayerRoot $filename)).Hash -ne (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'LICENSE-current-model.txt')).Hash){throw "Incorrect $filename"}
    }}
}
if($Archive){
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
    try{
        $paths=@($zip.Entries | ForEach-Object {$_.FullName.Replace('\','/')})
        if($paths -match '\.vrm$'){throw 'Archive contains a loose VRM.'}
        foreach($file in 'So1Mate.exe','So1MateCore.exe','So1Mate_Data/resources.assets'){
            if(@($paths|Where-Object {$_ -eq "So1Mate/$file" -or $_ -eq $file}).Count -ne 1){throw "Missing or duplicate $file"}
        }
    }finally{$zip.Dispose()}
}
Write-Host 'Verified companion input, portrait and requested outputs.'
