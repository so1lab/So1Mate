# Optional x64 recognizer runtime for NVIDIA CUDA 12 / cuDNN 9.
param([string]$Archive)
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../../BuildStorage.ps1"
$storage=Get-So1MateStorage
if(!$storage){throw 'Configure .so1mate-storage before installing ASR.'}
$cache=Join-Path $storage 'Cache/Voice'
$package='sherpa-onnx-v1.13.5-cuda-12.x-cudnn-9.x-onnxruntime1.27.1-win-x64-cuda'
if(!$Archive){
    $Archive=Join-Path $cache "$package.tar.bz2"
    if(!(Test-Path -LiteralPath $Archive)){
        & curl.exe -fsSL --retry 2 --max-time 900 "https://github.com/k2-fsa/sherpa-onnx/releases/download/v1.13.5/$package.tar.bz2" -o $Archive
        if($LASTEXITCODE){throw 'CUDA package download failed'}
    }
}
if((Get-FileHash -LiteralPath $Archive).Hash -ne '2D35C894F1EC4A3B6BED9AAA2B5895394D6AFA85C5245A3FD071C8F3D3CAE893'){
    throw 'Unexpected CUDA runtime checksum'
}
$out=Join-Path $cache 'Cuda12'
$null=New-Item $out -ItemType Directory -Force
$names='onnxruntime.dll','onnxruntime_providers_shared.dll','onnxruntime_providers_cuda.dll','sherpa-onnx-c-api.dll'
$files=$names|ForEach-Object {"$package/lib/$_"}
& tar.exe -xf $Archive -C $out --strip-components 2 $files
if($LASTEXITCODE){throw 'CUDA runtime extraction failed'}
foreach($name in $names){
    if(!(Test-Path -LiteralPath "$out/$name")){throw "Missing runtime $name"}
}
Set-Content "$out/ready-1.13.5" $package -Encoding ascii
