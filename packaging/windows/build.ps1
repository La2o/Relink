param([Parameter(Mandatory)][string]$Payload, [Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+(-rc\.\d+)?$') { throw 'Expected x.y.z or x.y.z-rc.n version' }
$numericVersion = $Version.Split('-')[0]
$compiler = (Get-Command makensis.exe -ErrorAction SilentlyContinue).Source
if (-not $compiler) {
    $archive = 'artifacts/nsis.zip'
    if (-not (Test-Path -LiteralPath $archive)) {
        Invoke-WebRequest 'https://github.com/tauri-apps/binary-releases/releases/download/nsis-3.13/nsis-3.13.zip' -OutFile $archive -MaximumRetryCount 3
    }
    if ((Get-FileHash -LiteralPath $archive).Hash -ne 'BA63DFFC4410EE89193E1CB5A41989991BD77C61068DA17E3156D136B7B0B3D8') {
        throw 'Unexpected compiler checksum'
    }
    Expand-Archive -LiteralPath $archive -DestinationPath artifacts/nsis-tools -Force
    $compiler = 'artifacts/nsis-tools/nsis-3.13/makensis.exe'
}
# Only uninstall the exact paths included in this build. Leave user data and history alone.
$manifest = Join-Path $PWD 'artifacts/remove.nsh'
$commands = foreach ($item in Get-ChildItem -LiteralPath $Payload -Recurse -File) {
    $relative = [IO.Path]::GetRelativePath($Payload, $item.FullName)
    if ($relative -match '["$*?]') { throw "Unsupported package path $relative" }
    'Delete "$INSTDIR\' + $relative + '"'
}
$commands += 'IfErrors removalFailed'
$commands += foreach ($item in Get-ChildItem -LiteralPath $Payload -Recurse -Directory | Sort-Object FullName -Descending) {
    'RMDir "$INSTDIR\' + [IO.Path]::GetRelativePath($Payload, $item.FullName) + '"'
}
$commands += 'ClearErrors'
$commands += 'removalFailed:'
Set-Content -LiteralPath $manifest -Value $commands -Encoding utf8BOM
& $compiler /V2 /WX "/DVERSION=$Version" "/DNUMERICVERSION=$numericVersion" "/DPAYLOAD=$Payload" "/DREMOVE_LIST=$manifest" packaging/windows/setup.nsi
if ($LASTEXITCODE) { throw 'Failed to compile Relink setup.' }
