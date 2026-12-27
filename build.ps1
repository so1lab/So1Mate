$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/BuildStorage.ps1"
$storage = Get-So1MateStorage
$saved = Enter-So1MateStorage $storage
$buildLock = $null
try {
    if ($storage) {
        $buildLock = [IO.File]::Open((Join-Path $storage 'Cache\build.lock'),'OpenOrCreate','ReadWrite','None')
    }
    & "$PSScriptRoot/Prepare-Companion.ps1"
    & "$PSScriptRoot/Test-Companion.ps1"
    $editor = if ($env:MORI_UNITY_EDITOR) { $env:MORI_UNITY_EDITOR } else { Join-Path $env:ProgramFiles 'Unity/Hub/Editor/6000.0.62f1/Editor/Unity.exe' }
    $project = Join-Path $PSScriptRoot 'UnityProject'
    $runId = New-So1MateRunId
    $useHistory = $storage -and !$env:MORI_BUILD_OUTPUT
    $log = if ($storage) { Join-Path $storage "Logs\unity-$runId.log" } else { Join-Path $PSScriptRoot 'unity-build.log' }
    $output = if ($env:MORI_BUILD_OUTPUT) { $env:MORI_BUILD_OUTPUT } elseif ($storage) {
        Join-Path $storage "History\$runId\Windows"
    } else { Join-Path $PSScriptRoot 'Windows' }
    $env:MORI_BUILD_OUTPUT = [IO.Path]::GetFullPath($output)
    if ($storage) { $env:SO1MATE_TEST_OUTPUT = Join-Path $storage "Tests\Unity-$runId" }
    if (-not (Test-Path -LiteralPath $editor)) { throw 'Unity 6000.0.62f1 is not installed at the expected location.' }
    $core = if ($env:SO1MATE_CORE_BINARY) { $env:SO1MATE_CORE_BINARY } elseif ($env:SO1PET_CORE_BINARY) { $env:SO1PET_CORE_BINARY } elseif ($env:MORI_CORE_BINARY) { $env:MORI_CORE_BINARY } else { Join-Path $PSScriptRoot 'So1MateCore.exe' }
    if (-not (Test-Path -LiteralPath $core -PathType Leaf)) { throw 'Place a compatible So1MateCore.exe next to build.ps1, or set SO1MATE_CORE_BINARY.' }
    $env:SO1MATE_CORE_BINARY = (Resolve-Path -LiteralPath $core).Path
    $connectorBuild = if ($env:MORI_CONNECTOR_BUILD) { $env:MORI_CONNECTOR_BUILD } elseif ($storage) { Join-Path $storage 'Cache\Connector' } else { Join-Path $env:LOCALAPPDATA 'MoriPetBuild' }
    $connectorPython = if ($env:MORI_CONNECTOR_PYTHON) { $env:MORI_CONNECTOR_PYTHON } else { Join-Path $connectorBuild 'python\Scripts\python.exe' }
    if (-not (Test-Path -LiteralPath $connectorPython)) {
        python -m venv (Join-Path $connectorBuild 'python')
        if ($LASTEXITCODE -ne 0) { throw 'Could not create the connector build environment.' }
    }
    & $connectorPython -m pip --disable-pip-version-check install -r (Join-Path $project 'PluginSdk\connector-build-requirements.txt')
    if ($LASTEXITCODE -ne 0) { throw 'Connector build dependencies could not be installed.' }
    $connectorDist = Join-Path $connectorBuild 'dist'
    $connectorRoot = Join-Path $project 'PluginSdk\samples'
    $savedBuildPath = $env:Path
    try {
        $basePython = & $connectorPython -c 'import sys; print(sys.base_prefix)'
        $pythonNativeLibraries = Join-Path $basePython 'Library\bin'
        if (Test-Path -LiteralPath $pythonNativeLibraries) { $env:Path = $pythonNativeLibraries + ';' + $env:Path }
        & $connectorPython -m PyInstaller --noconfirm --clean --onedir --noupx --log-level WARN --name So1MateConnectors --distpath $connectorDist --workpath (Join-Path $connectorBuild 'packaging') --specpath $connectorBuild (Join-Path $connectorRoot 'binding_runtime.py')
        if ($LASTEXITCODE -ne 0) { throw 'Could not package the connection runtime.' }
    } finally {
        $env:Path = $savedBuildPath
    }
    $env:MORI_CONNECTOR_RUNTIME = Join-Path $connectorDist 'So1MateConnectors'
    if ($storage) { $project = New-So1MateBuildProject $storage $runId }
    $arguments = @('-batchmode','-nographics','-quit','-projectPath',('"' + $project + '"'),'-executeMethod','DemoBuild.Build','-logFile',('"' + $log + '"'))
    $process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "Build failed. See $log" }
    foreach ($name in 'LICENSE.md', 'CORE-LICENSE.md', 'LICENSES') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $output -Recurse -Force
    }
    if ($storage -and (Test-Path -LiteralPath "$storage\Cache\Voice\Pack\sherpa-onnx.dll")) {
        $voice=Join-Path $output 'Voice'
        $null=New-Item -ItemType Directory -Path $voice -Force
        foreach ($part in 'sherpa-onnx.dll','sherpa-onnx-c-api.dll','onnxruntime.dll','NAudio.dll','silero_vad.onnx','Licenses') {
            Copy-Item -LiteralPath "$storage\Cache\Voice\Pack\$part" -Destination $voice -Recurse -Force
        }
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /optimize+ /codepage:65001 "/out:$voice\So1MateVoice.exe" "/r:$voice\sherpa-onnx.dll" "/r:$voice\NAudio.dll" "$PSScriptRoot\UnityProject\VoiceWorker\Program.cs"
        if ($LASTEXITCODE) { throw 'Voice worker compilation failed.' }
    }
    if ($useHistory) {
        $run = (Get-Item -LiteralPath $output).Parent.FullName
        foreach ($symbols in (Get-ChildItem -LiteralPath $output -Directory -Filter '*_BurstDebugInformation_DoNotShip')) {
            if ($symbols.Parent.FullName -eq [IO.Path]::GetFullPath($output) -and $run -eq [IO.Path]::GetFullPath((Join-Path $storage "History\$runId"))) {
                Move-Item -LiteralPath $symbols.FullName -Destination (Join-Path $run 'BurstSymbols')
            }
        }
    }
    $handDir = if ($env:SO1MATE_HAND_PACK) { $env:SO1MATE_HAND_PACK } elseif ($storage) { Join-Path $storage 'Cache/Hand/Pack/So1MateHand' }
    if ($handDir -and (Test-Path "$handDir/So1MateHand.exe")) {
        Copy-Item -LiteralPath $handDir -Destination (Join-Path $output 'Hand') -Recurse -Force
    }
    $speechDir = Join-Path $output 'Voice'
    [void][IO.Directory]::CreateDirectory($speechDir)
    Copy-Item -LiteralPath "$PSScriptRoot/UnityProject/VoiceWorker/qwen_speech.py" -Destination $speechDir -Force
    $refs=Join-Path $speechDir 'Voices'
    [void][IO.Directory]::CreateDirectory($refs)
    foreach($voiceId in 'Spark','Mochi','Soda'){
        Copy-Item -LiteralPath "$PSScriptRoot/UnityProject/VoiceWorker/Voices/$voiceId.wav" -Destination $refs -Force
    }
    # Optional official runtime, supplied separately in the matching Windows release.
    if ($env:SO1MATE_RUNTIME_ROOT) {
        $runtime = (Resolve-Path -LiteralPath $env:SO1MATE_RUNTIME_ROOT).Path
        if ((Get-FileHash "$runtime/So1MateCore.exe").Hash -ne (Get-FileHash "$output/So1MateCore.exe").Hash) {
            throw 'Use the matching So1Mate release and bundled Core.'
        }
        foreach ($part in 'DshRuntime','LocalEncoder','SkillKit') {
            if (Test-Path "$output/$part") { throw "Use a fresh destination for $part" }
            & robocopy.exe "$runtime/$part" "$output/$part" /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw "Could not stage $part" }
        }
        $global:LASTEXITCODE=0
    }
    & "$PSScriptRoot/Test-MotionPack.ps1" -PlayerRoot $output
    & "$PSScriptRoot/Test-Companion.ps1" -PlayerRoot $output
    if ($useHistory) {
        foreach ($file in 'So1Mate.exe','So1MateCore.exe','build-result.txt') {
            if (!(Test-Path -LiteralPath (Join-Path $output $file) -PathType Leaf)) { throw "Missing build result: $file" }
        }
        [IO.File]::WriteAllText((Join-Path $storage 'Builds\latest.txt'),$output)
        try {
            $link = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $storage 'Builds\Windows.lnk'))
            $link.TargetPath = $output
            $link.Save()
        } catch { Write-Warning "Folder shortcut unavailable. See Builds\latest.txt" }
    }
    Write-Host ('Build finished: ' + (Join-Path $output 'So1Mate.exe'))
} finally {
    if ($buildLock) { $buildLock.Dispose() }
    Exit-So1MateStorage $saved
}
