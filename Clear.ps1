[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$generatedDirectories = @(
    '.vs'
    'artifacts'
    'MauiSilkOpenGL\bin'
    'MauiSilkOpenGL\obj'
    'MauiSilkOpenGL\BundleArtifacts'
)

foreach ($relativePath in $generatedDirectories)
{
    $path = Join-Path $PSScriptRoot $relativePath
    if (-not (Test-Path -LiteralPath $path -PathType Container))
    {
        continue
    }

    $item = Get-Item -LiteralPath $path -Force
    if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint)
    {
        throw "Refusing to remove generated directory because it is a reparse point: $path"
    }

    Remove-Item -LiteralPath $path -Recurse -Force
    Write-Host "Removed $path"
}

$generatedFilePatterns = @(
    'net.petrjanousek.Easy3DLabyrinth.*.aab'
    'net.petrjanousek.Easy3DLabyrinth.*.apk'
    'net.petrjanousek.Easy3DLabyrinth.*.mapping.txt'
    'net.petrjanousek.Easy3DLabyrinth.*.symbols.zip'
    'Easy3DLabyrinth_*.msix'
    'Easy3DLabyrinth_*.cer'
)

foreach ($pattern in $generatedFilePatterns)
{
    Get-ChildItem -LiteralPath $PSScriptRoot -Filter $pattern -File |
        ForEach-Object {
            Remove-Item -LiteralPath $_.FullName -Force
            Write-Host "Removed $($_.FullName)"
        }
}
