# Developer builds use a local, privately supplied VRM. No remote download.
[CmdletBinding()]
param([string]$AvatarPath=$env:SO1MATE_AVATAR_PATH)
$ErrorActionPreference='Stop'
$target=Join-Path $PSScriptRoot 'UnityProject/Assets/Resources/Companion.vrm'
if(!$AvatarPath){$AvatarPath=$target}
if(!(Test-Path -LiteralPath $AvatarPath -PathType Leaf)){
    throw 'Supply a licensed humanoid VRM 1.0 as UnityProject/Assets/Resources/Companion.vrm or set SO1MATE_AVATAR_PATH to its path. The official model is not included.'
}
$avatar=Get-Item -LiteralPath $AvatarPath
if($avatar.Extension -ne '.vrm'){throw 'Expected a local .vrm file.'}
$reader=New-Object IO.BinaryReader($avatar.OpenRead())
try{
    if($avatar.Length -lt 20 -or $reader.ReadUInt32() -ne 0x46546c67 -or $reader.ReadUInt32() -ne 2 -or $reader.ReadUInt32() -ne $avatar.Length -or
       ($size=$reader.ReadUInt32()) -gt [Math]::Min([long]67108864,($avatar.Length-20)) -or $reader.ReadUInt32() -ne 0x4e4f534a){
        throw 'Invalid VRM / GLB container.'
    }
    $json=[Text.Encoding]::UTF8.GetString($reader.ReadBytes($size))
    if($json -notmatch '"(?:VRMC_vrm|VRM)"\s*:\s*\{' -or $json -notmatch '"humanBones"\s*:\s*[\{\[]'){throw 'A VRM humanoid is required.'}
} finally {$reader.Dispose()}
if($avatar.FullName -ne [IO.Path]::GetFullPath($target)){
    if(Test-Path -LiteralPath $target){
        if((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $avatar.FullName).Hash){
            throw 'A different Companion.vrm already exists. Back up and replace it explicitly before rebuilding.'
        }
    } else {
        [IO.File]::Copy($avatar.FullName,$target,$false)
    }
}
