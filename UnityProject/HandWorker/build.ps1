# Windows x64, Python 3.12. Run once before building the host or after hand.py changes.
$ErrorActionPreference='Stop'
. "$PSScriptRoot/../../BuildStorage.ps1"
$storage=Get-So1MateStorage
if(!$storage){throw 'Configure .so1mate-storage before building hand tracking.'}
$saved=Enter-So1MateStorage $storage
try {
    $hc=Join-Path $storage 'Cache/Hand'
    New-Item -ItemType Directory -Force $hc | Out-Null
    $env:PIP_CACHE_DIR="$hc/pip"
    $env:PYINSTALLER_CONFIG_DIR="$hc/pycache"
    $env:MPLCONFIGDIR="$hc/mpl"
    $hp="$hc/env/Scripts/python.exe"
    if(!(Test-Path $hp)){python -m venv "$hc/env"}
    & $hp -m pip install mediapipe==0.10.32 cv2-enumerate-cameras==1.4.0 pyinstaller==6.22.3 opencv-contrib-python==5.1.0.95 onnxruntime-directml==1.24.4 onnx==1.24.0 tflite==2.18.0
    if($LASTEXITCODE){throw 'Hand dependencies failed'}
    $model="$hc/hand_landmarker.task"
    if(!(Test-Path $model)){
        Invoke-WebRequest 'https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task' -OutFile $model
    }
    if((Get-FileHash $model).Hash -ne 'FBC2A30080C3C557093B5DDFC334698132EB341044CCEE322CCF8BCF3607CDE1'){throw 'Unexpected hand model'}
    $pose="$hc/pose_landmarker_lite.task"
    if(!(Test-Path $pose)){
        Invoke-WebRequest 'https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/1/pose_landmarker_lite.task' -OutFile $pose
    }
    if((Get-FileHash $pose).Hash -ne '59929E1D1EE95287735DDD833B19CF4AC46D29BC7AFDDBBF6753C459690D574A'){throw 'Unexpected pose model'}
    & $hp "$PSScriptRoot/convert_landmarks.py" $hc
    if($LASTEXITCODE){throw 'GPU landmark export failed'}
    $basePython=& $hp -c 'import sys; print(sys.base_prefix)'
    $env:Path="$basePython/Library/bin;$env:Path"
    & $hp -m PyInstaller --noconfirm --clean --onedir --noupx --name So1MateHand --distpath "$hc/Pack" --workpath "$hc/stage" --specpath "$hc" --collect-binaries onnxruntime --copy-metadata onnxruntime-directml --exclude-module onnx --exclude-module tflite --collect-binaries mediapipe --collect-data mediapipe --exclude-module tkinter --exclude-module IPython "$PSScriptRoot/hand.py"
    if($LASTEXITCODE){throw 'Hand worker build failed'}
    foreach($net in 'hand_landmarks','pose_landmarks','palm_scores'){
        Copy-Item "$hc/$net.onnx" "$hc/Pack/So1MateHand" -Force
    }
    foreach($notice in 'LICENSE','ThirdPartyNotices.txt'){
        $item="$hc/env/Lib/site-packages/onnxruntime/$notice"
        if(Test-Path $item){Copy-Item $item "$hc/Pack/So1MateHand/onnxruntime-$notice" -Force}
    }
    Copy-Item $pose "$hc/Pack/So1MateHand" -Force
    Copy-Item $model "$hc/Pack/So1MateHand" -Force
    & "$hc/Pack/So1MateHand/So1MateHand.exe" list
    if($LASTEXITCODE){throw 'Device enumeration failed'}
} finally {
    Exit-So1MateStorage $saved
}
