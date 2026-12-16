# Build a portable Windows x64 preview with the runtime included.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version
    # Never package stale files, modified samples or user output from an older portable build.
    $out = Join-Path $PSScriptRoot ("artifacts\stage\" + [guid]::NewGuid().ToString('N'))
    $zip = Join-Path $PSScriptRoot 'artifacts\Relink-Windows-x64.zip'
    foreach ($project in 'Relink.Desktop','Relink.Cli') {
        dotnet publish "src/$project" -c Release -r win-x64 --self-contained true -o $out -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None
        if ($LASTEXITCODE) { throw "Publishing $project failed." }
    }
    Copy-Item -Path 'README.md','LICENSE.md','CLA.md','CONTRIBUTING.md','COMMERCIAL.md','third-party','docs' -Destination $out -Recurse -Force
    $assets = Get-Content 'src/Relink.Desktop/obj/project.assets.json' -Raw | ConvertFrom-Json -AsHashtable
    $packages = $assets.packageFolders.Keys | Select-Object -First 1
    foreach ($package in $assets.libraries.Keys + $assets.targets.'net10.0/win-x64'.Keys | Sort-Object -Unique) {
        if ($package -notmatch '^(Avalonia.Angle.Windows.Natives|Microsoft.NETCore.App.Runtime.win-x64|SkiaSharp.NativeAssets.Win32|HarfBuzzSharp.NativeAssets.Win32)/') { continue }
        $dir = Join-Path $packages $package
        $prefix = $package.Split('/')[0]
        Get-ChildItem -LiteralPath $dir -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)' | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $out "third-party/$prefix-$($_.Name)")
        }
    }
    if (-not (Test-Path "$out/third-party/Microsoft.NETCore.App.Runtime.win-x64-LICENSE.TXT")) {
        $runtime = $assets.project.frameworks.'net10.0'.downloadDependencies | Where-Object name -eq 'Microsoft.NETCore.App.Runtime.win-x64'
        $runtimeVersion = $runtime.version.Trim('[',']').Split(',')[0]
        foreach ($file in 'LICENSE.TXT','THIRD-PARTY-NOTICES.TXT') {
            Copy-Item (Join-Path $packages "microsoft.netcore.app.runtime.win-x64/$runtimeVersion/$file") "$out/third-party/dotnet-$file"
        }
    }
    if (-not (Test-Path "$out/Examples/Projects/Trailer.prproj")) { throw 'Sample workspace missing.' }
    Compress-Archive -Path "$out\*" -DestinationPath $zip -Force
    & ./packaging/windows/build.ps1 -Payload $out -Version $version
    if ((Get-Item artifacts/Relink-Windows-x64-Setup.exe).VersionInfo.ProductVersion -ne $version) {
        throw 'Setup version does not match Relink.'
    }
    $digests = foreach ($file in 'Relink-Windows-x64-Setup.exe','Relink-Windows-x64.zip') {
        (Get-FileHash "artifacts/$file" -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $file
    }
    Set-Content artifacts/SHA256SUMS.txt $digests -Encoding ascii
    Write-Output $digests
    Write-Output "Portable build $out"
} finally {
    Pop-Location
}
