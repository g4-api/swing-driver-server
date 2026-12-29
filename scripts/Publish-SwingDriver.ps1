<#
.SYNOPSIS
    Publishes the Swing driver, the inspector and the simulator for this system, and packs each one.

.DESCRIPTION
    Publishes for the system and the processor that run the script, because the agent brings a small Java runtime
    that only the system itself can build. The driver needs the .NET 10 runtime on the target machine and no Java. The
    inspector needs nothing, because it brings its own driver together with .NET. The simulator is one jar for every
    system and needs Java 8 or newer, so only Windows packs it.

    Windows gets zip files. Linux and Mac get tar.gz files, because a zip file loses the mark that makes a file a
    program. Every package contains the licence and the third-party notices.

    The script writes only below artifacts/publish and artifacts/packages, and empties these two folders first. It also
    installs the tools of the inspector into its own node_modules folder.

.PARAMETER Version
    The version in the names of the packages. Defaults to 0.0.0.0, which marks a local build.

.PARAMETER Configuration
    The build configuration.

.EXAMPLE
    ./scripts/Publish-SwingDriver.ps1

    Writes the packages for this system to artifacts/packages.

.INPUTS
    None. The script does not read pipeline input.

.OUTPUTS
    System.IO.FileInfo. One object per package.

.NOTES
    Runs on Windows PowerShell 5.1 and on pwsh, and needs Node.js 22 or newer. Run Build-SwingAgent.ps1 first.
#>
#Requires -Version 5.1
[CmdletBinding(PositionalBinding = $false)]
param(
    [Parameter()]
    [ValidatePattern('^\d+(\.\d+){3}$')]
    [string]$Version = '0.0.0.0',

    [Parameter()]
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

Set-StrictMode -Version 3.0

# A failed step must stop the script, so an incomplete folder is never packed.
$ErrorActionPreference = 'Stop'

function Get-RuntimeIdentifier {
    <#
    .SYNOPSIS
        Returns the name that .NET gives to this system and its processor, such as linux-arm64.
    #>
    [CmdletBinding()]
    [OutputType([string])]
    param()

    $information = [System.Runtime.InteropServices.RuntimeInformation]
    $platforms = [ordered]@{
        win = [System.Runtime.InteropServices.OSPlatform]::Windows
        linux = [System.Runtime.InteropServices.OSPlatform]::Linux
        osx = [System.Runtime.InteropServices.OSPlatform]::OSX
    }
    $architecture = $information::OSArchitecture.ToString().ToLowerInvariant()

    foreach ($name in $platforms.Keys) {
        if ($information::IsOSPlatform($platforms[$name])) {
            return "$name-$architecture"
        }
    }

    $message = 'This system is not supported. Use Windows, Linux or macOS.'
    throw [System.PlatformNotSupportedException]::new($message)
}

function Invoke-NativeTool {
    <#
    .SYNOPSIS
        Runs a program and stops the script when it fails.

    .PARAMETER Path
        The program.

    .PARAMETER ArgumentList
        The arguments.
    #>
    [CmdletBinding()]
    [OutputType([void])]
    param(
        [Parameter(Mandatory)]
        [string]$Path,

        [Parameter(Mandatory)]
        [string[]]$ArgumentList
    )

    & $Path @ArgumentList | Out-Host

    if ($LASTEXITCODE -ne 0) {
        $message = "'$Path' failed with exit code $LASTEXITCODE."
        throw [System.InvalidOperationException]::new($message)
    }
}

function New-Package {
    <#
    .SYNOPSIS
        Adds the licences to a published folder and packs its content.

    .PARAMETER Path
        The folder.

    .PARAMETER Name
        The name of the package without its extension.
    #>
    [CmdletBinding(SupportsShouldProcess)]
    [OutputType([System.IO.FileInfo])]
    param(
        [Parameter(Mandatory)]
        [string]$Path,

        [Parameter(Mandatory)]
        [string]$Name
    )

    if (-not $PSCmdlet.ShouldProcess($Name, 'Pack')) {
        return
    }

    # The licences ask for their text next to every copy. The .NET packages do not bring theirs, so the repository does.
    foreach ($noticeName in @('LICENSE', 'THIRD-PARTY-NOTICES.md', 'licenses')) {
        $noticePath = Join-Path -Path $rootPath -ChildPath $noticeName
        Copy-Item -LiteralPath $noticePath -Destination $Path -Recurse -Force
    }

    if ($runtimeIdentifier.StartsWith('win-')) {
        # This class is much faster than Compress-Archive for the thousands of files of the inspector.
        Add-Type -AssemblyName 'System.IO.Compression.FileSystem'
        $packagePath = Join-Path -Path $packagesPath -ChildPath "$Name.zip"
        [System.IO.Compression.ZipFile]::CreateFromDirectory($Path, $packagePath)
    }
    else {
        $packagePath = Join-Path -Path $packagesPath -ChildPath "$Name.tar.gz"
        Invoke-NativeTool -Path 'tar' -ArgumentList @('-czf', $packagePath, '-C', $Path, '.')
    }

    Get-Item -LiteralPath $packagePath
}

$rootPath = Split-Path -Path $PSScriptRoot -Parent
$artifactsPath = Join-Path -Path $rootPath -ChildPath 'artifacts'
$agentPath = Join-Path -Path $artifactsPath -ChildPath 'agent'
$simulatorPath = Join-Path -Path $artifactsPath -ChildPath 'simulator/swing-simulator.jar'
$publishPath = Join-Path -Path $artifactsPath -ChildPath 'publish'
$packagesPath = Join-Path -Path $artifactsPath -ChildPath 'packages'
$inspectorPath = Join-Path -Path $rootPath -ChildPath 'src/swing-inspector'
$runtimeIdentifier = Get-RuntimeIdentifier

# npm is a script on Windows, and PowerShell finds only the full name in every version.
$programSuffix = ''
$scriptSuffix = ''

if ($runtimeIdentifier.StartsWith('win-')) {
    $programSuffix = '.exe'
    $scriptSuffix = '.cmd'
}

# The projects build without the agent, so a missing one shows only when a user starts a session.
$requiredPaths = @(
    (Join-Path -Path $agentPath -ChildPath 'swing-agent.jar'),
    (Join-Path -Path $agentPath -ChildPath 'jemmy-LICENSE.txt'),
    (Join-Path -Path $agentPath -ChildPath "attach/bin/java$programSuffix"),
    $simulatorPath
)

foreach ($requiredPath in $requiredPaths) {
    if (-not (Test-Path -LiteralPath $requiredPath -PathType Leaf)) {
        $message = "'$requiredPath' is missing. Run scripts/Build-SwingAgent.ps1 first."
        throw [System.IO.FileNotFoundException]::new($message)
    }
}

# Start empty, so a file that an earlier version published is not packed again.
foreach ($outputPath in @($publishPath, $packagesPath)) {
    if (Test-Path -LiteralPath $outputPath) {
        Remove-Item -LiteralPath $outputPath -Recurse -Force
    }

    New-Item -ItemType Directory -Path $outputPath | Out-Null
}

# The driver alone uses the installed .NET. The one inside the inspector brings .NET, so users install nothing.
$projectPath = Join-Path -Path $rootPath -ChildPath 'src/Swing.DriverServer/Swing.DriverServer.csproj'
$driverPath = Join-Path -Path $publishPath -ChildPath 'Swing.DriverServer'
$inspectorDriverPath = Join-Path -Path $publishPath -ChildPath 'inspector-driver'
$publications = @(
    @{ Path = $driverPath; SelfContained = 'false' },
    @{ Path = $inspectorDriverPath; SelfContained = 'true' }
)

foreach ($publication in $publications) {
    Invoke-NativeTool -Path 'dotnet' -ArgumentList @(
        'publish', $projectPath, '--configuration', $Configuration, '--runtime', $runtimeIdentifier,
        '--self-contained', $publication.SelfContained, '--output', $publication.Path
    )
}

New-Package -Path $driverPath -Name "Swing.DriverServer.$Version-$runtimeIdentifier"

# npm accepts three numbers without leading zeros, and the date and the run number make four with them.
$numbers = @($Version.Split('.') | ForEach-Object { [int]$_ })
$packageVersion = '{0}.{1}.{2}' -f $numbers[0], $numbers[1], $numbers[2]
$buildNumber = $numbers -join '.'

Push-Location -LiteralPath $inspectorPath

try {
    # The lock file names every tool, so each system builds with the same ones.
    Invoke-NativeTool -Path "npm$scriptSuffix" -ArgumentList @('ci', '--no-audit', '--no-fund')
    Invoke-NativeTool -Path "npx$scriptSuffix" -ArgumentList @(
        'electron-builder', '--dir', '--publish', 'never',
        "--config.extraMetadata.version=$packageVersion", "--config.buildVersion=$buildNumber"
    )

    # The builder names its folder after the system, such as win-unpacked or mac-arm64.
    $electronPath = Get-ChildItem -LiteralPath (Join-Path -Path $publishPath -ChildPath 'electron') -Directory |
        Select-Object -First 1 -ExpandProperty FullName

    # On a Mac the builder leaves out the licences of Electron and its browser, so they come from its download.
    if ($runtimeIdentifier.StartsWith('osx-')) {
        Invoke-NativeTool -Path 'node' -ArgumentList @('node_modules/electron/install.js')

        $licences = @{ 'LICENSE' = 'LICENSE.electron.txt'; 'LICENSES.chromium.html' = 'LICENSES.chromium.html' }
        foreach ($licenceName in $licences.Keys) {
            $licencePath = Join-Path -Path $inspectorPath -ChildPath "node_modules/electron/dist/$licenceName"
            $targetPath = Join-Path -Path $electronPath -ChildPath $licences[$licenceName]
            Copy-Item -LiteralPath $licencePath -Destination $targetPath
        }
    }
}
finally {
    Pop-Location
}

New-Package -Path $electronPath -Name "Swing.DriverServer.Inspector.$Version-$runtimeIdentifier"

if ($runtimeIdentifier.StartsWith('win-')) {
    $simulatorPublishPath = Join-Path -Path $publishPath -ChildPath 'Swing.DriverServer.Simulator'
    New-Item -ItemType Directory -Path $simulatorPublishPath | Out-Null
    Copy-Item -LiteralPath $simulatorPath -Destination $simulatorPublishPath
    New-Package -Path $simulatorPublishPath -Name "Swing.DriverServer.Simulator.$Version"
}
