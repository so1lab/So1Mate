param([switch] $Once, [switch] $SkipMusic, [switch] $SkipAudio, [ValidateSet("Next","Previous")] [string] $Transport)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTask = [System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.IsGenericMethod -and $_.GetParameters().Length -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
function Read-WinRt($operation, [type]$resultType) {
    $task = $asTask.MakeGenericMethod($resultType).Invoke($null, @($operation))
    if (!$task.Wait(3000)) { throw 'Windows device query timed out.' }
    $task.Result
}
$managerType = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media, ContentType=WindowsRuntime]
$metadataType = [Windows.Media.Control.GlobalSystemMediaTransportControlsSessionMediaProperties, Windows.Media, ContentType=WindowsRuntime]
$deviceType = [Windows.Devices.Enumeration.DeviceInformation, Windows.Devices.Enumeration, ContentType=WindowsRuntime]
$mediaDevice = [Windows.Media.Devices.MediaDevice, Windows.Media, ContentType=WindowsRuntime]
$deviceRole = [Windows.Media.Devices.AudioDeviceRole, Windows.Media, ContentType=WindowsRuntime]
$manager = $null
if ($Transport) {
    $receipt = @{ success = $false; detail = '当前没有能切歌的 Windows 媒体会话。' }
    try {
        $manager = Read-WinRt ($managerType::RequestAsync()) $managerType
        $session = $manager.GetCurrentSession()
        if ($session) {
            $controls = $session.GetPlaybackInfo().Controls
            $accepted = if ($Transport -eq 'Next' -and $controls.IsNextEnabled) {
                Read-WinRt ($session.TrySkipNextAsync()) ([bool])
            } elseif ($Transport -eq 'Previous' -and $controls.IsPreviousEnabled) {
                Read-WinRt ($session.TrySkipPreviousAsync()) ([bool])
            } else { $false }
            if ($accepted) {
                $receipt.success = $true
                $receipt.detail = if ($Transport -eq 'Next') { '播放器已接受下一首操作。' } else { '播放器已接受上一首操作。' }
            } else { $receipt.detail = '当前播放器没有接受这次切歌。' }
        }
    } catch { $receipt.detail = '没能连接当前的 Windows 媒体会话。' }
    [Console]::WriteLine(($receipt | ConvertTo-Json -Compress))
    return
}
do {
    $state = @{ playback='unavailable'; audio='unavailable'; title=''; artist=''; output='' }
    if (!$SkipMusic) { try {
        if (!$manager) { $manager = Read-WinRt ($managerType::RequestAsync()) $managerType }
        $session = $manager.GetCurrentSession()
        if ($session) {
            $state.playback = $session.GetPlaybackInfo().PlaybackStatus.ToString().ToLowerInvariant()
            try {
                $metadata = Read-WinRt ($session.TryGetMediaPropertiesAsync()) $metadataType
                $state.title = [string]$metadata.Title
                $state.artist = [string]$metadata.Artist
            } catch {}
        } else { $state.playback = 'none' }
    } catch { $manager = $null } }
    if (!$SkipAudio) { try {
        $id = $mediaDevice::GetDefaultAudioRenderId($deviceRole::Default)
        if ($id) {
            $device = Read-WinRt ($deviceType::CreateFromIdAsync($id)) $deviceType
            $state.audio = 'available'
            $state.output = [string]$device.Name
        } else { $state.audio = 'none' }
    } catch {} }
    foreach ($key in 'title','artist','output') {
        if ($state[$key].Length -gt 160) { $state[$key] = $state[$key].Substring(0,160) }
    }
    $json = $state | ConvertTo-Json -Compress
    [Console]::WriteLine($json)
    if (!$Once) { Start-Sleep -Milliseconds 1500 }
} while (!$Once)
