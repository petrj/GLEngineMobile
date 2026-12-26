$ErrorActionPreference = 'Stop'

$scriptRoot = $PSScriptRoot
$framework = 'net11.0-windows10.0.19041.0'
$runtimeIdentifier = 'win10-x64'
$projectPath = Join-Path $scriptRoot 'MauiSilkOpenGL\MauiSilkOpenGL.csproj'
$projectDirectory = Split-Path -Path $projectPath -Parent
$packageBuildDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("Easy3DLabyrinth-MsixBuild-" + [guid]::NewGuid().ToString('N'))
$publisher = 'CN=Easy 3D Labyrinth'
$codeSigningEku = '1.3.6.1.5.5.7.3.3'

if ($env:OS -ne 'Windows_NT')
{
    throw 'This script creates the Windows MSIX package and must run on Windows.'
}

if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf))
{
    throw "MAUI project was not found: $projectPath"
}

$propertiesOutput = & dotnet msbuild $projectPath "-p:TargetFramework=$framework" '-p:Configuration=Release' '-getProperty:ApplicationId,ApplicationTitle,ApplicationDisplayVersion,ApplicationVersion'
if ($LASTEXITCODE -ne 0)
{
    throw "Could not read application properties from $projectPath."
}

$projectProperties = ($propertiesOutput -join [Environment]::NewLine) | ConvertFrom-Json
$applicationId = $projectProperties.Properties.ApplicationId
$applicationTitle = $projectProperties.Properties.ApplicationTitle
$applicationDisplayVersion = $projectProperties.Properties.ApplicationDisplayVersion
$applicationVersion = $projectProperties.Properties.ApplicationVersion
if ([string]::IsNullOrWhiteSpace($applicationId) -or
    [string]::IsNullOrWhiteSpace($applicationTitle) -or
    [string]::IsNullOrWhiteSpace($applicationDisplayVersion) -or
    [string]::IsNullOrWhiteSpace($applicationVersion))
{
    throw "ApplicationId, ApplicationTitle, or application version is missing from $projectPath."
}

$manifestPath = Join-Path $projectDirectory 'Platforms\Windows\Package.appxmanifest'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf))
{
    throw "Windows package manifest was not found: $manifestPath"
}

[xml]$manifest = Get-Content -LiteralPath $manifestPath
$manifestIdentity = $manifest.SelectSingleNode("/*[local-name()='Package']/*[local-name()='Identity']")
if ($null -eq $manifestIdentity -or $manifestIdentity.GetAttribute('Publisher') -ne $publisher)
{
    throw "Package publisher in $manifestPath must match the local signing certificate subject '$publisher'."
}

$certificate = Get-ChildItem -Path 'Cert:\CurrentUser\My' |
    Where-Object {
        $_.Subject -eq $publisher -and
        $_.Issuer -eq $publisher -and
        $_.HasPrivateKey -and
        $_.NotAfter -gt (Get-Date) -and
        ($_.EnhancedKeyUsageList | Where-Object { $_.ObjectId -eq $codeSigningEku })
    } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if ($null -eq $certificate)
{
    Write-Warning 'Creating a self-signed development certificate for this Windows user. It will be trusted only for local installation and is not for store distribution.'
    $certificate = New-SelfSignedCertificate `
        -Type Custom `
        -Subject $publisher `
        -KeyAlgorithm RSA `
        -KeyLength 2048 `
        -HashAlgorithm SHA256 `
        -KeyUsage DigitalSignature `
        -FriendlyName "$applicationTitle Local MSIX Development" `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -TextExtension @("2.5.29.37={text}$codeSigningEku") `
        -NotAfter (Get-Date).AddYears(3)
}

New-Item -ItemType Directory -Path $packageBuildDirectory -Force | Out-Null
try
{
    Write-Host "Building and signing a self-contained MSIX for $applicationTitle ($runtimeIdentifier)..."
    & dotnet publish $projectPath `
        --configuration Release `
        --framework $framework `
        "-p:RuntimeIdentifierOverride=$runtimeIdentifier" `
        '-p:WindowsPackageType=MSIX' `
        '-p:GenerateAppxPackageOnBuild=true' `
        '-p:AppxPackageSigningEnabled=true' `
        '-p:AppxBundle=Never' `
        '-p:WindowsAppSDKSelfContained=true' `
        "-p:PackageCertificateThumbprint=$($certificate.Thumbprint)" `
        "-p:AppxPackageDir=$packageBuildDirectory\"
    if ($LASTEXITCODE -ne 0)
    {
        throw "Windows MSIX publishing failed for $projectPath."
    }

    $installPackage = Get-ChildItem -LiteralPath $packageBuildDirectory -Filter '*.msix' -File -Recurse |
        Where-Object {
            $_.FullName -notmatch '[\\/]Dependencies[\\/]' -and
            $_.Name -notmatch '_scale-' -and
            $_.Name -match '_x64\.msix$'
        } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1

    if ($null -eq $installPackage)
    {
        throw "No installable x64 MSIX package was produced under $packageBuildDirectory."
    }

    $externalDependencies = @(
        Get-ChildItem -LiteralPath $packageBuildDirectory -File -Recurse |
            Where-Object {
                $_.FullName -match '[\\/]Dependencies[\\/]' -and
                $_.Extension -in @('.msix', '.appx')
            }
    )
    if ($externalDependencies.Count -gt 0)
    {
        throw 'The self-contained package still has external dependencies; refusing to create an incomplete two-file installer package.'
    }

    $packageVersionMatch = [regex]::Match($installPackage.BaseName, '_(?<version>\d+(?:\.\d+){1,3})_x64$')
    if (-not $packageVersionMatch.Success)
    {
        throw "Could not determine the package version from the generated MSIX name '$($installPackage.Name)'."
    }

    $distributionDirectory = $scriptRoot
    $distributionBaseName = "Easy3DLabyrinth_$($packageVersionMatch.Groups['version'].Value)"
    $msixPath = Join-Path $distributionDirectory "$distributionBaseName.msix"
    $certificatePath = Join-Path $distributionDirectory "$distributionBaseName.cer"
    Copy-Item -LiteralPath $installPackage.FullName -Destination $msixPath -Force
    Export-Certificate -Cert $certificate -FilePath $certificatePath -Force | Out-Null

    Write-Host 'Created the two-file Windows installation package:' -ForegroundColor Green
    Write-Host "  MSIX: $msixPath"
    Write-Host "  Public certificate: $certificatePath"
    Write-Warning 'Before installing on another PC, import the .cer into that user''s Trusted People and Trusted Root stores. This self-signed certificate is for local sideloading, not Microsoft Store distribution.'
}
finally
{
    if (Test-Path -LiteralPath $packageBuildDirectory -PathType Container)
    {
        Remove-Item -LiteralPath $packageBuildDirectory -Recurse -Force
    }
}
