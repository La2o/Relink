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
function Invoke-RelinkTrial([string]$Folder) {
    $receipt = & "$Folder\relink-cli.exe" @moveArgs --apply --allow-review --json | ConvertFrom-Json
    if ($LASTEXITCODE -or $receipt.updates -ne 31 -or $receipt.projects.Count -ne 12 -or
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

$prior = Join-Path $env:RUNNER_TEMP 'Relink-1.0.0-rc.1.exe'
Invoke-WebRequest 'https://github.com/La2o/Relink/releases/download/v1.0.0-rc.1/Relink-Windows-x64-Setup.exe' -OutFile $prior -MaximumRetryCount 3
if ((Get-FileHash -LiteralPath $prior).Hash -ne '47d4a4c3051e5adcc0afada37b4da3e496360b7dba53c10dc22f9763f30f3286') {
    throw 'Wrong v1.0.0-rc.1 installer checksum'
}
Invoke-RelinkSetup $prior
$trial = Join-Path $env:RUNNER_TEMP 'trial with spaces'
Copy-Item -LiteralPath "$dir\Examples" -Destination $trial -Recurse
$before = Get-RelinkSnapshot $trial
$moveArgs = @("$trial\Assets\Music", '--root', $trial, '--to', "$trial\Assets\Sound")
$oldId = Invoke-RelinkTrial $dir
$settings = Join-Path $profileDir 'folders.json'
ConvertTo-Json -InputObject @($trial) | Set-Content -LiteralPath $settings -Encoding utf8NoBOM
Invoke-RelinkSetup $installer
Test-RelinkUndo $dir $oldId
Write-Output 'Upgraded from v1.0.0-rc.1 and restored every original file'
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
if ($LASTEXITCODE -or $plan.updates -ne 31 -or $plan.manual -ne 5 -or -not $plan.simulationOnly) { throw 'Plan failed' }
& "$zip\relink-cli.exe" @moveArgs --apply 2>$null
if ($LASTEXITCODE -ne 1 -or (Get-RelinkSnapshot $trial) -cne $before) { throw 'Review required before moving' }
$newId = Invoke-RelinkTrial $dir
Test-RelinkUndo $zip $newId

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
if ($LASTEXITCODE -or !$repair.linksOnly -or $repair.updates -ne 31 -or $repair.manual -ne 5 -or
    $repair.projects.Count -ne 12 -or (Get-RelinkSnapshot $lost) -ceq $projectSnapshot) { throw 'Batch recovery failed' }
$remaining = & "$zip\relink-cli.exe" @findArgs | ConvertFrom-Json
if ($LASTEXITCODE -or @($remaining.files.links | Where-Object format -ne Blender).Count) { throw 'Unrepaired links' }
& "$zip\relink-cli.exe" --undo $repair.id
if ($LASTEXITCODE -or (Get-RelinkSnapshot $lost) -cne $projectSnapshot -or
    (Get-RelinkSnapshot $found) -cne $mediaSnapshot) { throw 'Recovery undo did not restore original files' }
Write-Output 'Recovered 31 links in 12 projects and restored all originals without moving media'
# Create a copy using the installed app after previewing with the ZIP.
$projectCopy = Join-Path $env:RUNNER_TEMP 'Verified project'
$collect = @('--collect', "$trial\Projects\index.html", '--to', $projectCopy, '--json')
$preview = & "$zip\relink-cli.exe" @collect | ConvertFrom-Json
if ($LASTEXITCODE -or $preview.files.Count -ne 4 -or $preview.verified -or (Test-Path $projectCopy)) { throw 'Copy preview failed' }
$copy = & "$dir\relink-cli.exe" @collect --apply --confirm $preview.confirmation | ConvertFrom-Json
if ($LASTEXITCODE -or !$copy.verified -or $copy.updatedLinks -ne 3 -or (Get-RelinkSnapshot $trial) -cne $before) { throw 'Package verification failed' }
$copied = & "$zip\relink-cli.exe" $projectCopy --root $projectCopy --json | ConvertFrom-Json
if ($LASTEXITCODE -or $copied.findings.Count -ne 3 -or $copied.outgoing.Count -or $false -in $copied.findings.exists) { throw 'Broken copied links' }
# Verify reuse across processes and safe index removal on the temporary account.
& "$dir\relink-cli.exe" --clear-index
if ($LASTEXITCODE) { throw 'Could not reset the search index' }
$indexed = & "$dir\relink-cli.exe" @moveArgs --index --json | ConvertFrom-Json
if ($LASTEXITCODE -or $indexed.updates -ne 31) { throw 'Could not create index' }
$repeat = & "$zip\relink-cli.exe" "$trial\Assets\Music" --root $trial --index
if ($LASTEXITCODE -or $repeat -notcontains 'Reused links from 15 unchanged files.') { throw 'Could not reuse index' }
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
