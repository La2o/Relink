# Only operate inside an empty Windows GitHub Actions runner.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_OS -ne 'Windows') { throw 'CI only' }
$dir = Join-Path $env:LOCALAPPDATA 'Programs\Relink'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Relink.lnk'
$arp = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\La2o.Relink'
$menus = foreach ($kind in '*','Directory') { "HKCU:\Software\Classes\$kind\shell\La2o.Relink.Inspect" }
$owned = @($dir, $shortcut, $arp) + $menus
$profileDir = Join-Path $env:LOCALAPPDATA 'Relink'
foreach ($item in ($owned + $profileDir)) {
    if (Test-Path -LiteralPath $item) { throw "Existing installation at $item" }
}
function Invoke-RelinkSetup([string]$File) {
    $result = Start-Process -FilePath $File -ArgumentList '/S' -WindowStyle Hidden -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Setup exited with code $($result.ExitCode)" }
}
function Test-RelinkStartup([string]$Folder) {
    $app = Start-Process -FilePath "$Folder\Relink.exe" -WindowStyle Hidden -PassThru
    try {
        Start-Sleep -Seconds 6
        $app.Refresh()
        if ($app.HasExited) { throw "Relink closed on startup with $($app.ExitCode)" }
        if ($app.Modules.ModuleName -notcontains 'libSkiaSharp.dll') { throw 'Graphics library failed to load' }
    } finally {
        if (-not $app.HasExited) { $app.Kill() }
        if (-not $app.WaitForExit(10000)) { throw 'Relink did not close' }
    }
}
function Get-RelinkSnapshot([string]$Folder) {
    $files = foreach ($file in Get-ChildItem -LiteralPath $Folder -File -Force -Recurse | Sort-Object FullName) {
        [IO.Path]::GetRelativePath($Folder, $file.FullName) + ' ' + (Get-FileHash -LiteralPath $file.FullName).Hash
    }
    $files -join '|'
}
function Invoke-RelinkTrial([string]$Folder, [int]$Links = 36, [int]$Projects = 17) {
    $receipt = & "$Folder\relink-cli.exe" @moveArgs --apply --allow-review --json | ConvertFrom-Json
    if ($LASTEXITCODE -or $receipt.updates -ne $Links -or $receipt.projects.Count -ne $Projects -or
        $receipt.manual -ne 5 -or $receipt.state -ne 'Applied' -or -not (Test-Path "$trial\Assets\Sound")) {
        throw 'Unexpected repair result'
    }
    $receipt.id
}
function Test-RelinkUndo([string]$Folder, [string]$Id) {
    $history = & "$Folder\relink-cli.exe" --history --json | ConvertFrom-Json
    if ($LASTEXITCODE -or $Id -notin ($history | Where-Object state -eq Applied).id) { throw 'Move missing from history' }
    $undo = & "$Folder\relink-cli.exe" --undo $Id --json | ConvertFrom-Json
    if ($LASTEXITCODE -or $undo.state -ne 'Undone' -or $undo.id -ne $Id -or
        (Test-Path "$trial\Assets\Sound") -or (Get-RelinkSnapshot $trial) -cne $before) {
        throw 'Undo failed to restore all files'
    }
}
function Test-RelinkRemoval {
    Invoke-RelinkSetup "$dir\Uninstall.exe"
    foreach ($item in $owned) {
        if (Test-Path -LiteralPath $item) { throw "Uninstall left behind $item" }
    }
}
$installer = (Resolve-Path 'artifacts/Relink-Windows-x64-Setup.exe').Path
# Check an empty install and removal before exercising a real upgrade.
Invoke-RelinkSetup $installer
Test-RelinkStartup $dir
$installedSnapshot = Get-RelinkSnapshot $dir
$locked = [IO.File]::Open("$dir\relink-cli.exe", 'Open', 'Read', 'Read')
try {
    foreach ($program in $installer,"$dir\Uninstall.exe") {
        $blocked = Start-Process -FilePath $program -ArgumentList '/S' -WindowStyle Hidden -Wait -PassThru
        if ($program -eq $installer -and $blocked.ExitCode -eq 0) { throw 'Setup ignored a locked program' }
        if ((Get-RelinkSnapshot $dir) -cne $installedSnapshot) { throw 'A locked operation changed installed files' }
    }
} finally { $locked.Dispose() }
Write-Output 'Blocked setup and uninstall with locked program files'
Test-RelinkRemoval

$prior = Join-Path $env:RUNNER_TEMP 'Relink-2.2.0.exe'
Invoke-WebRequest 'https://github.com/La2o/Relink/releases/download/v2.2.0/Relink-Windows-x64-Setup.exe' -OutFile $prior -MaximumRetryCount 3
if ((Get-FileHash -LiteralPath $prior).Hash -ne '2bcf6808e773f947286facf44bbc2a343b7ff8c3ad05e6cfd3cbe9214be38697') {
    throw 'Wrong v2.2.0 installer checksum'
}
Invoke-RelinkSetup $prior
$trial = Join-Path $env:RUNNER_TEMP 'trial with spaces'
Copy-Item -LiteralPath "$dir\Examples" -Destination $trial -Recurse
$before = Get-RelinkSnapshot $trial
$moveArgs = @("$trial\Assets\Music", '--root', $trial, '--to', "$trial\Assets\Sound")
$oldId = Invoke-RelinkTrial $dir
& "$dir\relink-cli.exe" --formats install "$trial\Formats\Tiled XML.relink" --json | Out-Null
if ($LASTEXITCODE) { throw 'Previous format install failed' }
& "$dir\relink-cli.exe" --formats allow-repair tiled-xml --json | Out-Null
if ($LASTEXITCODE) { throw 'Previous permission failed' }
$settings = Join-Path $profileDir 'folders.json'
ConvertTo-Json -InputObject @($trial) | Set-Content -LiteralPath $settings -Encoding utf8NoBOM
Invoke-RelinkSetup $installer
Test-RelinkUndo $dir $oldId
$saved = & "$dir\relink-cli.exe" --formats list --json | ConvertFrom-Json
if ($LASTEXITCODE -or !$saved.repair -or $saved.pack.id -ne 'tiled-xml') { throw 'Lost installed format or permission' }
& "$dir\relink-cli.exe" --formats remove tiled-xml --json | Out-Null
if ($LASTEXITCODE) { throw 'Cannot remove prior pack' }
# Add the new design examples after verifying the previous version’s undo.
Copy-Item -Path "$dir\Examples\*" -Destination $trial -Recurse -Force
$before = Get-RelinkSnapshot $trial
Write-Output 'Upgraded from v2.2.0 and restored every original file'
foreach ($item in $owned) {
    if (-not (Test-Path -LiteralPath $item)) { throw "Missing installation item $item" }
}
foreach ($menu in $menus) {
    if ((Get-Item -LiteralPath "$menu\command").GetValue('') -ne ('"{0}\Relink.exe" "%1"' -f $dir)) {
        throw "Invalid Explorer command $menu"
    }
}
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
if ((Get-ItemPropertyValue -LiteralPath $arp -Name DisplayVersion) -ne $version) { throw 'Version mismatch' }
$zip = Join-Path $env:RUNNER_TEMP 'comparison'
Expand-Archive -LiteralPath 'artifacts/Relink-Windows-x64.zip' -DestinationPath $zip
foreach ($item in Get-ChildItem -LiteralPath $zip -Recurse -File) {
    $installed = Join-Path $dir ([IO.Path]::GetRelativePath($zip, $item.FullName))
    if ((Get-FileHash -LiteralPath $installed).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) { throw "Payload mismatch $installed" }
}
$planPath = Join-Path $env:RUNNER_TEMP 'move plan.json'
& "$zip\relink-cli.exe" @moveArgs --save $planPath --json | Out-Null
$plan = Get-Content -LiteralPath $planPath -Raw | ConvertFrom-Json
if ($LASTEXITCODE -or $plan.updates -ne 36 -or $plan.manual -ne 5 -or -not $plan.simulationOnly) { throw 'Plan failed' }
& "$zip\relink-cli.exe" @moveArgs --apply 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $trial) -cne $before) { throw 'Review required before moving' }
$newId = Invoke-RelinkTrial $dir
Test-RelinkUndo $zip $newId
$tracePath = Join-Path $env:RUNNER_TEMP 'Connections.txt'
$links = & "$dir\relink-cli.exe" "$trial\Assets\Artwork" --root $trial --trace --save $tracePath --json | ConvertFrom-Json
if ($LASTEXITCODE -or $links.trace.indirect -ne 2 -or $links.trace.direct -ne 5 -or
    $links.trace.routes[-1].depth -ne 3 -or !(Select-String -LiteralPath $tracePath -SimpleMatch 'Brief.md' -Quiet)) {
    throw 'Connection report failed'
}
$upstream = Get-FileHash "$trial\Studio\Gallery.html","$trial\Studio\Brief.md"
& "$dir\relink-cli.exe" @moveArgs --trace --apply 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $trial) -cne $before) { throw 'Trace must stay read-only' }
$artArgs = @("$trial\Assets\Artwork", '--root', $trial, '--to', "$trial\Assets\Graphics")
$art = & "$zip\relink-cli.exe" @artArgs --apply --json | ConvertFrom-Json
if ($LASTEXITCODE -or $art.updates -ne 5 -or $art.projects.Count -ne 4 -or $art.manual -ne 0) { throw 'Design repair mismatch' }
$afterLinks = & "$zip\relink-cli.exe" "$trial\Assets\Graphics" --root $trial --trace --json | ConvertFrom-Json
if ($LASTEXITCODE -or $afterLinks.trace.indirect -ne 2) { throw 'Indirect links lost after move' }
foreach ($project in $upstream) {
    if ((Get-FileHash -LiteralPath $project.Path).Hash -ne $project.Hash) { throw 'Indirect project edited' }
}
Write-Output 'Verified indirect connections and unchanged upstream projects'
Test-RelinkUndo $dir $art.id
Write-Output 'Verified design move and byte-exact undo between ZIP and installer'
$writing = & "$zip\relink-cli.exe" "$trial\Writing\Pictures" --root $trial --to "$trial\Writing\New pictures" --apply --json | ConvertFrom-Json
if ($LASTEXITCODE -or $writing.updates -ne 4 -or $writing.projects.Count -ne 4 -or $writing.manual -ne 0) { throw 'Writing repair mismatch' }
Test-RelinkUndo $dir $writing.id
Write-Output 'Verified writing move and byte-exact undo between ZIP and installer'

$adobeArgs = @("$trial\Creative\Images", '--root', $trial, '--to', "$trial\Creative\New images")
$adobe = & "$zip\relink-cli.exe" @adobeArgs --json | ConvertFrom-Json
if ($LASTEXITCODE -or $adobe.manual -ne 4 -or $adobe.updates -ne 0) { throw 'Adobe preview mismatch' }
& "$dir\relink-cli.exe" @adobeArgs --apply --allow-review 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $trial) -cne $before) { throw 'Adobe files should stay unchanged' }
Write-Output 'Verified four Adobe projects for manual review'

$office = & "$dir\relink-cli.exe" "$trial\Office\Images" --root $trial --to "$trial\Office\New images" --apply --json | ConvertFrom-Json
if ($LASTEXITCODE -or $office.updates -ne 3 -or $office.projects.Count -ne 3 -or $office.manual -ne 0) { throw 'Office repair mismatch' }
Test-RelinkUndo $zip $office.id
Write-Output 'Verified Office move and byte-exact undo between installer and ZIP'

foreach ($kind in 'JSON','XML') {
    & "$dir\relink-cli.exe" --formats install "$trial\Formats\Tiled $kind.relink" --json | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot install format' }
}
$maps = @("$trial\Formats\Images", '--root', "$trial\Formats", '--to', "$trial\Formats\New images")
$preview = & "$zip\relink-cli.exe" @maps --json | ConvertFrom-Json
if ($LASTEXITCODE -or $preview.manual -ne 2 -or $preview.updates -ne 0) { throw 'Format must start scan only' }
foreach ($id in 'tiled-json','tiled-xml') {
    & "$zip\relink-cli.exe" --formats allow-repair $id --json | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot enable format' }
}
$changed = & "$dir\relink-cli.exe" @maps --apply --json | ConvertFrom-Json
if ($LASTEXITCODE -or $changed.updates -ne 2) { throw 'Map repair failed' }
foreach ($id in 'tiled-json','tiled-xml') {
    & "$dir\relink-cli.exe" --formats remove $id --json | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot remove format' }
}
Test-RelinkUndo $zip $changed.id
Write-Output 'Verified format packs and exact undo after removal'

$sample = "$trial\Builder\Trailer.storyboard"
$packFile = Join-Path $env:RUNNER_TEMP 'Storyboard.relink'
$copyFile = Join-Path $env:RUNNER_TEMP 'Shared copy.relink'
$foundFields = & "$zip\relink-cli.exe" --formats discover $sample --json | ConvertFrom-Json
if ($LASTEXITCODE -or $foundFields.fields.Count -ne 3) { throw 'Missing builder fields' }
& "$dir\relink-cli.exe" --formats create $sample 'Sample board' $packFile 'shots/*/sound' --json | Out-Null
if ($LASTEXITCODE) { throw 'Builder failed' }
$installedPack = & "$zip\relink-cli.exe" --formats install $packFile --json | ConvertFrom-Json
if ($LASTEXITCODE -or $installedPack.repair -ne $false) { throw 'Builder should start scan only' }
& "$dir\relink-cli.exe" --formats allow-repair storyboard --json | Out-Null
if ($LASTEXITCODE) { throw 'Permission failed' }
& "$zip\relink-cli.exe" --formats export storyboard $copyFile --json | Out-Null
if ($LASTEXITCODE -or (Get-FileHash $packFile).Hash -ne (Get-FileHash $copyFile).Hash) { throw 'Export mismatch' }
$credits = "$trial\Builder\Credits.storyboard"
$candidate = Join-Path $env:RUNNER_TEMP 'Updated board.relink'
$combined = & "$zip\relink-cli.exe" --formats discover $sample $credits --json | ConvertFrom-Json
if ($LASTEXITCODE -or $combined.projects -ne 2 -or $combined.fields.Count -ne 4) { throw 'Combined discovery failed' }
& "$dir\relink-cli.exe" --formats create $sample 'Film' $candidate 'shots/*/sound' 'credits/music' --sample $credits --json | Out-Null
if ($LASTEXITCODE) { throw 'Multi-project creation failed' }
$diff = & "$zip\relink-cli.exe" --formats update $candidate --json | ConvertFrom-Json
if ($LASTEXITCODE -or !$diff.changed -or !$diff.current.repair -or $diff.addedFields[0] -ne 'credits/music') { throw 'Update preview failed' }
$updated = & "$dir\relink-cli.exe" --formats update $candidate --confirm $diff.confirmation --json | ConvertFrom-Json
if ($LASTEXITCODE -or $updated.repair -ne $false) { throw 'Update did not reset repairs' }
& "$zip\relink-cli.exe" --formats allow-repair storyboard --json | Out-Null
if ($LASTEXITCODE) { throw 'Re-enable repairs failed' }
Write-Output 'Verified multi-project discovery and reviewed update'
$scene = & "$dir\relink-cli.exe" "$trial\Assets\Music" --root "$trial\Builder" --to "$trial\Assets\Songs" --apply --json | ConvertFrom-Json
if ($LASTEXITCODE -or $scene.updates -ne 3) { throw 'Builder move failed' }
& "$dir\relink-cli.exe" --formats remove storyboard --json | Out-Null
if ($LASTEXITCODE) { throw 'Cannot remove storyboard pack' }
Test-RelinkUndo $zip $scene.id
Write-Output 'Verified pack builder, sharing and undo between installer and ZIP'

# A separate copy simulates media moved outside Relink. Only projects should change.
$lost = Join-Path $env:RUNNER_TEMP 'projects to recover'
$found = Join-Path $env:RUNNER_TEMP 'new media folder'
Copy-Item -LiteralPath "$trial\Projects" -Destination $lost -Recurse
Copy-Item -LiteralPath "$trial\Assets\Music" -Destination $found -Recurse
$projectSnapshot = Get-RelinkSnapshot $lost
$mediaSnapshot = Get-RelinkSnapshot $found
$findArgs = @('--recover', $lost, '--search', $found, '--json')
$report = & "$zip\relink-cli.exe" @findArgs | ConvertFrom-Json
if ($LASTEXITCODE -or $report.files.Count -ne 9 -or -not $report.confirmation) { throw 'Missing file search failed' }
& "$dir\relink-cli.exe" @findArgs --apply --confirm WRONG 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $lost) -cne $projectSnapshot) { throw 'Confirmation check failed' }
$repair = & "$dir\relink-cli.exe" @findArgs --apply --confirm $report.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or !$repair.linksOnly -or $repair.updates -ne 36 -or $repair.manual -ne 5 -or
    $repair.projects.Count -ne 17 -or (Get-RelinkSnapshot $lost) -ceq $projectSnapshot) { throw 'Batch recovery failed' }
$remaining = & "$zip\relink-cli.exe" @findArgs | ConvertFrom-Json
if ($LASTEXITCODE -or @($remaining.files.links | Where-Object format -ne Blender).Count) { throw 'Unrepaired links' }
& "$zip\relink-cli.exe" --undo $repair.id
if ($LASTEXITCODE -or (Get-RelinkSnapshot $lost) -cne $projectSnapshot -or
    (Get-RelinkSnapshot $found) -cne $mediaSnapshot) { throw 'Recovery undo did not restore original files' }
Write-Output 'Recovered 36 links in 17 projects and restored all originals without moving media'
# Create a copy using the installed app after previewing with the ZIP.
$projectCopy = Join-Path $env:RUNNER_TEMP 'Verified project'
$collect = @('--collect', "$trial\Projects\index.html", '--to', $projectCopy, '--json')
$preview = & "$zip\relink-cli.exe" @collect | ConvertFrom-Json
if ($LASTEXITCODE -or $preview.files.Count -ne 4 -or $preview.verified -or (Test-Path $projectCopy)) { throw 'Copy preview failed' }
$copy = & "$dir\relink-cli.exe" @collect --apply --confirm $preview.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or !$copy.verified -or $copy.updatedLinks -ne 3 -or (Get-RelinkSnapshot $trial) -cne $before) { throw 'Package verification failed' }
$copied = & "$zip\relink-cli.exe" $projectCopy --root $projectCopy --json | ConvertFrom-Json
if ($LASTEXITCODE -or $copied.findings.Count -ne 3 -or $copied.outgoing.Count -or $false -in $copied.findings.exists) { throw 'Broken copied links' }
# Check a portable web copy and a playlist still playing from an old location.
$healthy = & "$dir\relink-cli.exe" --health $projectCopy --json | ConvertFrom-Json
if ($LASTEXITCODE -or !$healthy.ready -or $healthy.links.Count -ne 3) { throw 'Web health check failed' }
$external = Join-Path $env:RUNNER_TEMP 'Old song.wav'
Set-Content -LiteralPath $external -Value 'Relink health check fixture 2.2.0' -Encoding utf8
Copy-Item -LiteralPath $external -Destination $projectCopy
Set-Content -LiteralPath "$projectCopy\Show.m3u8" -Value $external -Encoding utf8
$healthBefore = Get-RelinkSnapshot $projectCopy
$summary = Join-Path $env:RUNNER_TEMP 'Project health.txt'
$healthArgs = @('--health', $projectCopy, '--json')
$report = & "$zip\relink-cli.exe" @healthArgs --save $summary | ConvertFrom-Json
if ($LASTEXITCODE -or $report.ready -or $report.fixes -ne 1 -or !(Test-Path $summary)) { throw 'Expected one outside link' }
& "$dir\relink-cli.exe" @healthArgs --apply --confirm WRONG 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $projectCopy) -cne $healthBefore) { throw 'Health confirmation failed' }
$fixed = & "$dir\relink-cli.exe" @healthArgs --apply --confirm $report.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or $fixed.updates -ne 1 -or !$fixed.linksOnly) { throw 'Health repair failed' }
$checked = & "$zip\relink-cli.exe" @healthArgs | ConvertFrom-Json
if ($LASTEXITCODE -or !$checked.ready -or $checked.links.Count -ne 4) { throw 'Recheck failed' }
& "$zip\relink-cli.exe" --undo $fixed.id
if ($LASTEXITCODE -or (Get-RelinkSnapshot $projectCopy) -cne $healthBefore) { throw 'Health undo failed' }
Write-Output 'Verified sharing check, report, confirmation, repair, recheck and undo'
# Preview on one distribution, commit on the other, and verify every source byte.
$musicRoot = (New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP 'Matching media')).FullName
$keep = Join-Path $musicRoot 'Track.wav'
Copy-Item -LiteralPath $external -Destination $keep
Copy-Item -LiteralPath $external -Destination "$musicRoot\Second.wav"
Set-Content -LiteralPath "$musicRoot\Mix.m3u8" -Value @('Track.wav','Second.wav') -Encoding utf8
Set-Content -LiteralPath "$musicRoot\Video.html" -Value '<audio src="Second.wav"></audio>' -Encoding utf8
$initial = Get-RelinkSnapshot $musicRoot
$duplicates = & "$dir\relink-cli.exe" --health $musicRoot --json | ConvertFrom-Json
if ($LASTEXITCODE -or $duplicates.mediaGroups.Count -ne 1 -or $duplicates.extraMediaBytes -ne (Get-Item $keep).Length) { throw 'Matching media check failed' }
$shareArgs = @('--share-media', $musicRoot, '--keep', $keep, '--json')
$share = & "$zip\relink-cli.exe" @shareArgs | ConvertFrom-Json
if ($LASTEXITCODE -or $share.updates -ne 2 -or !$share.confirmation) { throw 'Share preview failed' }
& "$dir\relink-cli.exe" @shareArgs --apply --confirm WRONG 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $musicRoot) -cne $initial) { throw 'Invalid share confirmation accepted' }
$edit = & "$dir\relink-cli.exe" @shareArgs --apply --confirm $share.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or $edit.projects.Count -ne 2 -or $edit.updates -ne 2 -or !$edit.linksOnly) { throw 'Share links failed' }
& "$zip\relink-cli.exe" --undo $edit.id
if ($LASTEXITCODE -or (Get-RelinkSnapshot $musicRoot) -cne $initial) { throw 'Share undo failed' }
$small = Join-Path $env:RUNNER_TEMP 'Smaller copy'
$copyArgs = @('--collect', "$musicRoot\Mix.m3u8", '--to', $small, '--json')
$standard = & "$dir\relink-cli.exe" @copyArgs | ConvertFrom-Json
$limited = & "$zip\relink-cli.exe" @copyArgs --compact | ConvertFrom-Json
if ($LASTEXITCODE -or $standard.files.Count -ne 3 -or $limited.files.Count -ne 2 -or $limited.shared.Count -ne 1) { throw 'Compact preview failed' }
& "$dir\relink-cli.exe" @copyArgs --compact --apply --confirm $standard.confirmation 2>$null
if ($LASTEXITCODE -ne 1 -or (Test-Path $small)) { throw 'Compact mode confirmation mismatch' }
$reduced = & "$dir\relink-cli.exe" @copyArgs --compact --apply --confirm $limited.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or !$reduced.verified -or $reduced.savedMediaBytes -ne (Get-Item $keep).Length -or
    @(Get-ChildItem -LiteralPath "$small\Media" -File).Count -ne 1 -or (Get-RelinkSnapshot $musicRoot) -cne $initial) { throw 'Compact copy failed' }
Write-Output 'Verified duplicate review, sharing, undo and compact copying across installer and ZIP'
# A single job must cover repeated names in separate folders and work across distributions.
$tree = (New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP 'Library trial')).FullName
$shows = (New-Item -ItemType Directory -Path "$tree\Playlists").FullName
$albums = (New-Item -ItemType Directory -Path "$tree\Albums").FullName
$organized = (New-Item -ItemType Directory -Path "$tree\Organized").FullName
foreach ($day in 'Fri','Sat') {
    New-Item -ItemType Directory -Path "$albums\$day" | Out-Null
    Set-Content -LiteralPath "$albums\$day\Intro.wav" -Value $day -Encoding utf8
    Set-Content -LiteralPath "$shows\$day.m3u8" -Value "$albums\$day\Intro.wav" -Encoding utf8
}
$sourceHash = Get-RelinkSnapshot $albums
$showsHash = Get-RelinkSnapshot $shows
$batch = @('--library','move',$shows,'--from',"$albums\Fri",'--from',"$albums\Sat",'--to',$organized,'--json')
$plan = & "$dir\relink-cli.exe" @batch --save "$tree\plan.txt" | ConvertFrom-Json
if ($LASTEXITCODE -or $plan.updates -ne 2 -or !(Test-Path "$tree\plan.txt")) { throw 'Library preview failed' }
$result = & "$zip\relink-cli.exe" @batch --apply --confirm $plan.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or $result.batch.Count -ne 2 -or (Get-RelinkSnapshot $organized) -cne $sourceHash) { throw 'Library move failed' }
& "$dir\relink-cli.exe" --undo $result.id
if ($LASTEXITCODE -or (Get-RelinkSnapshot $albums) -cne $sourceHash -or (Get-RelinkSnapshot $shows) -cne $showsHash) { throw 'Library move undo failed' }
$transfer = @('--library','copy',$shows,'--from',"$albums\Fri",'--from',"$albums\Sat",'--to',"$tree\Verified",'--json')
$plan = & "$zip\relink-cli.exe" @transfer | ConvertFrom-Json
if ($LASTEXITCODE -or $plan.updates -ne 2 -or !$plan.enoughSpace) { throw 'Library preflight failed' }
$result = & "$dir\relink-cli.exe" @transfer --apply --confirm $plan.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or $result.projects.Count -ne 2 -or (Get-RelinkSnapshot "$tree\Verified") -cne $sourceHash) { throw 'Verified library failed' }
& "$zip\relink-cli.exe" --undo $result.id
if ($LASTEXITCODE -or (Get-RelinkSnapshot $shows) -cne $showsHash -or (Get-RelinkSnapshot "$tree\Verified") -cne $sourceHash) { throw 'Library copy undo failed' }
$offline = @('--library','reconnect',$shows,'--from',$albums,'--to',"$tree\Verified",'--json')
$online = & "$dir\relink-cli.exe" @offline | ConvertFrom-Json
if ($LASTEXITCODE -or $online.byLocation -ne 0 -or $online.updates -ne 2) { throw 'Live comparison failed' }
Rename-Item -LiteralPath $albums -NewName 'Offline'
$plan = & "$zip\relink-cli.exe" @offline | ConvertFrom-Json
if ($LASTEXITCODE -or $plan.byLocation -ne 2 -or $plan.confirmation -eq $online.confirmation) { throw 'Offline preview failed' }
& "$dir\relink-cli.exe" @offline --apply --confirm $plan.confirmation 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $shows) -cne $showsHash) { throw 'Unconfirmed path match accepted' }
$result = & "$dir\relink-cli.exe" @offline --apply --confirm $plan.confirmation --trust-paths | ConvertFrom-Json
if ($LASTEXITCODE -or $result.updates -ne 2 -or (Get-Content "$shows\Fri.m3u8") -ne "$tree\Verified\Fri\Intro.wav") { throw 'Wrong library match' }
& "$zip\relink-cli.exe" --undo $result.id
if ($LASTEXITCODE -or (Get-RelinkSnapshot $shows) -cne $showsHash) { throw 'Offline reconnection undo failed' }
Write-Output 'Verified library preview, batch moves, copy, offline folder matching and undo across installer and ZIP'
# Verify reuse across processes and safe index removal on the temporary account.
& "$dir\relink-cli.exe" --clear-index
if ($LASTEXITCODE) { throw 'Could not reset the search index' }
$indexed = & "$dir\relink-cli.exe" @moveArgs --index --json | ConvertFrom-Json
if ($LASTEXITCODE -or $indexed.updates -ne 36) { throw 'Could not create index' }
$repeat = & "$zip\relink-cli.exe" "$trial\Assets\Music" --root $trial --index
if ($LASTEXITCODE -or $repeat -notcontains 'Reused links from 38 unchanged files.') { throw 'Could not reuse index' }
& "$zip\relink-cli.exe" --clear-index
if ($LASTEXITCODE -or (Test-Path "$profileDir\links-v1.bin")) { throw 'Could not clear index' }
Test-RelinkStartup $dir
Test-RelinkStartup $zip
if ((Get-Content -LiteralPath $settings -Raw | ConvertFrom-Json) -ne $trial) { throw 'Lost saved folder' }
Write-Output 'Setup and ZIP match, launch and share undo history'
foreach ($enabled in 0,1) {
    Set-ItemProperty -LiteralPath $arp -Name ExplorerMenus -Value $enabled
    Invoke-RelinkSetup $installer
    foreach ($menu in $menus) {
        if ((Test-Path -LiteralPath $menu) -ne [bool]$enabled) { throw 'Explorer preference was lost' }
    }
}
Test-RelinkRemoval
foreach ($id in $oldId,$newId) {
    if (-not (Test-Path "$profileDir\History\$id\receipt.json")) { throw 'Lost undo history' }
}
