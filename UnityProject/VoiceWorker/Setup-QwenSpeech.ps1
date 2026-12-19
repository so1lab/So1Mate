# Optional local Windows x64 / CUDA voice engine. Keep weights outside source control.
param([string]$Root,[switch]$VerifyOnly,[switch]$Designed,[switch]$CustomVoice)
$ErrorActionPreference='Stop'
if($Designed -and $CustomVoice){throw 'Select either -Designed or -CustomVoice.'}
# Existing -Designed invocations remain valid. The default pack includes Spark.
$Designed = !$CustomVoice
. "$PSScriptRoot/../../BuildStorage.ps1"
$storage=Get-So1MateStorage
if(!$Root){
    if(!$storage){throw 'Set -Root, and point SO1MATE_QWEN_ROOT at that directory when launching the player.'}
    $Root=Join-Path $storage 'Work/QwenVoice'
}
$Root=[IO.Path]::GetFullPath($Root)
$saved=Enter-So1MateStorage $storage
try {
    $python=Join-Path $Root 'env/Scripts/python.exe'
    if(!$VerifyOnly){
        [void][IO.Directory]::CreateDirectory($Root)
        if(!(Test-Path -LiteralPath $python)){
            python -m venv (Join-Path $Root 'env')
            if($LASTEXITCODE){throw 'Python 3.12 x64 is required.'}
        }
        & $python -m pip install --index-url https://download.pytorch.org/whl/cu128 torch==2.8.0+cu128 torchaudio==2.8.0+cu128
        if($LASTEXITCODE){throw 'Install PyTorch CUDA 12.8 first.'}
        & $python -m pip install 'numpy<2.4' qwen-tts==0.1.1 faster-qwen3-tts==0.3.2
        if($LASTEXITCODE){throw 'Speech dependencies failed.'}
    }
    $manifestName=if($Designed){'qwen-base-1.7b-manifest.json'}else{'qwen-1.7b-manifest.json'}
    $folder=if($Designed){'Base'}else{'model'}
    $variant=if($Designed){'Base'}else{'CustomVoice'}
    $manifest=Get-Content -LiteralPath "$PSScriptRoot/$manifestName" -Raw|ConvertFrom-Json
    foreach($entry in $manifest){
        $file=Join-Path "$Root/$folder" $entry.Path
        if(!(Test-Path -LiteralPath $file) -and !$VerifyOnly){
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
            $part=$file+'.part'
            curl.exe --fail --location --retry 3 --output $part "https://modelscope.cn/models/Qwen/Qwen3-TTS-12Hz-1.7B-$variant/resolve/master/$($entry.Path)"
            if($LASTEXITCODE -or (Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash -ne $entry.Sha256){throw "Download or checksum failed: $file"}
            Move-Item -LiteralPath $part -Destination $file
        }elseif((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.Sha256){throw "Checksum mismatch: $file"}
    }
    & $python -I -B -c "import torch, faster_qwen3_tts; assert torch.cuda.is_available(), 'CUDA not available'; print(torch.cuda.get_device_name())"
    if($LASTEXITCODE){throw 'Voice runtime unavailable.'}
    Write-Host "Voice package verified at $Root"
} finally {
    Exit-So1MateStorage $saved
}
