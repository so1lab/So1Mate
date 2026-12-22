# Run once on the final Windows tree, before marking a build as successful.
param([Parameter(Mandatory=$true)][string]$PlayerRoot)
$ErrorActionPreference='Stop'
$stream=Join-Path $PlayerRoot 'So1Mate_Data/StreamingAssets'
$pack=Join-Path $stream 'So1MatePacks'
$manifest=Get-Content -LiteralPath (Join-Path $pack 'manifest.json') -Encoding UTF8 -Raw | ConvertFrom-Json
if($manifest.schema -ne 1 -or !$manifest.items.Count){throw 'Invalid motion catalog'}
$seen=@{}
$keys=@{}
foreach($row in $manifest.items){
    $id=$row.action.id
    if($id -notmatch '^[a-f0-9]{32}$' -or $keys[$id] -or $seen[$row.sha256]){throw "Invalid or duplicate motion $id"}
    $keys[$id]=$true
    $seen[$row.sha256]=$true
    if(!(($row.kind -eq 'original' -and $row.license -eq 'So1Mate') -or ($row.kind -eq 'cc0' -and $row.license -eq 'CC0-1.0' -and $row.source -like 'https://*'))){throw "Missing origin for $id"}
    if($row.action.autonomous -or ($row.section -eq 'scene' -and ($row.action.localMotion -or $row.action.chatMode -ne 'request'))){throw "Invalid default permissions: $id"}
    $clip=if($row.sharedJog){Join-Path $stream 'So1MateMotions/VRMA_Focus_Jog.vrma'}else{Join-Path $pack "$id.vrma"}
    if((Get-FileHash -LiteralPath $clip -Algorithm SHA256).Hash -ne $row.sha256){throw "Missing or corrupt motion $id"}
}
foreach ($item in $manifest.withdrawn) {
    if ($item.id -notmatch '^[a-f0-9]{32}$' -or $keys[$item.id] -or $seen[$item.sha256]) {throw "Invalid withdrawal $($item.id)"}
    $keys[$item.id]=$true
    $seen[$item.sha256]=$true
}
if ($manifest.version -in '1.1.0','1.2.0') {
    $total=218
    if ($manifest.version -eq '1.2.0') {
        $total=254
        $fresh=@($manifest.items | Where-Object { $_.acting.edition -eq 'P8' })
        if ($fresh.Count -ne 36) {throw 'Incomplete P8 catalog'}
        foreach ($row in $fresh) {
            if (!$row.acting.cues -or $row.acting.strength -notin 1,2,3 -or $row.acting.millis -gt 5400 -or
                $row.acting.attack -lt 110 -or $row.acting.attack -gt 360 -or $row.action.chatMode -ne 'auto') {throw 'Bad P8 metadata'}
        }
    }
    $manual=@($manifest.items | Where-Object { $_.manualOnly })
    if ($manifest.items.Count -ne $total -or $manual.Count -ne 6 -or $manifest.withdrawn.Count -ne 172 -or
        @($manifest.withdrawn | Where-Object { $_.optional }).Count -ne 147 -or $manifest.scenesHash -notmatch '^[a-f0-9]{64}$') {throw 'Motion split mismatch'}
    foreach ($item in $manual) {
        if ($item.action.localMotion -or !$item.action.localMotionConfigured -or $item.action.chatMode -ne 'request') {throw 'Unsafe motion defaults'}
    }
}
$expected=@($manifest.items|Where-Object { !$_.sharedJog }).Count
if(@(Get-ChildItem -LiteralPath $pack -File -Filter '*.vrma' -Recurse).Count -ne $expected){throw 'Unexpected motions in release directory'}
Write-Host "Motion pack $($manifest.version): $($manifest.items.Count) verified"

