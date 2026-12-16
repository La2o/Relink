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
Test-RelinkRemoval

$prior = Join-Path $env:RUNNER_TEMP 'Relink-0.3.0.exe'
Invoke-WebRequest 'https://github.com/La2o/Relink/releases/download/v0.3.0/Relink-Windows-x64-Setup.exe' -OutFile $prior -MaximumRetryCount 3
if ((Get-FileHash -LiteralPath $prior).Hash -ne '5aacc2a9f46cd1aa20597f89f3c2f2365fa41ef68f59ab1d76460204bd55e47f') {
    throw 'Wrong v0.3.0 installer checksum'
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
Write-Output 'Upgraded from v0.3.0 and restored every original file'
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
