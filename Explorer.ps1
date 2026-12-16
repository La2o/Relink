# Run from the portable build. Only this user's Explorer menu is affected.
[CmdletBinding(SupportsShouldProcess)]
param([switch]$Remove)

$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'Relink.exe'
if (-not $Remove -and -not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    throw 'Run this script beside the published Relink.exe.'
}
$classes = [Microsoft.Win32.Registry]::CurrentUser
foreach ($kind in '*','Directory') {
    $path = "Software\Classes\$kind\shell\La2o.Relink.Inspect"
    if ($Remove) {
        if ($PSCmdlet.ShouldProcess("HKCU\$path", 'Remove Relink menu')) {
            $classes.DeleteSubKeyTree($path, $false)
        }
    } elseif ($PSCmdlet.ShouldProcess("HKCU\$path", 'Add What depends on this?')) {
        $key = $classes.CreateSubKey($path)
        try {
            $key.SetValue('', 'What depends on this?')
            $key.SetValue('Icon', '"' + $exe + '",0')
            $key.SetValue('MultiSelectModel', 'Single')
            $command = $key.CreateSubKey('command')
            try { $command.SetValue('', '"' + $exe + '" "%1"') }
            finally { $command.Dispose() }
        } finally { $key.Dispose() }
    }
}
