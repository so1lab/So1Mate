# Explicit, one-time installation into the machine-local build cache. No download at runtime.
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../../BuildStorage.ps1"
$base=Get-So1MateStorage
if(!$base){throw 'Configure .so1mate-storage in the host project first.'}
$cache=Join-Path $base 'Cache\Voice'
$pack=Join-Path $cache 'Pack'
$licenses=Join-Path $cache 'Licenses'
$null=New-Item -ItemType Directory -Force -Path $licenses,$pack
function Get-VoiceFile([string]$Url,[string]$Name,[string]$Sha){
    $file=Join-Path $cache $Name
    if(!(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file).Hash -ne $Sha){
        & curl.exe -fsSL --retry 2 --max-time 600 $Url -o $file
        if($LASTEXITCODE -or (Get-FileHash -LiteralPath $file).Hash -ne $Sha){throw "Could not verify $Name"}
    }
    return $file
}
function Expand-VoicePackage($Name,$Version,$Sha,$Source){
    $file="$Name.$Version.nupkg"
    $pkg=Get-VoiceFile "https://api.nuget.org/v3-flatcontainer/$Name/$Version/$file" $file $Sha
    $dir=Join-Path $cache $Name
    $null=New-Item -ItemType Directory -Force -Path $dir
    & tar.exe -xf $pkg -C $dir
    if($LASTEXITCODE){throw "Cannot unpack $Name"}
    Copy-Item -Path (Join-Path $dir $Source) -Destination $pack -Force
}
Expand-VoicePackage 'org.k2fsa.sherpa.onnx' '1.13.5' 'E254E6B92316AE5162A34EE9AEF48B49A7ED6312F0BCE0730B27A8CAD1EF8A5E' 'lib\net45\sherpa-onnx.dll'
Expand-VoicePackage 'org.k2fsa.sherpa.onnx.runtime.win-x64' '1.13.5' 'EAB958CF8D369F2EB8499B237FDC590BF2ED62338213AF032DED1B44E02066E7' 'runtimes\win-x64\native\*.dll'
Expand-VoicePackage 'naudio' '1.10.0' 'E4A80EED41DAD794695F9C114432DE4667D20BDFA80825AA94D159708CF29217' 'lib\net35\NAudio.dll'
$url='https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models'
$vad=Get-VoiceFile "$url/silero_vad.onnx" 'silero_vad.onnx' '9E2449E1087496D8D4CABA907F23E0BD3F78D91FA552479BB9C23AC09CBB1FD6'
Copy-Item -LiteralPath $vad -Destination $pack -Force
$urls=@{XASR='Gilgamesh-J/X-ASR/main/LICENSE';Sherpa='k2-fsa/sherpa-onnx/v1.13.5/LICENSE';Silero='snakers4/silero-vad/master/LICENSE';NAudio='naudio/NAudio/master/license.txt';OnnxRuntime='microsoft/onnxruntime/main/LICENSE';OnnxNotices='microsoft/onnxruntime/main/ThirdPartyNotices.txt'}
foreach($key in $urls.Keys){
    $file="$licenses\$key.txt"
    if(!(Test-Path $file)){
        & curl.exe -fsSL --max-time 45 "https://raw.githubusercontent.com/$($urls[$key])" -o $file
        if($LASTEXITCODE){throw "Cannot download license for $key"}
    }
}
Copy-Item -LiteralPath $licenses -Destination $pack -Recurse -Force
Write-Host "Voice pack ready in $pack"
