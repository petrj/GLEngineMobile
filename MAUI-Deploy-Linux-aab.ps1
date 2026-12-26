#Requires -Version 7.0

[CmdletBinding()]
param ()

$ErrorActionPreference = 'Stop'

$scriptRoot = $PSScriptRoot
$framework = 'net11.0-android'
$projectPath = Join-Path $scriptRoot 'MauiSilkOpenGL/MauiSilkOpenGL.csproj'
$projectDirectory = Split-Path -Path $projectPath -Parent

if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf))
{
    throw "MAUI project was not found: $projectPath"
}

$dotnetPath = $env:DOTNET_CLI
if ([string]::IsNullOrWhiteSpace($dotnetPath) -and (Test-Path -LiteralPath '/usr/bin/dotnet' -PathType Leaf))
{
    $dotnetPath = '/usr/bin/dotnet'
}
if ([string]::IsNullOrWhiteSpace($dotnetPath))
{
    $dotnetCommand = Get-Command dotnet -ErrorAction Stop
    $dotnetPath = $dotnetCommand.Source
}
if (-not (Test-Path -LiteralPath $dotnetPath -PathType Leaf))
{
    throw "The .NET CLI was not found: $dotnetPath"
}

$sdkVersionOutput = & $dotnetPath --version
if ($LASTEXITCODE -ne 0)
{
    throw "Could not determine the SDK version using $dotnetPath."
}

$sdkVersion = $null
if (-not [version]::TryParse(($sdkVersionOutput -join '').Trim(), [ref]$sdkVersion) -or $sdkVersion.Major -lt 11)
{
    throw ".NET SDK 11 or later is required. '$dotnetPath' selected '$($sdkVersionOutput -join '')'."
}

$workloadOutput = & $dotnetPath workload list
if ($LASTEXITCODE -ne 0 -or ($workloadOutput -join "`n") -notmatch '(?m)^\s*maui-android\s')
{
    throw "The maui-android workload is required. Install it with: $dotnetPath workload install maui-android"
}

$javaCandidates = @($env:JAVA_HOME, '/usr/lib/jvm/java-21-openjdk-amd64') |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
$javaHome = $javaCandidates |
    Where-Object {
        (Test-Path -LiteralPath (Join-Path $_ 'release') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $_ 'bin/java') -PathType Leaf) -and
        (Test-Path -LiteralPath (Join-Path $_ 'bin/jarsigner') -PathType Leaf)
    } |
    Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($javaHome))
{
    throw 'A JDK with java and jarsigner was not found. Set JAVA_HOME to its installation directory.'
}

$androidSdkCandidates = @($env:ANDROID_SDK_ROOT, $env:ANDROID_HOME, (Join-Path $HOME 'Android/Sdk')) |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
$androidSdkDirectory = $androidSdkCandidates |
    Where-Object { Test-Path -LiteralPath $_ -PathType Container } |
    Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($androidSdkDirectory))
{
    throw 'The Android SDK was not found. Set ANDROID_SDK_ROOT or ANDROID_HOME.'
}

$keystorePath = $env:ANDROID_KEYSTORE_PATH
if ([string]::IsNullOrWhiteSpace($keystorePath))
{
    $keystorePath = Join-Path $HOME 'PJsAndroidKeyStore/PJsAndroidKeyStore.keystore'
}
if (-not (Test-Path -LiteralPath $keystorePath -PathType Leaf))
{
    throw "Signing keystore was not found: $keystorePath. Set ANDROID_KEYSTORE_PATH to your existing Google Play upload keystore."
}

$keyAlias = $env:ANDROID_KEYSTORE_ALIAS
if ([string]::IsNullOrWhiteSpace($keyAlias))
{
    $keyAlias = 'PJsAndroidKeyStore'
}

$moduleLoaderPath = Join-Path $scriptRoot 'MAUI-Deploy-LoadBuildModule.ps1'
if (-not (Test-Path -LiteralPath $moduleLoaderPath -PathType Leaf))
{
    throw "Build module loader was not found: $moduleLoaderPath"
}

& $moduleLoaderPath -DotNetPath $dotnetPath

$projectPropertiesOutput = & $dotnetPath msbuild $projectPath "-p:TargetFramework=$framework" '-p:Configuration=Release' '-getProperty:ApplicationId,ApplicationDisplayVersion,ApplicationVersion'
if ($LASTEXITCODE -ne 0)
{
    throw "Could not read application properties from $projectPath."
}

$projectProperties = ($projectPropertiesOutput -join [Environment]::NewLine) | ConvertFrom-Json
$applicationId = $projectProperties.Properties.ApplicationId
$displayVersion = $projectProperties.Properties.ApplicationDisplayVersion
$applicationVersion = $projectProperties.Properties.ApplicationVersion
if ([string]::IsNullOrWhiteSpace($applicationId) -or
    [string]::IsNullOrWhiteSpace($displayVersion) -or
    [string]::IsNullOrWhiteSpace($applicationVersion))
{
    throw "ApplicationId or application version is missing from $projectPath."
}

$storePassword = $env:ANDROID_STORE_PASSWORD
if ([string]::IsNullOrWhiteSpace($storePassword))
{
    $storePassword = $env:PJsAndroidStore
}
$storePassword = Get-SecureStringFromUserInput `
    -Message 'Enter password to Android store:' `
    -EnvironmentVariable $storePassword

$keyPassword = $env:ANDROID_KEY_PASSWORD
if ([string]::IsNullOrWhiteSpace($keyPassword))
{
    $keyPassword = $storePassword
}

$previousStorePassword = $env:AndroidSigningStorePass
$previousKeyPassword = $env:AndroidSigningKeyPass
$env:AndroidSigningStorePass = $storePassword
$env:AndroidSigningKeyPass = $keyPassword

try
{
    Write-Host "Publishing signed Google Play AAB for $applicationId ($displayVersion, version $applicationVersion)..."
    Write-Host "Using .NET SDK $sdkVersion, JDK at $javaHome, and Android SDK at $androidSdkDirectory."

    & $dotnetPath publish $projectPath `
        --configuration Release `
        --framework $framework `
        "-p:AndroidPackageFormats=aab" `
        '-p:AndroidBuildApplicationPackage=true' `
        '-p:AndroidKeyStore=true' `
        "-p:AndroidSigningKeyStore=$keystorePath" `
        "-p:AndroidSigningKeyAlias=$keyAlias" `
        '-p:AndroidLinkTool=r8' `
        '-p:AndroidR8ObfuscationMode=private-members' `
        '-p:AndroidCreateProguardMappingFile=true' `
        "-p:AndroidSdkDirectory=$androidSdkDirectory" `
        "-p:JavaSdkDirectory=$javaHome"
    if ($LASTEXITCODE -ne 0)
    {
        throw 'Android Release publishing failed.'
    }

    $releaseOutputDirectory = Join-Path $projectDirectory "bin/Release/$framework"
    $jarSignerPath = Join-Path $javaHome 'bin/jarsigner'
    $signedBundle = $null
    $bundleCandidates = @(
        Get-ChildItem -LiteralPath $releaseOutputDirectory -Filter "$applicationId*.aab" -File -Recurse |
            Sort-Object LastWriteTimeUtc -Descending
    )

    foreach ($candidate in $bundleCandidates)
    {
        $verificationOutput = & $jarSignerPath -verify $candidate.FullName 2>&1
        $verificationText = $verificationOutput -join "`n"
        if ($LASTEXITCODE -eq 0 -and $verificationText -match '(?i)jar verified\.')
        {
            $signedBundle = $candidate
            break
        }
    }

    if ($null -eq $signedBundle)
    {
        throw "No valid signed AAB was found under $releaseOutputDirectory. Checked $($bundleCandidates.Count) bundle candidate(s)."
    }

    $jarPath = Join-Path $javaHome 'bin/jar'
    $bundleEntries = & $jarPath tf $signedBundle.FullName
    if ($LASTEXITCODE -ne 0 -or
        $bundleEntries -notcontains 'BundleConfig.pb' -or
        $bundleEntries -notcontains 'base/manifest/AndroidManifest.xml')
    {
        throw "The signed output is not a valid Android App Bundle: $($signedBundle.FullName)"
    }

    $artifactDirectory = Join-Path $scriptRoot 'artifacts/google-play'
    New-Item -ItemType Directory -Path $artifactDirectory -Force | Out-Null
    $artifactBaseName = "$applicationId-$displayVersion-$applicationVersion"
    $artifactPath = Join-Path $artifactDirectory "$artifactBaseName.aab"
    Copy-Item -LiteralPath $signedBundle.FullName -Destination $artifactPath -Force

    $mappingPath = Join-Path $releaseOutputDirectory 'mapping.txt'
    if (-not (Test-Path -LiteralPath $mappingPath -PathType Leaf))
    {
        throw "R8 mapping file was not generated: $mappingPath"
    }

    $mappingArtifactPath = Join-Path $artifactDirectory "$artifactBaseName.mapping.txt"
    Copy-Item -LiteralPath $mappingPath -Destination $mappingArtifactPath -Force

    $bundleToolCandidates = @()
    $platformToolsPath = Join-Path $androidSdkDirectory 'platform-tools'
    if (Test-Path -LiteralPath $platformToolsPath -PathType Container)
    {
        $bundleToolCandidates += Get-ChildItem -LiteralPath $platformToolsPath -Filter 'bundletool*.jar' -File
    }

    $dotnetInfoOutput = & $dotnetPath --info
    if ($LASTEXITCODE -ne 0)
    {
        throw "Could not determine the .NET installation path using $dotnetPath."
    }

    $dotnetRoots = @($env:DOTNET_ROOT)
    $basePathMatch = [regex]::Match(($dotnetInfoOutput -join "`n"), '(?m)^\s*Base Path:\s*(.+)$')
    if ($basePathMatch.Success)
    {
        $sdkDirectory = Split-Path -Path $basePathMatch.Groups[1].Value.Trim() -Parent
        $dotnetRoots += Split-Path -Path $sdkDirectory -Parent
    }

    foreach ($dotnetRoot in ($dotnetRoots | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique))
    {
        $androidPackRoot = Join-Path $dotnetRoot 'packs/Microsoft.Android.Sdk.Linux'
        if (-not (Test-Path -LiteralPath $androidPackRoot -PathType Container))
        {
            continue
        }

        foreach ($androidPack in (Get-ChildItem -LiteralPath $androidPackRoot -Directory | Sort-Object { [version]$_.Name } -Descending))
        {
            $bundleToolPath = Join-Path $androidPack.FullName 'tools/bundletool.jar'
            if (Test-Path -LiteralPath $bundleToolPath -PathType Leaf)
            {
                $bundleToolCandidates += Get-Item -LiteralPath $bundleToolPath
            }
        }
    }

    $bundleTool = $bundleToolCandidates | Select-Object -First 1
    if ($null -eq $bundleTool)
    {
        throw 'bundletool was not found in the Android SDK or installed .NET Android workload.'
    }

    $buildToolsDirectory = Join-Path $androidSdkDirectory 'build-tools'
    if (-not (Test-Path -LiteralPath $buildToolsDirectory -PathType Container))
    {
        throw "Android build-tools were not found under $androidSdkDirectory."
    }

    $androidBuildTools = Get-ChildItem -LiteralPath $buildToolsDirectory -Directory |
        Where-Object {
            $version = $null
            [version]::TryParse($_.Name, [ref]$version) -and
                (Test-Path -LiteralPath (Join-Path $_.FullName 'aapt2') -PathType Leaf) -and
                (Test-Path -LiteralPath (Join-Path $_.FullName 'apksigner') -PathType Leaf)
        } |
        Sort-Object { [version]$_.Name } -Descending |
        Select-Object -First 1
    if ($null -eq $androidBuildTools)
    {
        throw "Android build-tools containing aapt2 and apksigner were not found under $buildToolsDirectory."
    }

    $aapt2Path = Join-Path $androidBuildTools.FullName 'aapt2'
    $apkSignerPath = Join-Path $androidBuildTools.FullName 'apksigner'
    $javaPath = Join-Path $javaHome 'bin/java'

    $conversionDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("Easy3DLabyrinth-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $conversionDirectory | Out-Null
    try
    {
        [System.IO.File]::SetUnixFileMode(
            $conversionDirectory,
            [System.IO.UnixFileMode]::UserRead -bor
                [System.IO.UnixFileMode]::UserWrite -bor
                [System.IO.UnixFileMode]::UserExecute
        )

        $storePasswordFile = Join-Path $conversionDirectory 'store-password'
        $keyPasswordFile = Join-Path $conversionDirectory 'key-password'
        $utf8WithoutBom = [System.Text.UTF8Encoding]::new($false)
        [System.IO.File]::WriteAllText($storePasswordFile, "$storePassword`n", $utf8WithoutBom)
        [System.IO.File]::WriteAllText($keyPasswordFile, "$keyPassword`n", $utf8WithoutBom)
        $privateFileMode = [System.IO.UnixFileMode]::UserRead -bor [System.IO.UnixFileMode]::UserWrite
        [System.IO.File]::SetUnixFileMode($storePasswordFile, $privateFileMode)
        [System.IO.File]::SetUnixFileMode($keyPasswordFile, $privateFileMode)

        $apkSetPath = Join-Path $conversionDirectory 'universal.apks'
        Write-Host "Creating universal APK from $($signedBundle.Name)..."
        $bundleToolOutput = & $javaPath `
            -jar $bundleTool.FullName `
            build-apks `
            "--bundle=$($signedBundle.FullName)" `
            "--output=$apkSetPath" `
            '--mode=universal' `
            "--aapt2=$aapt2Path" `
            "--ks=$keystorePath" `
            "--ks-key-alias=$keyAlias" `
            "--ks-pass=file:$storePasswordFile" `
            "--key-pass=file:$keyPasswordFile" 2>&1
        $bundleToolExitCode = $LASTEXITCODE
        if ($bundleToolExitCode -ne 0)
        {
            throw "bundletool failed to create the universal APK (exit code $bundleToolExitCode):`n$($bundleToolOutput -join "`n")"
        }
        if (-not (Test-Path -LiteralPath $apkSetPath -PathType Leaf))
        {
            throw "bundletool succeeded but did not create the APK set: $apkSetPath"
        }

        $apkSet = [System.IO.Compression.ZipFile]::OpenRead($apkSetPath)
        try
        {
            $universalApkEntry = $apkSet.GetEntry('universal.apk')
            if ($null -eq $universalApkEntry)
            {
                throw "The bundletool APK set does not contain universal.apk: $apkSetPath"
            }

            $universalApkPath = Join-Path $conversionDirectory "$applicationId.apk"
            $entryStream = $universalApkEntry.Open()
            $apkStream = [System.IO.File]::Open(
                $universalApkPath,
                [System.IO.FileMode]::CreateNew,
                [System.IO.FileAccess]::Write,
                [System.IO.FileShare]::None
            )
            try
            {
                $entryStream.CopyTo($apkStream)
            }
            finally
            {
                $apkStream.Dispose()
                $entryStream.Dispose()
            }
        }
        finally
        {
            $apkSet.Dispose()
        }

        $apkVerificationOutput = & $apkSignerPath verify --verbose $universalApkPath 2>&1
        if ($LASTEXITCODE -ne 0)
        {
            throw "The generated universal APK failed signature verification:`n$($apkVerificationOutput -join "`n")"
        }

        $apkArtifactPath = Join-Path $artifactDirectory "$artifactBaseName.apk"
        Copy-Item -LiteralPath $universalApkPath -Destination $apkArtifactPath -Force
    }
    finally
    {
        if (Test-Path -LiteralPath $conversionDirectory -PathType Container)
        {
            Remove-Item -LiteralPath $conversionDirectory -Recurse -Force
        }
    }

    $nativeDebugSymbolsPath = Join-Path $artifactDirectory "$artifactBaseName.symbols.zip"
    New-GooglePlayNativeDebugSymbols -AppBundle $signedBundle -OutputPath $nativeDebugSymbolsPath
    if (-not (Test-Path -LiteralPath $nativeDebugSymbolsPath -PathType Leaf))
    {
        throw "Native debug symbols were not created: $nativeDebugSymbolsPath"
    }

    $sha256 = (Get-FileHash -LiteralPath $artifactPath -Algorithm SHA256).Hash
    Write-Host 'Google Play bundle created and signature verified:' -ForegroundColor Green
    Write-Host "  AAB: $artifactPath"
    Write-Host "  APK: $apkArtifactPath"
    Write-Host "  R8 mapping: $mappingArtifactPath"
    Write-Host "  Native debug symbols: $nativeDebugSymbolsPath"
    Write-Host "  SHA-256: $sha256"
    Write-Host 'Upload the AAB to Play Console App Bundle Explorer to confirm its optimization scores.'
}
finally
{
    $env:AndroidSigningStorePass = $previousStorePassword
    $env:AndroidSigningKeyPass = $previousKeyPassword
    $storePassword = $null
    $keyPassword = $null
}
