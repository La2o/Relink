# Only operate inside an empty Windows GitHub Actions runner.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_OS -ne 'Windows') { throw 'CI only' }
$dir = Join-Path $env:LOCALAPPDATA 'Programs\Relink'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Relink.lnk'
$arp = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\La2o.Relink'
$menus = foreach ($kind in '*','Directory') { "HKCU:\Software\Classes\$kind\shell\La2o.Relink.Inspect" }
$owned = @($dir, $shortcut, $arp) + $menus
foreach ($item in $owned) {
    if (Test-Path -LiteralPath $item) { throw "Existing installation at $item" }
}
function Invoke-RelinkSetup([string]$File) {
    $result = Start-Process -FilePath $File -ArgumentList '/S' -WindowStyle Hidden -Wait -PassThru
    if ($result.ExitCode -ne 0) { throw "Setup exited with code $($result.ExitCode)" }
}
$installer = (Resolve-Path 'artifacts/Relink-Windows-x64-Setup.exe').Path
Invoke-RelinkSetup $installer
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
# Exercise the packaged CLI and desktop in the disposable user profile.
$trial = Join-Path $env:RUNNER_TEMP 'trial with spaces'
Copy-Item -LiteralPath "$dir\Examples" -Destination $trial -Recurse
$receipt = & "$dir\relink-cli.exe" "$trial\Assets\Music" --root $trial --to "$trial\Assets\Sound" --apply --allow-review --json | ConvertFrom-Json
if ($LASTEXITCODE -or $receipt.updates -ne 31 -or $receipt.projects.Count -ne 12) { throw 'Unexpected repair result' }
& "$dir\relink-cli.exe" --undo $receipt.id
if ($LASTEXITCODE -or -not (Test-Path "$trial\Assets\Music")) { throw 'Undo failed' }
$app = Start-Process -FilePath "$dir\Relink.exe" -WindowStyle Hidden -PassThru
Start-Sleep -Seconds 6
if ($app.HasExited) { throw "Relink closed on startup with $($app.ExitCode)" }
$app.Kill()
if (-not $app.WaitForExit(10000)) { throw 'Relink did not close' }
foreach ($enabled in 0,1) {
    Set-ItemProperty -LiteralPath $arp -Name ExplorerMenus -Value $enabled
    Invoke-RelinkSetup $installer
    foreach ($menu in $menus) {
        if ((Test-Path -LiteralPath $menu) -ne [bool]$enabled) { throw 'Explorer preference was lost' }
    }
}
Invoke-RelinkSetup "$dir\Uninstall.exe"
foreach ($item in $owned) {
    if (Test-Path -LiteralPath $item) { throw "Uninstall left behind $item" }
}
if (-not (Test-Path "$env:LOCALAPPDATA\Relink\History\$($receipt.id)\receipt.json")) { throw 'Lost undo history' }
