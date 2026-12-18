$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Numerics

$sourcePath = Join-Path $PSScriptRoot "..\enterprise.xml"
$outputPath = Join-Path $PSScriptRoot "..\MauiSilkOpenGL\Resources\Raw\SpaceTextures\enterprise.mesh"
$document = [xml](Get-Content $sourcePath -Raw)
$polygons = @($document.obj.polygon)
$allPoints = @(
    foreach ($polygon in $polygons) {
        foreach ($point in $polygon.point) {
            [System.Numerics.Vector3]::new(
                [float]::Parse($point.x, [Globalization.CultureInfo]::InvariantCulture),
                [float]::Parse($point.y, [Globalization.CultureInfo]::InvariantCulture),
                [float]::Parse($point.z, [Globalization.CultureInfo]::InvariantCulture))
        }
    }
)

if ($allPoints.Count -eq 0) {
    throw "The Enterprise XML contains no points."
}

$minX = ($allPoints | Measure-Object X -Minimum).Minimum
$maxX = ($allPoints | Measure-Object X -Maximum).Maximum
$minZ = ($allPoints | Measure-Object Z -Minimum).Minimum
$maxZ = ($allPoints | Measure-Object Z -Maximum).Maximum
$positions = [System.Collections.Generic.List[System.Numerics.Vector3]]::new()
$textureCoordinates = [System.Collections.Generic.List[System.Numerics.Vector2]]::new()
$positionIndices = @{}
$faces = [System.Collections.Generic.List[string]]::new()
$culture = [Globalization.CultureInfo]::InvariantCulture

foreach ($polygon in $polygons) {
    $points = [System.Collections.Generic.List[System.Numerics.Vector3]]::new()
    foreach ($point in $polygon.point) {
        $position = [System.Numerics.Vector3]::new(
            [float]::Parse($point.x, $culture),
            [float]::Parse($point.y, $culture),
            [float]::Parse($point.z, $culture))
        if ($points.Count -eq 0 -or $points[$points.Count - 1] -ne $position) {
            $points.Add($position)
        }
    }

    if ($points.Count -gt 1 -and $points[0] -eq $points[$points.Count - 1]) {
        $points.RemoveAt($points.Count - 1)
    }

    for ($i = 1; $i -lt $points.Count - 1; $i++) {
        $a = $points[0]
        $b = $points[$i]
        $c = $points[$i + 1]
        if ([System.Numerics.Vector3]::Cross($b - $a, $c - $a).LengthSquared() -lt 0.000001) {
            continue
        }

        $face = [System.Collections.Generic.List[string]]::new()
        foreach ($vertex in @($a, $b, $c)) {
            $key = "{0:R},{1:R},{2:R}" -f $vertex.X, $vertex.Y, $vertex.Z
            if (-not $positionIndices.ContainsKey($key)) {
                $positionIndices[$key] = $positions.Count + 1
                $positions.Add($vertex)
                $u = if ($maxX -gt $minX) { ($vertex.X - $minX) / ($maxX - $minX) } else { 0 }
                $v = if ($maxZ -gt $minZ) { ($vertex.Z - $minZ) / ($maxZ - $minZ) } else { 0 }
                $textureCoordinates.Add([System.Numerics.Vector2]::new($u, $v))
            }

            $index = $positionIndices[$key]
            $face.Add("$index/$index")
        }

        $faces.Add("f $($face -join ' ')")
    }
}

$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add("# Triangulated from MAUI/enterprise.xml by Tools/ConvertEnterpriseXml.ps1 (Wavefront mesh data)")
$lines.Add("o Enterprise")
foreach ($position in $positions) {
    $lines.Add("v $($position.X.ToString('R', $culture)) $($position.Y.ToString('R', $culture)) $($position.Z.ToString('R', $culture))")
}
foreach ($coordinate in $textureCoordinates) {
    $lines.Add("vt $($coordinate.X.ToString('R', $culture)) $($coordinate.Y.ToString('R', $culture))")
}
foreach ($face in $faces) {
    $lines.Add($face)
}

Set-Content -Path $outputPath -Value $lines -Encoding utf8
Write-Output "Wrote $($positions.Count) vertices and $($faces.Count) triangles to $outputPath"
