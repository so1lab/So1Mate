$ErrorActionPreference = 'Stop'
$editor = if ($env:MORI_UNITY_EDITOR) { $env:MORI_UNITY_EDITOR } else { Join-Path $env:ProgramFiles 'Unity/Hub/Editor/6000.0.62f1/Editor/Unity.exe' }
$project = Join-Path $PSScriptRoot 'UnityProject'
$log = Join-Path $PSScriptRoot 'unity-build.log'
$output = if ($env:MORI_BUILD_OUTPUT) { $env:MORI_BUILD_OUTPUT } else { Join-Path $PSScriptRoot 'Windows' }
if (-not (Test-Path -LiteralPath $editor)) { throw 'Unity 6000.0.62f1 is not installed at the expected location.' }
$core = if ($env:SO1MATE_CORE_BINARY) { $env:SO1MATE_CORE_BINARY } elseif ($env:SO1PET_CORE_BINARY) { $env:SO1PET_CORE_BINARY } elseif ($env:MORI_CORE_BINARY) { $env:MORI_CORE_BINARY } else { Join-Path $PSScriptRoot 'So1MateCore.exe' }
if (-not (Test-Path -LiteralPath $core -PathType Leaf)) { throw 'Place a compatible So1MateCore.exe next to build.ps1, or set SO1MATE_CORE_BINARY.' }
$env:SO1MATE_CORE_BINARY = (Resolve-Path -LiteralPath $core).Path
$env:MORI_BUILD_OUTPUT = [IO.Path]::GetFullPath($output)
$connectorBuild = if ($env:MORI_CONNECTOR_BUILD) { $env:MORI_CONNECTOR_BUILD } else { Join-Path $env:LOCALAPPDATA 'MoriPetBuild' }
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
$arguments = @('-batchmode','-nographics','-quit','-projectPath',('"' + $project + '"'),'-executeMethod','DemoBuild.Build','-logFile',('"' + $log + '"'))
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw "Build failed. See $log" }
foreach ($name in 'LICENSE.md', 'CORE-LICENSE.md', 'LICENSES') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $output -Recurse -Force
}
Write-Host ('Build finished: ' + (Join-Path $output 'So1Mate.exe'))
