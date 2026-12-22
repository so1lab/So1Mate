# Machine-local output root. No change to other checkouts or the system environment.
function Get-So1MateStorage {
    $file = Join-Path $PSScriptRoot '.so1mate-storage'
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { return }
    $path = [IO.File]::ReadAllText($file).Trim()
    if ($path -notmatch '^[A-Za-z]:[\\/]' -or ![IO.Directory]::Exists($path)) {
        throw "Configured So1Mate storage is unavailable: $path"
    }
    return [IO.Path]::GetFullPath($path)
}

function New-So1MateRunId {
    return (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8)
}

function Enter-So1MateStorage($Storage, [switch]$Test) {
    $saved = @{}
    foreach ($name in 'TEMP','TMP','PIP_CACHE_DIR','PYINSTALLER_CONFIG_DIR','PYTHONDONTWRITEBYTECODE',
             'MORI_BUILD_OUTPUT','SO1MATE_CORE_BINARY','MORI_CONNECTOR_RUNTIME','SO1MATE_TEST_OUTPUT',
             'SO1PET_TEST_DESKTOP','SO1MATE_DISABLE_METRICS','PYTHONIOENCODING','MORI_TEST_PROFILE') {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name)
    }
    if ($Storage) {
        foreach ($dir in 'Builds','Cache','History','Logs','Tests','Temp') {
            [void][IO.Directory]::CreateDirectory((Join-Path $Storage $dir))
        }
        $env:TEMP = $env:TMP = if ($Test) { Join-Path $Storage 'Tests' } else { Join-Path $Storage 'Temp' }
        $env:PIP_CACHE_DIR = Join-Path $Storage 'Cache\pip'
        $env:PYINSTALLER_CONFIG_DIR = Join-Path $Storage 'Cache\PyInstaller'
        $env:PYTHONDONTWRITEBYTECODE = '1'
    }
    return $saved
}

function Exit-So1MateStorage($Saved) {
    foreach ($entry in $Saved.GetEnumerator()) {
        if ($null -eq $entry.Value) {
            [Environment]::SetEnvironmentVariable($entry.Key,[NullString]::Value,'Process')
        } else {
            [Environment]::SetEnvironmentVariable($entry.Key,$entry.Value,'Process')
        }
    }
}

# Isolate Unity's project-relative Library, Temp, Logs and generated scene.
function New-So1MateBuildProject($Storage, $RunId) {
    $work = Join-Path $Storage "Cache\Workspaces\$RunId"
    $stage = Join-Path $work 'UnityProject'
    $null = New-Item -ItemType Directory -Path $stage
    foreach ($dir in 'Assets','Packages','ProjectSettings','NativeManager','CapabilityWorker','PluginSdk','CoreSdk') {
        $source = Join-Path $PSScriptRoot "UnityProject\$dir"
        & robocopy.exe $source (Join-Path $stage $dir) /E /COPY:DAT /DCOPY:DAT /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP /XD __pycache__ .git | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "Failed to stage $dir" }
    }
    $notices = Join-Path $PSScriptRoot 'Notices'
    if (Test-Path -LiteralPath $notices) { Copy-Item -LiteralPath $notices -Destination $work -Recurse }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE-current-model.txt') -Destination $work -ErrorAction Stop
    $library = [IO.Directory]::CreateDirectory((Join-Path $Storage 'Cache\UnityLibrary'))
    $null = New-Item -ItemType Junction -Path (Join-Path $stage 'Library') -Target $library.FullName
    $global:LASTEXITCODE = 0 # Robocopy also returns 1 for a successful copy.
    return $stage
}
